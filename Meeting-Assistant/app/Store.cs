using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

static partial class Desk
{
    const string Lib = "winsqlite3";
    [DllImport(Lib)]
    static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string path, out IntPtr db);
    [DllImport(Lib, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int sqlite3_bind_text16(IntPtr stmt, int i, string value, int bytes, IntPtr destroy);
    [DllImport(Lib)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)]
    static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)]
    static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib)]
    static extern IntPtr sqlite3_column_name16(IntPtr stmt, int i);
    [DllImport(Lib)]
    static extern IntPtr sqlite3_column_text16(IntPtr stmt, int i);
    [DllImport(Lib)]
    static extern int sqlite3_column_type(IntPtr stmt, int i);
    [DllImport(Lib)]
    static extern IntPtr sqlite3_errmsg16(IntPtr db);
    static IntPtr db;
    static string revision = "\"" + Guid.NewGuid().ToString("N") + "\"";
    static readonly object gate = new object();
    static string Json(object o) => JsonConvert.SerializeObject(o, Formatting.None);
    static Exception Error(string s) => new InvalidOperationException(s);
    static void Open()
    {
        Directory.CreateDirectory(Home);
        if (sqlite3_open16(Path.Combine(Home, "meetings.db"), out db) != 0)
            throw Error("无法打开本地数据库");
        Q("pragma foreign_keys=on");
        Q("pragma busy_timeout=5000");
        Q("create table if not exists meetings(id integer primary key autoincrement,title text,transcript " +
          "text,createdAt text,duration integer default 0,version integer default 0,file text,job " +
          "text,error text)");
        Q("create table if not exists answers(id integer primary key autoincrement,meetingId integer " +
          "references meetings(id) on delete cascade,version integer default 0,status text,content " +
          "text,indexState text,vector text)");
        Q("create index if not exists byMeeting on answers(meetingId)");

    }
    static List<JObject> Q(string sql, params object[] args)
    {
        lock (gate)
        {
            void Check(int rc)
            {
                if (rc != 0)
                    throw Error(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
            }
            Check(sqlite3_prepare16_v2(db, sql, -1, out var st, IntPtr.Zero));
            try
            {
                for (int i = 0; i < args.Length; i++)
                    Check(sqlite3_bind_text16(st, i + 1, args[i]?.ToString(), -1, new IntPtr(-1)));
                var list = new List<JObject>();
                int rc;
                while ((rc = sqlite3_step(st)) == 100)
                {
                    var row = new JObject();
                    for (int i = 0; i < sqlite3_column_count(st); i++)
                    {
                        string key = Marshal.PtrToStringUni(sqlite3_column_name16(st, i)),
                               v = Marshal.PtrToStringUni(sqlite3_column_text16(st, i));
                        row[key] =
                            sqlite3_column_type(st, i) == 1 ? new JValue(long.Parse(v)) : new JValue(v);
                    }
                    list.Add(row);
                }
                if (rc != 101)
                    Check(rc);
                return list;
            }
            finally
            {
                sqlite3_finalize(st);
            }
        }
    }
    static void Tx(Action change)
    {
        lock (gate)
        {
            Q("begin immediate");
            try
            {
                change();
                Q("commit");
                vectors = null;
                revision = "\"" + Guid.NewGuid().ToString("N") + "\"";
            }
            catch
            {
                Q("rollback");
                throw;
            }
        }
    }
    static JObject One(string s, params object[] args) => Q(s, args).SingleOrDefault() ??
                                                          throw Error("记录不存在，请刷新");
    const string summary = "select id,title,createdAt,duration,version,error,file,job,(select count(*) " +
                           "from answers where meetingId=m.id) as count from meetings m ";
    static JObject Summary(JObject m)
    {
        m["audio"] = !string.IsNullOrEmpty((string)m["file"]);
        m["status"] = (string)m["job"] != null     ? "整理中"
                      : (string)m["error"] != null ? "整理失败"
                      : (int)m["count"] > 0        ? "已整理"
                                                   : "待整理";
        m.Remove("file");
        m.Remove("job");
        return m;
    }
 static JObject[] Answers(string where,params object[] args)=>Q("select id,meetingId,version,status,content,indexState from answers "+where,args).Select(a=>{
        a["content"] = JObject.Parse((string)a["content"]);
        return a;}).ToArray();
 static JObject Detail(long id)
 {
     lock (gate) return JObject.FromObject(
         new { meeting = Summary(One(summary + "where id=?", id)),
               transcript = (string)One("select transcript from meetings where id=?", id)["transcript"],
               answers = Answers("where meetingId=? order by id", id) });
 }
 static long Create(JObject b)
 {
     lock (gate)
     {
         Q("insert into meetings(title,transcript,createdAt) values(?,?,?)", b["title"],
           (string)b["transcript"] ?? "", DateTime.UtcNow.ToString("o"));
         return (long)One("select last_insert_rowid() id")["id"];
     }
 }
 static string SearchText(JToken c) => string.Join(
     " ", new[] { "question", "aliases", "condition", "context" }.Select(k => (string)c[k] ?? ""));
 static void Change(long id, JArray changes)
 {
     Tx(() =>
        {
            int n = ((string)One("select transcript from meetings where id=?", id)["transcript"])
                        .Split('\n')
                        .Length;
            foreach (var a in changes)
            {
                var c = (JObject)a["content"];
                string s = (string)a["status"];
                if (!new[] { "APPROVED", "DRAFT", "RETURNED", "DISCARDED" }.Contains(s) ||
                    string.IsNullOrWhiteSpace((string)c["question"]))
                    throw Error("请填写问题和处理状态");
                if (s == "APPROVED" && string.IsNullOrWhiteSpace((string)c["answer"]))
                    throw Error("正式入库需要填写回答");
                if ((c["evidence"] as JArray ?? new JArray()).Any(v => (int)v < 1 || (int)v > n))
                    throw Error("引用行号超出原文范围");
                string state = s == "APPROVED" ? "PENDING" : "NONE";
    if((long?)a["id"]>0)
    {
        var prev =
            One("select version,content,indexState from answers where id=? and meetingId=?", a["id"], id);
        if ((long)prev["version"] != (long)a["version"])
            throw Error("问答已变更，请刷新");
        bool keep = s == "APPROVED" && (string)prev["indexState"] == "READY" &&
                    SearchText(JObject.Parse((string)prev["content"])) == SearchText(c);
        Q("update answers set content=?,status=?,version=version+1,indexState=?,vector=case when ?='1' " +
          "then vector end where id=?",
          Json(c), s, keep ? "READY" : state, keep ? 1 : 0, a["id"]);
    }
    else
        Q("insert into answers(meetingId,status,content,indexState) values(?,?,?,?)", id, s, Json(c), state);
            }
        });
 }
 static Dictionary<long, float[]> vectors;
 static float[] Unit(float[] v)
 {
     double norm = Math.Sqrt(v.Sum(x => (double)x * x));
     if (v.Length != 1024 || !(norm > 0))
         throw Error("向量维度或内容异常");
     return v.Select(x => (float)(x / norm)).ToArray();
 }
 static object Nearest(float[] query)
 {
     var u = Unit(query);
     lock (gate)
     {
         if (vectors == null)
             vectors =
                 Q("select id,vector from answers where status='APPROVED' and indexState='READY'")
                     .ToDictionary(a => (long)a["id"],
                                   a => Unit(JsonConvert.DeserializeObject<float[]>((string)a["vector"])));
         return vectors
             .Select(p =>
                     {
                         double score = 0;
                         for (int i = 0; i < u.Length; i++)
                             score += u[i] * p.Value[i];
                         return new { p.Key, score };
                     })
             .Where(x => x.score > 0.42)
             .OrderByDescending(x => x.score)
             .Take(8)
             .Select(x => Answers("where id=?", x.Key).Single())
             .ToArray();
     }
 }
}
