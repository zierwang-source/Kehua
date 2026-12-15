using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
static partial class Desk
{
    static object Import(string path, byte[] bytes)
    {
        var parts = path.Split('/');
        bool replace = parts[1] == "replace", done = parts[2] == "apply";
        using (var zip = new ZipArchive(new MemoryStream(bytes)))
        {
            XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            IEnumerable<XElement> Read(string file, string tag)
            {
                using (var f = zip.GetEntry(file).Open()) return XDocument.Load(f)
                    .Descendants(x + tag)
                    .ToList();
            }
            string Text(XElement e) => string.Concat(e.Descendants(x + "t").Select(v => v.Value));
            var strings = zip.GetEntry("xl/sharedStrings.xml") == null
                              ? new string[0]
                              : Read("xl/sharedStrings.xml", "si").Select(Text).ToArray();
            var table =
                Read("xl/worksheets/sheet1.xml", "row")
                    .Select(row =>
                            {
                                // Older exports omit cell addresses. Explicit addresses can also skip empty
                                // columns.
                                var cells = new Dictionary<string, string>();
                                int column = 0;
                                foreach (var c in row.Elements(x + "c"))
                                {
                                    string address = (string)c.Attribute("r");
                                    if (address != null)
                                        column = address.TakeWhile(char.IsLetter)
                                                     .Aggregate(0, (n, ch) => 26 * n + ch - 'A' + 1);
                                    else
                                        column++;
                                    string value = (string)c.Element(x + "v") ?? Text(c);
                                    cells[column.ToString()] =
                                        ((string)c.Attribute("t") == "s" ? strings[int.Parse(value)] : value)
                                            .Trim();
                                }
                                return cells;
                            })
                    .ToList();
            int h = table.FindIndex(
                r => r.Values.Any(v => new[] { "问题", "标准问题", "Q" }.Contains(v)) &&
                     r.Values.Any(v => new[] { "回答", "答案", "完整答案", "同事回答", "A" }.Contains(v)));
            if (h < 0)
                throw Error("第一张工作表需要问题和回答两列");
            lock (gate)
            {
                string hash;
                using (var sha = SHA256.Create()) hash =
                    BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") + revision.Trim('"') +
                    parts[1];
                if (done && (parts.Length != 4 || parts[3] != hash))
                    throw Error("知识库或文件已变化，请重新预览");
                var existing = Answers("");
                var changes = new List<JObject>();
                var preview = new JArray();
                var seen = new HashSet<string>();
                var updated = new HashSet<long>();
                int skip = 0, draft = 0;
                foreach (var row in table.Skip(h + 1))
                {
                    string V(params string[] names)
                    {
                        var k = table[h].FirstOrDefault(p => names.Contains(p.Value)).Key;
                        return k != null && row.TryGetValue(k, out var v) ? v : "";
                    }
                    string q = V("问题", "标准问题", "Q"), a = V("回答", "答案", "完整答案", "同事回答", "A"),
                           cond = V("适用条件"), status = V("回库处理");
                    if (status == "")
                        status = V("当前状态", "状态");
                    if (q == "" || new[] { "移出", "已移出", "弃用", "DISCARDED" }.Contains(status) ||
                        !seen.Add(Json(new[] { q, cond, a })))
                    {
                        skip++;
                        continue;
                    }
                    bool review =
                        a == "" || !new[] { "", "正式", "正式入库", "已入库", "APPROVED" }.Contains(status);
                    var candidates = existing
                                         .Where(t => (string)t["content"]["question"] == q &&
                                                     ((string)t["content"]["condition"] ?? "") == cond)
                                         .ToArray();
                    var exact = candidates.Where(t => ((string)t["content"]["answer"] ?? "") == a).ToArray();
                    JObject old = null;
                    if (!replace && exact.Length > 0)
                    {
                        skip++;
                        continue;
                    }
                    if (replace)
                    {
                        if (long.TryParse(V("QA编号"), out long id))
                            old = existing.FirstOrDefault(t => (long)t["id"] == id);
                        if (old != null && long.TryParse(V("会议编号"), out long source) &&
                            source != (long)old["meetingId"])
                            throw Error("QA编号与会议编号不匹配，请核对。" + q);
                        if (old == null)
                        {
                            var matches = exact.Length > 0 ? exact : candidates;
                            if (matches.Length > 1)
                                throw Error("同题存在多个答案，请补充 QA编号 或改用追加。" + q);
                            old = matches.FirstOrDefault();
                        }
                        if (old != null && !updated.Add((long)old["id"]))
                            throw Error("多行指向同一条问答，请核对或改用追加。" + q);
                    }
                    var content = old == null ? new JObject() : (JObject)old["content"].DeepClone();
                    content["question"] = q;
                    content["answer"] = a;
                    foreach (var pair in new[] { "condition 适用条件", "aliases 检索别名 别名 其他问法",
                                                 "category 分类", "reasoning 回答思路 思路", "action 下一步",
                                                 "exclusion 不适用条件", "context 业务背景 背景",
                                                 "attempts 已尝试做法 尝试", "feedback 客户反馈 反馈",
                                                 "followUp 后续跟进 跟进", "inference 推断与审核记录 推断",
                                                 "speaker 发言人", "original 原问题摘录 原问题" })
                    {
                        var fields = pair.Split(' ');
                        var names = fields.Skip(1).ToArray();
                        if (names.Any(table[h].ContainsValue))
                            content[fields[0]] = V(names);
                    }
                    if (table[h].ContainsValue("口语话术") || table[h].ContainsValue("可直接说"))
                        content["script"] = V("口语话术", "可直接说");
                    if (review)
                        draft++;
                    preview.Add(JObject.FromObject(
                        new { q, a, old = (string)old?["content"]?["answer"],
                              action = (old == null ? "新增" : "更新") + (review ? " · 待审" : " · 正式") }));
                    changes.Add(new JObject { ["id"] = old?["id"], ["status"] = review ? "DRAFT" : "APPROVED",
                                              ["content"] = content,
                                              ["keep"] = old != null &&
                                                         (string)old["indexState"] == "READY" && !review &&
                                                         SearchText(old["content"]) == SearchText(content) });
                }
                if (done && changes.Count > 0)
                    Tx(() =>
                       {
                           long mid = 0;
                           if (changes.Count > updated.Count)
                               mid = Create(new JObject { ["title"] = "Excel 导入 " + DateTime.Now.ToString(
                                                                                          "yyyy-MM-dd HH:mm"),
                                                          ["transcript"] = "由 Excel 问答表导入" });
                           foreach (var v in changes)
                           {
                               string state = (bool)v["keep"]                  ? "READY"
                                              : (string)v["status"] == "DRAFT" ? "NONE"
                                                                               : "PENDING";
 if((long?)v["id"]>0)
     Q("update answers set status=?,content=?,version=version+1,indexState=?,vector=case when ?='READY' " +
           "then vector end where id=?",
       v["status"], Json(v["content"]), state, state, v["id"]);
 else
     Q("insert into answers(meetingId,status,content,indexState) values(?,?,?,?)", mid, v["status"],
       Json(v["content"]), state);
                           }
                       });
                return new {
                    hash, done,          add = changes.Count - updated.Count, update = updated.Count, draft,
                    skip, rows = preview
                };
            }
        }
    }
}
