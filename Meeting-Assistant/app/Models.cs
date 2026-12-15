using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
static partial class Desk
{
    static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
    static string Keys => Path.Combine(Home, "settings.dat");
    static JObject cfg =
        new JObject { ["host"] = "dashscope.aliyuncs.com", ["embedding"] = "qwen3.7-text-embedding",
                      ["chat"] = "deepseek-flash" };
    static string Setting(string k) => (string)cfg[k] ?? "";
    static string Key(string k) => Setting(k).Length > 0? Setting(k)
        : throw Error("请先配置 " + k + " API Key");
    static string Active(string kind) => Setting(kind) == "" ? (kind == "voice" ? "Qwen" : "DeepSeek")
                                                             : Setting(kind);
    static JObject Profiles()
    {
        var all = (JObject)(cfg["profiles"]?.DeepClone() ?? new JObject());
        all["voice/" + Active("voice")] = JObject.FromObject(
            new { host = Setting("host"), embedding = Setting("embedding"), Qwen = Setting("Qwen") });
        all["dialog/" + Active("dialog")] = JObject.FromObject(
            new { chat = Setting("chat"), DeepSeek = Setting("DeepSeek"), url = ChatUrl() });
        return all;
    }
    static string ChatUrl() => Setting("url") == "" ? "https://api.deepseek.com/chat/completions"
                                                    : Setting("url");
    static void Settings(JObject input)
    {
        var next = (JObject)cfg.DeepClone();
        if (input["kind"] != null)
        {
            string kind = (string)input["kind"], name = ((string)input["name"] ?? "").Trim();
            if ((kind != "voice" && kind != "dialog") || name == "")
                throw Error("请填写供应商名称");
            var profiles = Profiles();
            var entry = profiles[kind + "/" + name] as JObject ?? new JObject();
            string key = kind == "voice" ? "Qwen" : "DeepSeek", endpoint = kind == "voice" ? "host" : "url";
            if (!string.IsNullOrEmpty((string)input[key]))
                entry[key] = input[key];
            else if ((string)entry[endpoint] != (string)input[endpoint])
                throw Error("新增或修改地址时请填写密钥");
            if (string.IsNullOrWhiteSpace((string)entry[key]))
                throw Error("请填写密钥");
            if (kind == "dialog" && (!Uri.TryCreate((string)input["url"], UriKind.Absolute, out var uri) ||
                                     uri.Scheme != "https"))
                throw Error("请输入 HTTPS 对话接口地址");
            foreach (var k in new[] { endpoint, kind == "voice" ? "embedding" : "chat" })
                entry[k] = input[k];
            foreach (var prop in entry.Properties())
                next[prop.Name] = prop.Value;
            profiles[kind + "/" + name] = entry;
            next["profiles"] = profiles;
            next[kind] = name;
        }
        else
            foreach (var k in new[] { "Qwen", "DeepSeek", "host", "embedding", "chat" })
                if (!string.IsNullOrWhiteSpace((string)input[k]))
                    next[k] = ((string)input[k]).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                (string)next["host"],
                @"^(dashscope(-intl|-us)?\.aliyuncs\.com|[a-z0-9-]+\.[a-z0-9-]+\.maas\.aliyuncs\.com)$"))
            throw Error("请填写百炼域名，不含协议和路径");
        bool changed = (string)next["embedding"] != Setting("embedding");
        File.WriteAllBytes(Keys, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json(next)), null,
                                                       DataProtectionScope.CurrentUser));
        cfg = next;
        if (changed)
            Tx(() => Q("update answers set vector=null,indexState='PENDING',version=version+1 where " +
                       "status='APPROVED'"));
        else
            Tx(() => Q("update answers set indexState='PENDING' where indexState='FAILED' and " +
                       "status='APPROVED'"));
    }
    static async Task<HttpResponseMessage> Send(bool q, object body, CancellationToken ct)
    {
        var url = q ? "https://" + Setting("host") + "/compatible-mode/v1/embeddings" : ChatUrl();
        using (var req = new HttpRequestMessage(HttpMethod.Post, url))
        {
            req.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Key(q ? "Qwen" : "DeepSeek"));
            req.Content = new StringContent(Json(body), Encoding.UTF8, "application/json");
            var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode)
            {
                res.Dispose();
                throw Error((q ? "Qwen" : "DeepSeek") + " 请求失败 " + (int)res.StatusCode);
            }
            return res;
        }
    }
    static async Task<float[][]> Embed(string[] input)
    {
        using (var res = await Send(true, new { model = Setting("embedding"), input, dimensions = 1024 },
                                    CancellationToken.None))
        {
            var a = JObject.Parse(await res.Content.ReadAsStringAsync()) ["data"]
                        .OrderBy(t => (int)t["index"])
                        .Select(t => Unit(t["embedding"].ToObject<float[]>()))
                        .ToArray();
            if (a.Length != input.Length)
                throw Error("向量数量不匹配");
            return a;
        }
    }
    static async Task Index()
    {
        while (true)
        {
            await Task.Delay(2200);
            if (Setting("Qwen") == "")
                continue;
            var rows = Answers("where status='APPROVED' and indexState='PENDING' order by id limit 10");
            if (rows.Length == 0)
                continue;
            float[][] v = null;
            try
            {
                v = await Embed(rows.Select(a => SearchText(a["content"])).ToArray());
            }
            catch (Exception e)
            {
                Log(e);
            }
            Tx(() =>
               {
                   for (int i = 0; i < rows.Length; i++)
                       Q("update answers set vector=?,indexState=? where id=? and version=? and " +
                             "status='APPROVED' and indexState='PENDING'",
                         v == null ? null : Json(v[i]), v == null ? "FAILED" : "READY", rows[i]["id"],
                         rows[i]["version"]);
               });
            if (v == null)
                await Task.Delay(15000);
        }
    }
    static object Chat(string kind, string input, bool stream)
    {
        string prompt = File.ReadAllText(Path.Combine(Root, "prompts", "meeting-" + kind + ".st"));
        if (kind == "extract")
            prompt += "\n只保留经销商求助或明确经营困境，排除领导摸底和情况汇报。去除私人称呼，保留适用条件" +
                      "，回答简短。输出 JSON 对象 answers 数组。";
        if (kind == "category")
            prompt += " 输出 JSON 对象 items 数组，每项 id 和 category。";
        var b =
            JObject.FromObject(new { model = Setting("chat"), stream, thinking = new { type = "disabled" },
                                     messages = new[] { new { role = "system", content = prompt },
                                                        new { role = "user", content = input } } });
        if (new Uri(ChatUrl()).Host != "api.deepseek.com")
            b.Remove("thinking");
        if (!stream)
            b["response_format"] = JObject.FromObject(new { type = "json_object" });
        return b;
    }
    static async Task<JArray> Structured(string kind, string input)
    {
        using (var res = await Send(false, Chat(kind, input, false), CancellationToken.None))
        {
            var choice = JObject.Parse(await res.Content.ReadAsStringAsync()) ["choices"][0];
            return JObject.Parse(
                       (string)
                           choice["message"]["content"])[kind == "extract" ? "answers" : "items"] as JArray ??
                   throw Error("模型返回格式异常");
        }
    }
    static async Task Live(HttpListenerResponse r, string text)
    {
        r.ContentType = "text/event-stream; charset=utf-8";
        r.SendChunked = true;
        using (var writer = new StreamWriter(r.OutputStream, new UTF8Encoding(false), 4096, true) {
            AutoFlush = true
        }) using (var timeout = new CancellationTokenSource(30000))
        {
            try
            {
                using (var res = await Send(false, Chat("live", text, true), timeout.Token)) using (
                    var reader = new StreamReader(
                        await res.Content.ReadAsStreamAsync())) using (timeout.Token
                                                                           .Register(() => res.Dispose()))
                {
                    string line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        if (!line.StartsWith("data:"))
                            continue;
                        string data = line.Substring(5).Trim();
                        if (data == "[DONE]")
                        {
                            await writer.WriteLineAsync("data: {\"done\":true}\n");
                            return;
                        }
                        var token = (string)JObject.Parse(data) ["choices"]
                                    ?[0]
                                    ?["delta"]?["content"];
                        if (!string.IsNullOrEmpty(token))
                            await writer.WriteLineAsync("data: " + Json(new { token }) + "\n");
                    }
                }
            }
            catch (Exception e)
            {
                Log(e);
            }
            await writer.WriteLineAsync("data: {\"error\":true}\n");
        }
    }
    static void Extract(long id)
    {
        var row = One("select transcript,job from meetings where id=?", id);
        if ((string)row["job"] != null)
            throw Error("正在整理");
        var lines = ((string)row["transcript"]).Split('\n');
        if (lines.All(string.IsNullOrWhiteSpace))
            throw Error("请先保存原文");
        Key("DeepSeek");
        string job = Guid.NewGuid().ToString();
        Q("update meetings set job=?,error=null where id=?", job, id);
        Task.Run(async () =>
                 {
                     try
                     {
                         var changes = new JArray();
                         var seen = new HashSet<string>();
                         for (int i = 0; i < lines.Length;)
                         {
                             var part = new StringBuilder();
                             while (i < lines.Length && part.Length < 11000)
                             {
                                 part.AppendLine("[" + (i + 1) + "] " + lines[i]);
                                 i++;
                             }
                             foreach (var c in await Structured("extract", part.ToString()))
                             {
                                 if (!(c["evidence"] is JArray ev) || ev.Count == 0 ||
                                     !seen.Add(c["question"] + "|" + c["answer"]))
                                     continue;
                                 changes.Add(new JObject { ["status"] = "DRAFT", ["content"] = c });
                             }
                         }
                         lock (gate)
                         {
                             if ((string)One("select job from meetings where id=?", id)["job"] != job)
                                 return;
                             Change(id, changes);
                             Q("update meetings set job=null,error=? where id=?",
                               changes.Count == 0 ? "未提取到有出处的问题" : null, id);
                         }
                     }
                     catch (Exception e)
                     {
                         Log(e);
                         Q("update meetings set job=null,error='整理失败，请检查原文和模型配置' where id=? " +
                               "and job=?",
                           id, job);
                     }
                 });
    }
}
