using System;
using System.IO;
using System.Net.WebSockets;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

static partial class Desk
{
    static object Devices()
    {
        using (var e = new MMDeviceEnumerator()) return e
            .EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active)
            .Select(d => new { id = d.ID, name = d.FriendlyName, mic = d.DataFlow == DataFlow.Capture })
            .ToArray();
    }
    sealed class Mono : ISampleProvider
    {
        readonly ISampleProvider source;
        readonly int channels;
        float[] buffer = Array.Empty<float>();
        public WaveFormat WaveFormat { get; }
        public Mono(ISampleProvider input)
        {
            source = input;
            channels = input.WaveFormat.Channels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(input.WaveFormat.SampleRate, 1);
        }
        public int Read(float[] dst, int offset, int count)
        {
            if (buffer.Length < count * channels)
                buffer = new float[count * channels];
            int n = source.Read(buffer, 0, count * channels) / channels;
            for (int i = 0; i < n; i++)
            {
                float s = 0;
                for (int c = 0; c < channels; c++)
                    s += buffer[i * channels + c];
                dst[offset + i] = s / channels;
            }
            return n;
        }
    }
    sealed class Input : IDisposable
    {
        readonly WasapiCapture capture;
        readonly MMDevice device;
        public readonly ISampleProvider Samples;
        public Input(bool mic, string id, CancellationTokenSource stop)
        {
            using (var e = new MMDeviceEnumerator()) device =
                string.IsNullOrEmpty(id)
                    ? e.GetDefaultAudioEndpoint(mic ? DataFlow.Capture : DataFlow.Render, Role.Multimedia)
                    : e.GetDevice(id);
            if ((device.DataFlow == DataFlow.Capture) != mic)
                throw Error("音频设备类型不符");
            capture = mic ? new WasapiCapture(device) : new WasapiLoopbackCapture(device);
            var buffer = new BufferedWaveProvider(capture.WaveFormat.AsStandardWaveFormat()) {
                DiscardOnBufferOverflow = true, ReadFully = true
            };
            Samples = new WdlResamplingSampleProvider(new Mono(buffer.ToSampleProvider()), 16000);
            capture.DataAvailable += (s, e) => buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            capture.RecordingStopped += (s, e) =>
            {
                if (e.Exception != null && !stop.IsCancellationRequested)
                    stop.Cancel();
            };
            try
            {
                capture.StartRecording();
            }
            catch
            {
                Dispose();
                throw;
            }
        }
#if AUDIO_FIXTURE
        readonly WaveFileReader fixture;
        public Input(string path)
        {
            fixture = new WaveFileReader(path);
            Samples = new WdlResamplingSampleProvider(new Mono(fixture.ToSampleProvider()), 16000);
        }
#endif
        public void Dispose()
        {
#if AUDIO_FIXTURE
            fixture?.Dispose();
#endif
            capture?.Dispose();
            device?.Dispose();
        }
    }
    static Task WsSend(WebSocket ws, object value, CancellationToken ct) => ws.SendAsync(
        new ArraySegment<byte>(Encoding.UTF8.GetBytes(Json(value))), WebSocketMessageType.Text, true, ct);
    static async Task<JObject> WsRead(WebSocket ws, CancellationToken ct)
    {
        byte[] b = new byte[8192];
        using (var m = new MemoryStream())
        {
            while (true)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(b), ct);
                if (r.MessageType == WebSocketMessageType.Close)
                    throw Error("连接结束");
                m.Write(b, 0, r.Count);
                if (r.EndOfMessage)
                    return JObject.Parse(Encoding.UTF8.GetString(m.ToArray()));
            }
        }
    }
    static JObject Event(string type, object body)
    {
        var j = JObject.FromObject(body);
        j["type"] = type;
        j["event_id"] = "ev_" + Guid.NewGuid().ToString("N");
        return j;
    }
    static object Caption(JObject e)
    {
        string type = (string)e["type"];
        if (type == "error" || type == "conversation.item.input_audio_transcription.failed")
            throw Error("Qwen 转写失败 " + (string)e["error"]?["code"]);
        bool final = type == "conversation.item.input_audio_transcription.completed";
        if (!final && type != "conversation.item.input_audio_transcription.text")
            return null;
        return new { type = "caption", id = (string)e["item_id"], final,
                     text = final ? (string)e["transcript"]
                                  : ((string)e["text"] ?? "") + ((string)e["stash"] ?? "") };
    }
    static async Task Pump(ClientWebSocket cloud, List<Input> sources, CancellationToken ct)
    {
        var mix = new float[1600];
        var sample = new float[1600];
        var pcm = new byte[3200];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long next = 100;
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay((int)Math.Max(1, next - clock.ElapsedMilliseconds), ct);
            next = Math.Max(next + 100, clock.ElapsedMilliseconds);
            Array.Clear(mix, 0, mix.Length);
            foreach (var input in sources)
            {
                int n = input.Samples.Read(sample, 0, sample.Length);
                for (int i = 0; i < n; i++)
                    mix[i] += sample[i];
            }
            for (int i = 0; i < mix.Length; i++)
            {
                short x = (short)(Math.Max(-1, Math.Min(1, mix[i])) * 32767);
                pcm[2 * i] = (byte)x;
                pcm[2 * i + 1] = (byte)(x >> 8);
            }
            await WsSend(cloud,
                         Event("input_audio_buffer.append", new { audio = Convert.ToBase64String(pcm) }), ct);
        }
    }
    static readonly SemaphoreSlim recording = new SemaphoreSlim(1, 1);
    static async Task Audio(WebSocket local)
    {
        using (local) using (var stop = new CancellationTokenSource()) using (var cloud =
                                                                                  new ClientWebSocket())
        {
            var inputs = new List<Input>();
            bool owns = false;
            try
            {
                var ct = stop.Token;
                var options = await WsRead(local, ct);
                var closed = WsRead(local, ct);
                _ = closed.ContinueWith(t =>
                                        {
                                            var ignored = t.Exception;
                                            if (!stop.IsCancellationRequested)
                                                stop.Cancel();
                                        });
                owns = await recording.WaitAsync(3000, ct);
                if (!owns)
                    throw Error("已有转写连接");
                string mode = (string)options["mode"];
                if (!new[] { "system", "mic", "both" }.Contains(mode))
                    throw Error("请选择音频来源");
                cloud.Options.SetRequestHeader("Authorization", "Bearer " + Key("Qwen"));
                cloud.Options.SetRequestHeader("OpenAI-Beta", "realtime=v1");
                stop.CancelAfter(20000);
                await cloud.ConnectAsync(new Uri("wss://" + Setting("host") +
                                                 "/api-ws/v1/realtime?model=qwen3-asr-flash-realtime"),
                                         ct);
                await WsSend(
                    cloud,
                    Event("session.update",
                          new { session = new { input_audio_format = "pcm", sample_rate = 16000,
                                                input_audio_transcription = new { language = "zh" },
                                                turn_detection = new { type = "server_vad", threshold = 0.2,
                                                                       silence_duration_ms = 800 } } }),
                    ct);
                while (true)
                {
                    var evt = await WsRead(cloud, ct);
                    Caption(evt);
                    if ((string)evt["type"] == "session.updated")
                        break;
                }
                stop.CancelAfter(Timeout.Infinite);
#if AUDIO_FIXTURE
                inputs.Add(new Input(Environment.GetEnvironmentVariable("MA_FIXTURE")));
#else
                if (mode != "mic")
                    inputs.Add(new Input(false, (string)options["output"], stop));
                if (mode != "system")
                    inputs.Add(new Input(true, (string)options["mic"], stop));
#endif
                await WsSend(local, new { type = "ready" }, ct);
                var send = Pump(cloud, inputs, ct);
                while (true)
                {
                    var read = WsRead(cloud, ct);
                    if (await Task.WhenAny(send, read) == send)
                    {
                        await send;
                        break;
                    }
                    var msg = Caption(await read);
                    if (msg != null)
                        await WsSend(local, msg, ct);
                }
            }
            catch (Exception e)
            {
                if (!stop.IsCancellationRequested)
                {
                    Log(e);
#if AUDIO_FIXTURE
                    File.WriteAllText(Path.Combine(Home, "asr-test.log"),
                                      e.GetType().Name + " " + e.Message + " " + e.InnerException?.Message);
#endif
                }
            }
            finally
            {
                stop.Cancel();
                cloud.Abort();
                foreach (var i in inputs)
                    i.Dispose();
                if (owns)
                    recording.Release();
                local.Abort();
            }
        }
    }
}
