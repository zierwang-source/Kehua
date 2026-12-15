using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json.Linq;

static partial class Desk
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory,
                           Home = Environment.GetEnvironmentVariable("MEETING_HOME") ??
                                  Path.Combine(Environment.GetFolderPath(
                                                   Environment.SpecialFolder.LocalApplicationData),
                                               "MeetingDesk", "Data");
    static readonly string secret = Guid.NewGuid().ToString("N"),
                           ima = Path.Combine(
                               Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                               "ima.copilot", "Application", "ima.copilot.exe");
    static string origin, prefix, overlay;
    static Process child;
    static readonly HttpListener server = new HttpListener();
    static void Log(Exception e)
    {
        try
        {
            File.AppendAllText(Path.Combine(Home, "errors.log"), DateTime.Now + " " + e.GetType().Name + " " +
                                                                     e.StackTrace + Environment.NewLine);
        }
        catch (IOException)
        {
        }
    }
    static int Port()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }
    static void StartOverlay()
    {
        lock (server)
        {
            if (child != null && !child.HasExited)
                return;
            var p = new ProcessStartInfo(
                "powershell.exe", "-NoLogo -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File \"" +
                                      Path.Combine(Root, "overlay", "meeting-window.ps1") +
                                      "\"") { UseShellExecute = false, CreateNoWindow = true,
                                                WindowStyle = ProcessWindowStyle.Hidden };
            p.EnvironmentVariables["MA_ORIGIN"] = origin;
            p.EnvironmentVariables["MA_OVERLAY"] = overlay;
            p.EnvironmentVariables["MA_PARENT"] = Process.GetCurrentProcess().Id.ToString();
            child = Process.Start(p);
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Open();
            if (File.Exists(Keys))
                cfg = JObject.Parse(Encoding.UTF8.GetString(
                    ProtectedData.Unprotect(File.ReadAllBytes(Keys), null, DataProtectionScope.CurrentUser)));
            if (args.Contains("--import-settings"))
            {
                Settings(JObject.Parse(Console.In.ReadToEnd()));
                return 0;
            }
#if AUDIO_FIXTURE
            if (args.Contains("--device-test"))
            {
                using (var stop = new CancellationTokenSource()) using (var source =
                                                                            new Input(false, "", stop))
                {
                    Thread.Sleep(300);
                    if (source.Samples.Read(new float[1600], 0, 1600) != 1600)
                        throw Error("Device test failed");
                }
                return 0;
            }
#endif
            if (args.Contains("--check"))
            {
                CheckData();
                return 0;
            }
            using (var mutex = new Mutex(true, @"Local\MeetingDeskStandalone", out bool first))
            {
                if (!first)
                {
                    if (!args.Contains("--embedded")) MessageBox.Show("会议助手已在运行，请从任务栏打开。");
                    return 0;
                }
                Q("update meetings set job=null,error='整理中断，请重新提取' where job is not null");
                origin = "http://127.0.0.1:" + Port();
                prefix = origin + "/" + secret + "/";
                overlay = "http://127.0.0.1:" + Port() + "/" + secret + "/";
                server.Prefixes.Add(prefix);
                server.Start();
                _ = Accept();
                _ = Index();
                if (args.Contains("--embedded"))
                {
                    Console.WriteLine(prefix);
                    Console.Out.Flush();
                    try { Console.ReadLine(); }
                    finally
                    {
                        server.Close();
                        if (child != null && !child.HasExited) child.Kill();
                    }
                    return 0;
                }
                var app = new Application();
                var view = new WebView2();
                var window = new Window {
                    Title = "会议助手", Width = 1080,
                    Height = 760,       MinWidth = 610,
                    MinHeight = 480,    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = view
                };
                bool ready = false, leaving = false;
                window.Closing += async (s, e) =>
                {
                    if (!ready || leaving)
                        return;
                    e.Cancel = true;
                    await Task.Yield();
                    try
                    {
                        await view.ExecuteScriptAsync("window.finishMeeting?.()");
                        for (int i = 0;
                             i < 100 && await view.ExecuteScriptAsync("!!window.finishing") == "true"; i++)
                            await Task.Delay(100);
                        if (await view.ExecuteScriptAsync("!!(window.finishing||window.saveFailed)") ==
                                "true" &&
                            MessageBox.Show("还有原文未保存，仍要退出吗？", "会议助手",
                                            MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                            return;
                    }
                    catch (Exception ex)
                    {
                        Log(ex);
                    }
                    leaving = true;
                    window.Close();
                };
                window.Loaded += async (s, e) =>
                {
                    try
                    {
                        var env =
                            await CoreWebView2Environment.CreateAsync(null, Path.Combine(Home, "WebView"));
                        await view.EnsureCoreWebView2Async(env);
                        var core = view.CoreWebView2;
                        core.Settings.AreDevToolsEnabled = args.Contains("--test");
                        core.Settings.AreDefaultContextMenusEnabled = false;
                        core.NewWindowRequested += (a, b) => b.Handled = true;
                        core.NavigationStarting += (a, b) =>
                        {
                            if (!b.Uri.StartsWith(prefix, StringComparison.Ordinal))
                                b.Cancel = true;
                        };
                        core.PermissionRequested += (a, b) => b.State = CoreWebView2PermissionState.Deny;
                        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                        if (args.Contains("--test"))
                            File.WriteAllText(Path.Combine(Home, "test.url"), prefix);
                        core.WebMessageReceived += (sender, msg) =>
                        {
                            var cmd = msg.TryGetWebMessageAsString();
                            if (cmd == "compact")
                                window.WindowState = WindowState.Minimized;
                            if (cmd == "restore")
                            {
                                window.WindowState = WindowState.Normal;
                                window.Activate();
                            }
                        };
                        core.Navigate(prefix);
                        ready = true;
                        if (!args.Contains("--test") && File.Exists(ima) &&
                            !Process.GetProcessesByName("ima.copilot").Any())
                            Process.Start(ima);
                    }
                    catch (WebView2RuntimeNotFoundException)
                    {
                        if (MessageBox.Show("需要 Microsoft Edge WebView2 运行时。打开微软官方下载页？",
                                            "会议助手", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                            Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
                        window.Close();
                    }
                    catch (Exception ex)
                    {
                        Log(ex);
                        MessageBox.Show("启动失败。" + ex.Message);
                        window.Close();
                    }
                };
                try
                {
                    return app.Run(window);
                }
                finally
                {
                    server.Close();
                    if (args.Contains("--test"))
                        File.Delete(Path.Combine(Home, "test.url"));
                    if (child != null && !child.HasExited)
                        child.Kill();
                }
            }
        }
        catch (Exception e)
        {
            Log(e);
            if (!args.Any())
                MessageBox.Show(e.Message, "会议助手");
            return 1;
        }
    }
    static async Task Accept()
    {
        while (server.IsListening)
        {
            var c = await server.GetContextAsync();
            _ = Task.Run(() => Handle(c));
        }
    }
    static async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        bool ws = false;
        try
        {
            if (req.Headers["Origin"] != null && req.Headers["Origin"] != origin)
            {
                res.StatusCode = 403;
                return;
            }
            string path = req.Url.AbsolutePath.Substring(secret.Length + 2);
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["Referrer-Policy"] = "no-referrer";
            res.Headers["Content-Security-Policy"] =
                "default-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' " +
                "ws://127.0.0.1:*; frame-ancestors 'none'; object-src 'none'";
            if (path == "voice" && req.IsWebSocketRequest && req.Headers["Origin"] == origin)
            {
                var socket = await ctx.AcceptWebSocketAsync(null);
                ws = true;
                await Audio(socket.WebSocket);
                return;
            }
            if (!path.StartsWith("api/"))
            {
                var root = Path.GetFullPath(Path.Combine(Root, "www")) + Path.DirectorySeparatorChar;
                string file = Path.GetFullPath(Path.Combine(root, path == "" ? "index.html" : path));
                if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
                {
                    res.StatusCode = 404;
                    return;
                }
                res.ContentType = file.EndsWith(".js")    ? "text/javascript"
                                  : file.EndsWith(".css") ? "text/css"
                                                          : "text/html; charset=utf-8";
                res.ContentLength64 = new FileInfo(file).Length;
                using (var f = File.OpenRead(file)) await f.CopyToAsync(res.OutputStream);
                return;
            }
            var bytes = new MemoryStream();
            await req.InputStream.CopyToAsync(bytes);
            var value = req.ContentType?.StartsWith("application/json") == true && bytes.Length > 0
                            ? JObject.Parse(Encoding.UTF8.GetString(bytes.ToArray()))
                            : new JObject();
            object result = await Route(path.Substring(4), req, res, value, bytes);
            if (result != null)
            {
                res.ContentType = "application/json; charset=utf-8";
                var data = Encoding.UTF8.GetBytes(Json(result));
                await res.OutputStream.WriteAsync(data, 0, data.Length);
            }
        }
        catch (Exception e)
        {
            Log(e);
            try
            {
                res.StatusCode = 400;
                var b = Encoding.UTF8.GetBytes(
                    e is InvalidOperationException ? e.Message : "操作失败，请检查文件、网络或模型配置");
                res.OutputStream.Write(b, 0, b.Length);
            }
            catch (Exception ex) when (ex is IOException || ex is HttpListenerException ||
                                       ex is InvalidOperationException || ex is ProtocolViolationException)
            {
            }
        }
        finally
        {
            if (!ws)
                res.Close();
        }
    }
    static async Task<object> Route(string path, HttpListenerRequest req, HttpListenerResponse res, JObject b,
                                    MemoryStream bytes)
    {
        var method = req.HttpMethod;
        bool post = method == "POST";
        if (path.StartsWith("import/") && post)
            return Import(path, bytes.ToArray());
        if (path == "theme")
        {
            string themeFile = Path.Combine(Home, "theme.txt");
            if (post)
            {
                int i = (int)b["id"];
                if (i < 0 || i > 5)
                    throw Error("配色无效");
                File.WriteAllText(themeFile, i.ToString());
            }
            return File.Exists(themeFile) ? int.Parse(File.ReadAllText(themeFile)) : 4;
        }
        if (path == "settings")
        {
            if (post)
                Settings(b);
            return new { ima = File.Exists(ima),
                         qwen = Setting("Qwen") != "",
                         deep = Setting("DeepSeek") != "",
                         host = Setting("host"),
                         chat = Setting("chat"),
                         embedding = Setting("embedding"),
                         devices = Devices(),
                         voice = Active("voice"),
                         dialog = Active("dialog"),
                         profiles = Profiles()
                                        .Properties()
                                        .Select(v => new { name = v.Name, host = (string)v.Value["host"],
                                                           embedding = (string)v.Value["embedding"],
                                                           chat = (string)v.Value["chat"],
                                                           url = (string)v.Value["url"] })
                                        .ToArray() };
        }
        if (path == "overlay" && post)
        {
            StartOverlay();
            return overlay.Replace("http:", "ws:");
        }
        if (path == "meetings")
        {
            if (post)
                return Detail(Create(b));
            var q = req.QueryString["q"] ?? "";
            return Q(summary + "where instr(title,?) or instr(transcript,?) order by id desc", q, q)
                .Select(Summary)
                .ToArray();
        }
        if (path == "meetings/library")
        {
            lock (gate)
            {
                if (req.Headers["If-None-Match"] == revision)
                {
                    res.StatusCode = 304;
                    return null;
                }
                res.Headers["ETag"] = revision;
                return Answers("where status='APPROVED' order by id desc");
            }
        }
        if (path == "meetings/parse" && post)
            return Parse(req.QueryString["name"], bytes.ToArray());
        if (path == "meetings/search" && post)
            return Nearest((await Embed(new[] { (string)b["text"] }))[0]);
        if (path == "meetings/live" && post)
        {
            await Live(res, (string)b["text"]);
            return null;
        }
        if (path == "meetings/categories" && post)
        {
            var result = new JArray();
            var a = Answers("where status='APPROVED'")
                        .Select(x => new { id = x["id"], question = x["content"]["question"] })
                        .ToArray();
            for (int i = 0; i < a.Length; i += 50)
                foreach (var item in await Structured("category", Json(a.Skip(i).Take(50))))
                    result.Add(item);
            return new { items = result };
        }
        var parts = path.Split('/');
        if (parts.Length < 2 || parts[0] != "meetings" || !long.TryParse(parts[1], out long id))
            throw Error("请求无效");
        var m = One("select * from meetings where id=?", id);
        string file = (string)m["file"];
        if (parts.Length == 2)
        {
            if (method == "DELETE")
            {
                Tx(() => Q("delete from meetings where id=?", id));
                if (file != null)
                    File.Delete(Path.Combine(Home, file));
                return true;
            }
            if (method == "PUT")
            {
                lock (gate)
                {
                    Q("update meetings set title=?,transcript=?,duration=?,version=version+1 where id=? " +
                          "and version=? and job is null",
                      b["title"], ((string)b["transcript"] ?? "").Replace("\r\n", "\n").Replace('\r', '\n'),
                      b["duration"], id, b["version"]);
                    if ((int)One("select changes() n")["n"] == 0)
                        throw Error("会议已变更或正在整理，请刷新");
                }
            }
        }
        else
            switch (parts[2])
            {
            case "extract":
                if (!post)
                    throw Error("请使用 POST");
                Extract(id);
                return true;
            case "answers":
                if (method != "PUT")
                    throw Error("请使用 PUT");
                Change(id, (JArray)b["changes"]);
                break;
            case "excel":
                Export(Detail(id), res);
                return null;
            case "audio":
                if (post)
                {
                    string ext = Path.GetExtension(req.QueryString["name"]).ToLowerInvariant();
                    if (!new[] { ".mp3", ".wav", ".m4a", ".ogg", ".aac", ".webm", ".flac", ".mp4" }.Contains(
                            ext))
                        throw Error("不支持该录音格式");
                    string name = Guid.NewGuid().ToString("N") + ext;
                    using (var f = File.Create(Path.Combine(Home, name))) bytes.WriteTo(f);
                    Q("update meetings set file=?,version=version+1 where id=?", name, id);
                    if (file != null)
                        File.Delete(Path.Combine(Home, file));
                }
                else
                {
                    ServeAudio(Path.Combine(Home, file), req, res);
                    return null;
                }
                break;
            default:
                throw Error("请求无效");
            }
        return Detail(id);
    }
}
