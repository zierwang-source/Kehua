using System;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using System.Linq;
using System.Net;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
static partial class Desk
{
    static string Parse(string name, byte[] bytes)
    {
        switch (Path.GetExtension(name).ToLowerInvariant())
        {
        case ".txt":
        case ".md":
            using (var r = new StreamReader(new MemoryStream(bytes),
                                            new UTF8Encoding(false, true))) return r.ReadToEnd();
        case ".docx":
            using (var zip = new ZipArchive(new MemoryStream(bytes)))
            {
                XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                using (var xml = zip.GetEntry("word/document.xml").Open()) return string.Join(
                    "\n", XDocument.Load(xml).Descendants(w + "p").Select(
                              p => string.Concat(p.Descendants(w + "t").Select(t => t.Value))));
            }
        case ".pdf":
            using (var pdf = UglyToad.PdfPig.PdfDocument.Open(bytes)) return string.Join(
                "\n", pdf.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor
                                                     .ContentOrderTextExtractor.GetText(p)));
        default:
            throw Error("请将文件另存为 DOCX、PDF 或 UTF-8 文本");
        }
    }
    static void ServeAudio(string file, HttpListenerRequest req, HttpListenerResponse res)
    {
        using (var f = File.OpenRead(file))
        {
            var ext = Path.GetExtension(file).Substring(1);
            res.ContentType = "audio/" + (ext == "m4a" ? "mp4" : ext == "mp3" ? "mpeg" : ext);
            long end = f.Length - 1;
            res.Headers["Accept-Ranges"] = "bytes";
            if (req.Headers["Range"] is string range)
            {
                var a = range.Substring(6).Split('-');
                f.Position = long.Parse(a[0]);
                if (a[1] != "")
                    end = Math.Min(end, long.Parse(a[1]));
                res.StatusCode = 206;
                res.Headers["Content-Range"] = $"bytes {f.Position}-{end}/{f.Length}";
            }
            res.ContentLength64 = end - f.Position + 1;
            byte[] buf = new byte[65536];
            while (f.Position <= end)
            {
                int n = f.Read(buf, 0, (int)Math.Min(buf.Length, end - f.Position + 1));
                if (n == 0)
                    break;
                res.OutputStream.Write(buf, 0, n);
            }
        }
    }
    static void Export(JObject d, HttpListenerResponse res)
    {
        res.ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        res.AddHeader("Content-Disposition", "attachment; filename=meeting-" + d["meeting"]["id"] + ".xlsx");
        using (var mem = new MemoryStream())
        {
            using (var z = new ZipArchive(mem, ZipArchiveMode.Create, true))
            {
                void Put(string path, string text)
                {
                    using (var w = new StreamWriter(z.CreateEntry(path).Open())) w.Write(text);
                }
                const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
                             ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main",
                             rels = "http://schemas.openxmlformats.org/package/2006/relationships";
                Put("[Content_Types].xml",
                    "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default " +
                        "Extension='rels' " +
                        "ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default " +
                        "Extension='xml' ContentType='application/xml'/>" +
                        string.Concat(
                            new[] { "workbook", "styles", "worksheets/sheet1", "worksheets/sheet2" }.Select(
                                (p, i) => "<Override PartName='/xl/" + p +
                                          (".xml' " + "ContentType='application/" +
                                           "vnd.openxmlformats-officedocument.spreadsheetml.") +
                                          new[] { "sheet.main", "styles", "worksheet", "worksheet" }[i] +
                                          "+xml'/>")) +
                        "</Types>");
                Put("_rels/.rels",
                    $"<Relationships xmlns='{rels}'><Relationship Id='r' Type='{rel}/officeDocument' Target='xl/workbook.xml'/></Relationships>");
                Put("xl/workbook.xml",
                    $"<workbook xmlns='{ns}' xmlns:r='{rel}'><sheets><sheet name='问答' sheetId='1' r:id='a'/><sheet name='转写原文' sheetId='2' r:id='b'/></sheets></workbook>");
                Put("xl/_rels/workbook.xml.rels",
                    $"<Relationships xmlns='{rels}'><Relationship Id='a' Type='{rel}/worksheet' Target='worksheets/sheet1.xml'/><Relationship Id='b' Type='{rel}/worksheet' Target='worksheets/sheet2.xml'/><Relationship Id='c' Type='{rel}/styles' Target='styles.xml'/></Relationships>");
                Put("xl/styles.xml",
                    $"<styleSheet xmlns='{ns}'><fonts count='1'><font><name val='Microsoft YaHei'/><sz val='11'/></font></fonts><fills count='2'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill></fills><borders count='1'><border/></borders><cellStyleXfs count='1'><xf/></cellStyleXfs><cellXfs count='1'><xf xfId='0' applyAlignment='1'><alignment wrapText='1' vertical='top'/></xf></cellXfs><cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>");
                XNamespace x = ns;
                void Sheet(int n, IEnumerable<string[]> rows)
                {
                    var data = new XElement(
                        x + "sheetData",
                        rows.Select(row => new XElement(
                                        x + "row",
                                        row.Select(s => new XElement(
                                                       x + "c", new XAttribute("t", "inlineStr"),
                                                       new XElement(x + "is",
                                                                    new XElement(x + "t", s ?? "")))))));
                    Put("xl/worksheets/sheet" + n + ".xml",
                        new XElement(
                            x + "worksheet",
                            new XElement(x + "cols",
                                         new XElement(x + "col", new XAttribute("min", 1),
                                                      new XAttribute("max", 20), new XAttribute("width", 48),
                                                      new XAttribute("customWidth", 1))),
                            data)
                            .ToString());
                }
                string[] keys =
                    ("question answer condition aliases category reasoning action exclusion context " +
                     "attempts feedback followUp inference speaker original script evidence")
                        .Split(' ');
                Sheet(1, new[] { ("状态 问题 回答 适用条件 别名 分类 思路 下一步 不适用条件 背景 尝试 反馈 " +
                                  "跟进 推断 发言人 原问题 口语话术 引用行号 QA编号 会议编号")
                                     .Split(' ') }
                             .Concat(d["answers"].Select(
                                 a => new[] { (string)a["status"] }
                                          .Concat(keys.Select(k => a["content"][k]?.ToString()))
                                          .Concat(new[] { a["id"].ToString(), a["meetingId"].ToString() })
                                          .ToArray())));
                Sheet(2, new[] { new[] { "行号", "原文" } }.Concat(
                             ((string)d["transcript"])
                                 .Split('\n')
                                 .Select((s, i) => new[] { (i + 1).ToString(), s })));
            }
            res.ContentLength64 = mem.Length;
            mem.WriteTo(res.OutputStream);
        }
    }
    static void CheckData()
    {
        var rows = Answers("where status='APPROVED'");
        var v = Q("select vector from answers where indexState='READY' limit 1");
        if (v.Count > 0 &&
            ((Array)Nearest(((JArray)JArray.Parse((string)v[0]["vector"])).ToObject<float[]>())).Length == 0)
            throw Error("索引自检失败");
        File.WriteAllText(
            Path.Combine(Home, "check.json"),
            Json(new { approved = rows.Length,
                       states =
                           Q("select status,indexState,count(*) n from answers group by status,indexState"),
                       meetings = Q("select count(*) n from meetings") }));
    }
}
