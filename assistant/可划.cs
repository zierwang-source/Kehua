using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using F = System.Windows.Forms;
using Path = System.IO.Path;
using B = System.Windows.Controls.Button;
using P = System.Windows.Controls.StackPanel;
class Job
{
    public string id = Guid.NewGuid().ToString("N"), name, note = "", clock = "", alarm = "", rule = "";
    public DateTime start, end, original, done, due;
    public int status, delay, lead = -1;
    public string finish = "";
    public bool important, sound, canUndoDelay;
    public bool Includes(DateTime d)
    {
        return start <= d && end >= d;
    }
}
class Repeat
{
    public string id = Guid.NewGuid().ToString("N"), name, kind = "每周", days = "五", time = "16:00";
    public string note = "", clock = "", finish = "";
    public int span;
    public static Repeat FromEvent(Job j, string kind)
    {
        return new Repeat { name = j.name,
                            note = j.note,
                            since = j.start,
                            kind = kind,
                            clock = j.clock,
                            finish = j.finish,
                            time = j.alarm,
                            span = (j.end - j.start).Days,
                            days = kind == "每周"   ? "日一二三四五六" [(int)j.start.DayOfWeek].ToString()
                                   : kind == "每月" ? j.start.Day.ToString()
                                   : kind == "每年" ? j.start.ToString("MM-dd")
                                                    : "" };
    }
    public Job Occurrence(DateTime d)
    {
        return new Job { rule = id,     name = name,           note = note,
                         start = d,     end = d.AddDays(span), original = d.AddDays(span),
                         clock = clock, finish = finish,       alarm = time };
    }
    public bool paused;
    public DateTime since = DateTime.Today;
    public bool Matches(DateTime d)
    {
        if (paused || d < since)
            return false;
        switch (kind)
        {
        case "每天":
            return true;
        case "每个工作日":
            return (int)d.DayOfWeek >= 1 && (int)d.DayOfWeek <= 5;
        case "每周":
            return days.Contains("日一二三四五六" [(int)d.DayOfWeek].ToString());
        case "每月":
            return days == d.Day.ToString() || (days == "月末" && d.AddDays(1).Month != d.Month);
        default:
            return days == d.ToString("MM-dd");
        }
    }
}
class Data
{
    public int motion = 1;
    public int theme, skin, widget;
    public bool motionChosen, meetingWidget;
    public List<Job> jobs = new List<Job>();
    public List<Repeat> rules = new List<Repeat>();

    public double x = -1, y = -1, rx = -1, ry = -1;
    public DateTime last = DateTime.Today;
#if !DISTRIBUTE
    public static Data Sample()
    {
        var s = new Data();
        Action<string, int, int, int, string, string> add = (n, b, e, k, c, m) =>
        {
            var d = DateTime.Today;
            s.jobs.Add(new Job { name = n, start = d.AddDays(b), end = d.AddDays(e), original = d.AddDays(e),
                                 status = k, clock = c, note = m, done = k == 0 ? DateTime.MinValue : d.AddDays(e) });
        };
        add("团队月会", 0, 0, 0, "15:00", "核对本月进展，确认下月工作安排。");
        add("整理演示材料", 0, 0, 0, "", "整理年会汇报材料。");
        add("月度数据分析", 0, 0, 0, "", "核对本月和上月的汇总表。");
        add("整理周会纪要", 0, 0, 1, "", "");
        add("整理测试反馈", 0, 0, 1, "", "");
        add("整理测试结果", 1, 6, 0, "", "示例排期，可拖动调整。");
        add("汇总下周安排", 2, 4, 0, "", "");
        add("测试准备", -4, -1, 1, "", "");
        s.rules.Add(new Repeat { name = "填写下周工作计划", paused = true });
        s.rules.Add(new Repeat { name = "撰写月度 OKR", kind = "每月", days = "月末", time = "09:00", paused = true });
        return s;
    }
#endif
}
static class Store
{
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string path, out IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr arg, IntPtr err);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int len, out IntPtr stmt, IntPtr tail);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_finalize(IntPtr stmt);
    static IntPtr db;
    static JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static byte[] U(string s)
    {
        return System.Text.Encoding.UTF8.GetBytes(s + "\0");
    }
    static void Run(string s)
    {
        if (sqlite3_exec(db, U(s), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0)
            throw new IOException("无法保存本地数据");
    }
    public static Data Read(string file, bool samples)
    {
        if (sqlite3_open16(file, out db) != 0)
            throw new IOException(file);
        Run("CREATE TABLE IF NOT EXISTS demo(id INTEGER PRIMARY KEY, content TEXT)");
        return Load(samples);
    }
    public static Data Load(bool samples = false)
    {
        IntPtr st;
        sqlite3_prepare_v2(db, U("SELECT content FROM demo WHERE id=1"), -1, out st, IntPtr.Zero);
        string val = sqlite3_step(st) == 100 ? Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)) : null;
        sqlite3_finalize(st);
        if (val == null)
#if DISTRIBUTE
            return new Data();
#else
            return samples ? Data.Sample() : new Data();
#endif
        // JavaScriptSerializer reads its date format as UTC. Calendar boundaries use local time.
        var d = js.Deserialize<Data>(val);
        d.last = Local(d.last);
        foreach (var j in d.jobs)
        {
            j.start = Local(j.start);
            j.end = Local(j.end);
            j.original = Local(j.original);
            j.done = Local(j.done);
            j.due = Local(j.due);
        }
        foreach (var r in d.rules)
            r.since = Local(r.since);
        return d;
    }
    static DateTime Local(DateTime d)
    {
        return d != DateTime.MinValue && d.Kind == DateTimeKind.Utc ? d.ToLocalTime() : d;
    }
    public static void Save(Data d)
    {
        Run("INSERT OR REPLACE INTO demo VALUES(1,'" + js.Serialize(d).Replace("'", "''") + "')");
    }
}
// Cubic corners meet straight edges tangentially. Keep layout, focus and shadow outside the painted path.
public class SmoothBorder : Border
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = Math.Min(Math.Min(w, h) / 2, CornerRadius.TopLeft * 1.22),
               k = r * .30;
        if (w <= 0 || h <= 0)
            return;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r, 0), true, true);
            c.LineTo(new Point(w - r, 0), true, false);
            c.BezierTo(new Point(w - k, 0), new Point(w, k), new Point(w, r), true, false);
            c.LineTo(new Point(w, h - r), true, false);
            c.BezierTo(new Point(w, h - k), new Point(w - k, h), new Point(w - r, h), true, false);
            c.LineTo(new Point(r, h), true, false);
            c.BezierTo(new Point(k, h), new Point(0, h - k), new Point(0, h - r), true, false);
            c.LineTo(new Point(0, r), true, false);
            c.BezierTo(new Point(0, k), new Point(k, 0), new Point(r, 0), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Background, BorderThickness.Left > 0 ? new Pen(BorderBrush, BorderThickness.Left) : null, g);
        Kehua.SurfaceFinish(dc, g, Background, w, h);
    }
}
partial class Kehua
{
    static Data s;
    static Window w, side, large, editor;
    static Canvas surface;
    const double Ball = 52, Edge = 8, DockSize = 64;
    static bool waitForExit;
    static F.NotifyIcon tray;
    static DateTime day = DateTime.Today, focus = DateTime.Today;
    static int level = 2, period = 1;
    static bool finished, wasFinished;
    static Job hover;
    static List<Window> alerts = new List<Window>();
    static readonly string[] statuses = { "未完成", "已完成", "已取消" };
    const string A = "Accent", TextAccent = "TextAccent", Ink = "Ink", Mut = "Muted", White = "Paper", On = "OnAccent",
                 Wash = "Tint", Soft = "Hover", Hair = "Hair", Rail = "Rail";
    static readonly string[] roles = { A, TextAccent, Ink, Mut, White, Wash, Soft, Hair, On, Rail };
    static readonly Dictionary<string, string> palettes = new Dictionary<string, string> {
        { "原版珊瑚", "FA604B BD3E2C 202124 65686C FFFFFF F2F5F8 E9EDF0 DDE0E2 FFFFFF BFC3C6" },
        { "瓷白湖蓝", "1667CE 1255A8 162639 526578 FFFFFF F8FAFD E5F0FF CEDBEA FFFFFF 9AABBE" },
        { "暖白松绿", "137364 096254 1E312C 526760 FFFFFC F6F6EF E0EEE7 CFDAD1 FFFFFF 9BAD9F" },
        { "纸白朱红", "CF4236 B43227 262628 606065 FFFFFF FAFAFA F3EAE8 DADADB FFFFFF ACAEB2" },
        { "雾紫靛蓝", "6749C4 5235AB 292438 635C75 FFFFFF F6F4FC EBE5FA D9D3E9 FFFFFF AAA2BC" },
        { "石墨冰蓝", "78B9FF 99CBFF EAF1FB B1BED0 273240 18212D 344559 49596D 102033 75859A" },
        { "炭灰琥珀", "F1B45E FFCA7E F6F1E8 C8BFB2 343330 232321 49443A 56534C 282116 898376" },
    };
    // Keep brush identity so open windows and templates update together.
    static readonly Dictionary<string, SolidColorBrush> colorsByRole =
        roles.ToDictionary(k => k, k => new SolidColorBrush());
    static readonly Dictionary<string, SolidColorBrush> brushes =
        roles.ToDictionary(k => k, k => LiveBrush(colorsByRole[k]));

    // A binding prevents WPF templates from freezing the shared brush.
    static SolidColorBrush LiveBrush(Brush source, double opacity = 1)
    {
        var brush = new SolidColorBrush { Opacity = opacity };
        System.Windows.Data.BindingOperations.SetBinding(
            brush, SolidColorBrush.ColorProperty,
            new System.Windows.Data.Binding("Color") { Source = source,
                                                       Mode = System.Windows.Data.BindingMode.OneWay });
        return brush;
    }
    static Rect area
    {
        get {
            return SystemParameters.WorkArea;
        }
    }
    static Brush C(string v)
    {
        SolidColorBrush brush;
        return brushes.TryGetValue(v, out brush) ? brush : (Brush) new BrushConverter().ConvertFromString(v);
    }
    static T Add<T>(Panel p, T v)
        where T : UIElement
    {
        p.Children.Add(v);
        return v;
    }
    static T At<T>(Canvas p, T v, double x, double y)
        where T : UIElement
    {
        Add(p, v);
        Canvas.SetLeft(v, x);
        Canvas.SetTop(v, y);
        return v;
    }
    static FontFamily UiFont;
    static readonly FontWeight BodyWeight = FontWeights.Normal, HeadingWeight = FontWeights.Bold;
    static TextBlock T(string v, double size = 15, string col = null, bool bold = false)
    {
        return new TextBlock { Text = v,
                               FontFamily = UiFont,
                               FontSize = size,
                               Foreground = C(col ?? Ink),
                               FontWeight = bold ? HeadingWeight : BodyWeight,
                               VerticalAlignment = VerticalAlignment.Center,
                               TextTrimming = TextTrimming.CharacterEllipsis };
    }
    static Border Card(UIElement v, Brush bg, double r = 18, bool shadow = false)
    {
        if (s != null && r >= 10)
        {
            if (s.skin == 3 || s.skin == 6)
                r = Math.Min(r, 6);
            if (Notebook)
                r = Math.Min(r, 16);
            if (s.skin == 2)
                r = Math.Min(r, 15);
        }
        var b = new SmoothBorder { Child = v, Background = bg, CornerRadius = new CornerRadius(r) };
        if (shadow)
            b.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = .10 };
        return b;
    }
    static P Row()
    {
        return new P { Orientation = Orientation.Horizontal };
    }
    static readonly Dictionary<string, string> Icons =
        new Dictionary<string, string> { { "新增事件", "plus" },   { "周期提醒", "bell" },  { "日历", "calendar-days" },
                                         { "设置", "settings-2" }, { "‹", "chevron-left" }, { "›", "chevron-right" } };
    static Viewbox Icon(string name, string col, double size = 20)
    {
        var grid = new Canvas { Width = 24, Height = 24 };
        Add(grid,
            new System.Windows.Shapes.Path { Data = (Geometry)Application.Current.FindResource("lucide." + name),
                                             Stroke = C(col), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
                                             StrokeStartLineCap = PenLineCap.Round,
                                             StrokeEndLineCap = PenLineCap.Round });
        return new Viewbox { Child = grid,
                             Width = size,
                             Height = size,
                             VerticalAlignment = VerticalAlignment.Center,
                             HorizontalAlignment = HorizontalAlignment.Center,
                             IsHitTestVisible = false };
    }
    static B Btn(string label, Action click, bool primary = false, double width = 0, bool stretch = false,
                 bool press = true)
    {
        var b = new B { Content = label,
                        FontFamily = UiFont,
                        Foreground = C(primary ? On : Ink),
                        Background = C(primary ? A : "Transparent"),
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(10, 5, 10, 5),
                        MinHeight = 34,
                        Cursor = Cursors.Hand,
                        Margin = new Thickness(2),
                        FontSize = 14 };
        if (Icons.ContainsKey(label))
        {
            var iconRow = Row();
            Add(iconRow, Icon(Icons[label], primary ? On : Mut));
            if (label.Length > 1)
                Add(iconRow, T(label, 14, primary ? On : Ink)).Margin = new Thickness(6, 0, 0, 0);
            b.Content = iconRow;
            System.Windows.Automation.AutomationProperties.SetName(b, label);
        }
        if (width > 0)
            b.Width = width;
        var bd = new FrameworkElementFactory(typeof(SmoothBorder));
        bd.SetResourceReference(Border.CornerRadiusProperty, "ControlRadius");
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                    stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty,
                    stretch ? VerticalAlignment.Stretch : VerticalAlignment.Center);
        bd.AppendChild(cp);
        b.Template = new ControlTemplate(typeof(B)) { VisualTree = bd };
        if(primary && Journal)b.Effect=InkShadow();
        b.MouseEnter += (o, e) => b.Background = primary ? C(A) : C(Soft);
        b.MouseLeave += (o, e) => b.Background = C(primary ? A : "Transparent");
        if(press){
            b.PreviewMouseLeftButtonDown+=(o,e)=>Press(b,true);
            b.LostMouseCapture+=(o,e)=>Press(b,false);
        }
        b.Click += (o, e) => click();
        return b;
    }
    static Window Win(string title, bool popup = false)
    {
        var v = new Window { Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"),
                             Title = title,
                             FontFamily = UiFont,
                             FontWeight = BodyWeight,
                             FontSize = 15,
                             Background = C(White),
                             Foreground = C(Ink),
                             UseLayoutRounding = true,
                             ShowInTaskbar = !popup };
        TextOptions.SetTextFormattingMode(v, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(v, TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(v, TextHintingMode.Animated);
        if (popup)
        {
            v.WindowStyle = WindowStyle.None;
            v.ResizeMode = ResizeMode.NoResize;
            v.AllowsTransparency = true;
            v.Background = Brushes.Transparent;
            v.Topmost = true;
            v.SizeToContent = SizeToContent.WidthAndHeight;
        }
        return v;
    }
    static void CloseSide()
    {
        if (side != null)
            side.Close();
        side = null;
        hover = null;
    }
    static double Clamp(double x, double a, double b)
    {
        return Math.Max(a, Math.Min(b, x));
    }
    static void Save()
    {
        Store.Save(s);
    }
    static void Refresh(bool keepDetail = false)
    {
        CloseSide();
        Save();
        Draw();
        if (large != null)
        {
            if (detail != null)
                calendarDirty = true;
            if (!keepDetail)
                RenderLarge();
        }
    }
    static Job First(List<Job> q, DateTime now)
    {
        return q.Where(j => j.clock != "")
                   .OrderBy(j => Math.Abs((day.Add(TimeSpan.Parse(j.clock)) - now).TotalMinutes))
                   .FirstOrDefault() ??
               q.FirstOrDefault();
    }
    static void Schedule(Job j)
    {
        j.due = DateTime.MinValue;
        if (j.status != 0)
            return;
        if (j.lead >= 0 && j.clock != "")
            j.due = j.start.Add(TimeSpan.Parse(j.clock)).AddMinutes(-j.lead);
        else if (j.alarm != "")
            j.due = j.start.Add(TimeSpan.Parse(j.alarm));
    }
    static IEnumerable<Job> Upcoming(DateTime start, DateTime end)
    {
        foreach (var r in s.rules.Where(x => !x.paused))
        {
            var first = start.AddDays(-r.span);
            if (first <= DateTime.Today)
                first = DateTime.Today.AddDays(1);
            if (first < r.since)
                first = r.since;
            for (var d = first; d <= end; d = d.AddDays(1))
                if (r.Matches(d) && !s.jobs.Any(j => j.rule == r.id && j.start == d))
                    yield return r.Occurrence(d);
        }
    }
    static void Roll(DateTime d)
    {
        foreach (var j in s.jobs.Where(q => q.status == 0 && q.rule == "" && q.end < d))
        {
            j.delay += (d - j.end).Days;
            j.start = j.end = d;
            j.canUndoDelay = false;
            Schedule(j);
        }
        foreach (var r in s.rules.Where(q => q.Matches(d)))
            if (!s.jobs.Any(j => j.rule == r.id && j.start == d))
            {
                var j = r.Occurrence(d);

                Schedule(j);
                s.jobs.Add(j);
            }
        s.last = d;
    }
    static void Postpone(Job j, bool fromWidget)
    {
        Func<DateTime, DateTime, string> range = (a, b) =>
            a.ToString("yyyy年M月d日 ddd") + (a == b ? "" : " 至 " + b.ToString("yyyy年M月d日 ddd"));
        string message = j.name + "\n\n原日期  " + range(j.start, j.end) + "\n延期至  " +
                         range(j.start.AddDays(1), j.end.AddDays(1));
        if (!Confirm(message, true, "确认延期"))
            return;
        focus = j.start.AddDays(1);
        compact = true;
        Change(j, 3);
        if (fromWidget)
            ShowJob(j, true);
    }
    static void Change(Job j, int k, bool keepDetail = false)
    {
        if (k == 2 && !Confirm("确认取消该事件？"))
            return;
        Point? pos = null;
        if (Motion && surface != null && level == 2)
        {
            var row = Find<DockPanel>(surface).FirstOrDefault(x => x.Tag == j);
            if (row != null)
                pos = row.TranslatePoint(new Point(), surface);
        }
        if (k == 3)
        {
            j.delay++;
            j.canUndoDelay = true;
            j.start = j.start.AddDays(1);
            j.end = j.end.AddDays(1);
        }
        else
        {
            j.status = k;
            j.done = k == 0 ? DateTime.MinValue : DateTime.Now;
        }
        Schedule(j);
        foreach (var a in alerts.Where(v => v.Tag == j).ToArray())
            Dismiss(a);
        bool leaveDetail = k == 2 && detail == j;
        Refresh(keepDetail || leaveDetail);
        if (leaveDetail)
            BackToCalendar();
        if (k != 0)
            TaskFeedback(j, k, pos);
    }
    static Canvas Ring(int n, int done)
    {
        var c = new Canvas { Width = 88, Height = 88, Cursor = Cursors.Hand,
                             ToolTip = "可划 · 点击展开或收起，拖动移动，右键打开菜单" };
        c.ToolTip = done + "/" + n + "　" + c.ToolTip;
        if (Widget != 0)
        {
            c.Background = Brushes.Transparent;
            At(c, new ProgressArt(Widget, n == 0 ? 0 : (double)done / n), 0, 0);
        }
        else
        {
            At(c, new Ellipse { Width = 88, Height = 88, Fill = C(White) }, 0, 0);
            int count = Math.Max(1, n);
            double gap = Math.Min(.23, 1.45 / count), th = Math.Min(6, 110.0 / count);
            for (int i = 0; i < count; i++)
            {
                double a = i * 2 * Math.PI / count + gap / 2, b = (i + 1) * 2 * Math.PI / count - gap / 2;
                Func<double, Point> pt = u => new Point(44 + 38 * Math.Sin(u), 44 - 38 * Math.Cos(u));
                var fig = new PathFigure { StartPoint = pt(a) };
                fig.Segments.Add(
                    new ArcSegment(pt(b), new Size(38, 38), 0, b - a > Math.PI, SweepDirection.Clockwise, true));
                At(c,
                   new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { fig }),
                                                    Stroke = C(i < done ? A : Hair), StrokeThickness = th,
                                                    StrokeStartLineCap = PenLineCap.Round,
                                                    StrokeEndLineCap = PenLineCap.Round },
                   0, 0);
            }
            var txt = T(done + "/" + n, n > 9 ? 18 : 23);
            txt.Width = 88;
            txt.TextAlignment = TextAlignment.Center;
            At(c, txt, 0, n > 9 ? 31 : 27);
        }
        Point start = new Point();
        double ox = 0, oy = 0;
        bool moved = false;
        c.MouseLeftButtonDown += (o, e) =>
        {
            start = c.PointToScreen(e.GetPosition(c));
            w.BeginAnimation(Window.LeftProperty, null);
            w.BeginAnimation(Window.TopProperty, null);
            ox = w.Left;
            oy = w.Top;
            moved = false;
            c.CaptureMouse();
        };
        c.MouseMove += (o, e) =>
        {
            if (!c.IsMouseCaptured)
                return;
            var p = c.PointToScreen(e.GetPosition(c));
            var v = PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(p - start);
            if (v.Length > 4)
                moved = true;
            if (moved)
            {
                CloseSide();
                w.Left = ox + v.X;
                w.Top = oy + v.Y;
            }
        };
        c.MouseLeftButtonUp += (o, e) =>
        {
            if (!c.IsMouseCaptured)
                return;
            e.Handled = true;
            c.ReleaseMouseCapture();
            if (moved)
            {
                var center = c.TranslatePoint(new Point(44, 44), w);
                PlaceBall(w.Left + center.X, w.Top + center.Y);
                Save();
            }
            else
            {
                level = level == 0 ? 1 : 0;
                day = DateTime.Today;
            }
            double oldX = w.Left, oldY = w.Top;
            Draw();
            if (moved && Motion && level != 0)
            {
                w.BeginAnimation(Window.LeftProperty, Frames(Pace, 0, false, oldX, w.Left));
                w.BeginAnimation(Window.TopProperty, Frames(Pace, 0, false, oldY, w.Top));
            }
        };
        c.MouseRightButtonUp += (o, e) =>
        {
            level = 2;
            Draw();
        };
        return c;
    }

    static void PlaceBall(double cx, double cy)
    {
        s.x = Clamp(cx - 44, area.Left - 44, area.Right - 44);
        s.y = Clamp(cy - 44, area.Top - 12, area.Bottom - 76);
        if (cx <= area.Left + Ball / 2 + 12 || cx >= area.Right - Ball / 2 - 12)
        {
            level = 0;
            waitForExit = true;
        }
    }

    static void DockBall(Canvas ring, bool showChange)
    {
        bool left = s.x + 44 < area.Left + area.Width / 2;
        var host = surface;
        host.ClipToBounds = true;
        var tab = At(host,
                     new Border { Width = Edge + 5, Height = 38, Background = C(A), CornerRadius = new CornerRadius(6),
                                  Cursor = Cursors.Hand, ToolTip = "可划" },
                     left ? -5 : DockSize - Edge, 13);
        double hidden = left ? -Ball : DockSize;
        Action<bool> reveal = open =>
        {
            host.Background = open ? C("#01000000") : null;
            tab.Visibility = open ? Visibility.Hidden : Visibility.Visible;
            ring.Visibility = open ? Visibility.Visible : Visibility.Hidden;
            ring.BeginAnimation(Canvas.LeftProperty, null);
            if (open && Motion)
                ring.BeginAnimation(Canvas.LeftProperty, Frames(155, 0, false, hidden, 6));
        };
        reveal(showChange);
        if (showChange)
        {
            var hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            hide.Tick += (o, e) =>
            {
                hide.Stop();
                if (surface == host && !host.IsMouseOver && !ring.IsMouseCaptured)
                    reveal(false);
            };
            hide.Start();
        }
        tab.MouseEnter += (o, e) =>
        {
            if (!waitForExit)
                reveal(true);
        };
        host.MouseLeave += (o, e) =>
        {
            waitForExit = false;
            if (!ring.IsMouseCaptured)
                reveal(false);
        };
        host.MouseLeftButtonUp += (o, e) =>
        {
            if (surface == host && !e.Handled)
            {
                level = 1;
                Draw();
            }
        };
        host.MouseRightButtonUp += (o, e) =>
        {
            if (surface == host)
            {
                level = 2;
                Draw();
            }
        };
        w.Left = left ? area.Left : area.Right - DockSize;
        w.Top = Clamp(s.y + 44 - DockSize / 2, area.Top, area.Bottom - DockSize);
    }

    static void Draw()
    {
        CloseSide();
        if (Fold())
            return;
        w.BeginAnimation(Window.LeftProperty, null);
        var previous = shown;
        shown = level;
        drawer = ribbon = null;
        var positions = new Dictionary<Job, double>();
        if (Motion && previous == 2 && level == 2 && surface != null)
            foreach (var r in Find<DockPanel>(surface).Where(r => r.Tag is Job))
                positions[(Job)r.Tag] = r.TranslatePoint(new Point(), surface).Y;
        var list = s.jobs.Where(j => j.Includes(day) && j.status != 2).ToList();
        var q = list.Where(j => j.status == 0).ToList();
        var done = list.Where(j => j.status == 1).ToList();
        var first = First(q, DateTime.Now);
        q.Remove(first);
        double x = level == 0 ? s.x : Clamp(s.x, area.Left + 6, area.Right - 339),
               y = Clamp(s.y, area.Top + 6, area.Bottom - 100);
        surface = new Canvas { Width = level == 0 ? DockSize : 348, Height = level == 0 ? DockSize : 116 };
        w.Content = surface;
        if (level == 2 && !s.meetingWidget)
        {
            var body = new P { Width = 270, Margin = new Thickness(0, 22, 0, 6) };
            var sc = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                                        MaxHeight = Math.Max(190, area.Height - 160) };
            var card = Card(sc, C(Wash), 28, true);
            card.Width = 274;
            At(surface, card, 55, 68);
            drawer = card;
            if (previous < 2)
                Unfold(card, false);
            foreach (var j in q)
                Item(body, j, false);
            if (done.Count > 0)
            {
                var completed = Btn("", () =>
                                        {
                                            finished = !finished;
                                            Draw();
                                        });
                var line = new Canvas { Width = 233, Height = 36 };
                At(line, new Rectangle { Width = 2, Height = 17, Fill = C(Hair) }, 13, 0);
                At(line, new Ellipse { Width = 18, Height = 18, Fill = C(A) }, 5, 9);
                At(line, Icon("check", On, 14), 7, 11);
                At(line, T("已完成（" + done.Count + "）", 15, Mut), 37, 7);
                var arrow = At(line, Icon("chevron-right", Mut), 210, 9);
                var turn = new RotateTransform(finished ? 90 : 0);
                arrow.RenderTransformOrigin = new Point(.5, .5);
                arrow.RenderTransform = turn;
                if (Motion && finished != wasFinished)
                    turn.BeginAnimation(RotateTransform.AngleProperty,
                                        Frames(Pace / 2, 0, false, finished ? 0 : 90, finished ? 90 : 0));
                wasFinished = finished;
                completed.Content = line;
                completed.MouseEnter += (o, e) => CloseSide();
                Add(body, completed);
                if (finished)
                    foreach (var j in done)
                        Item(body, j, true);
            }
            var more = Btn("更多",
                           () =>
                           {
                               detail = null;
                               focus = DateTime.Today;
                               period = 1;
                               compact = Styled;
                               Open("日历", true);
                           },
                           false, 226);
            more.Margin = new Thickness(10, 10, 10, 12);
            more.FontSize = 16;
            more.Background = C(White);
            more.MouseLeave += (o, e) => more.Background = C(White);
            more.MouseEnter += (o, e) => CloseSide();
            Add(body, more);
            card.Measure(new Size(274, double.PositiveInfinity));
            surface.Height = 84 + card.DesiredSize.Height;
        }
        if (level > 0)
        {
            var h = new P { Margin = new Thickness(42, 0, 15, 0), VerticalAlignment = VerticalAlignment.Center };
            if (s.meetingWidget)
                Add(h, T("会议助手", 18, Ink, true));
            else if (first != null && first.clock != "")
                Add(h, T(first.clock, 16, Ink, true));
            else if (day != DateTime.Today)
                Add(h, T(day.ToString("M月d日"), 14));
            if (!s.meetingWidget) Add(h, T(first == null ? (done.Count > 0 ? "全部完成" : "暂无事件") : first.name, 20));
            var bar = Card(h, C(White), 31, true);
            bar.Width = 274;
            bar.Height = 60;
            bar.Cursor = Cursors.Hand;
            At(surface, bar, 55, 28);
            h.Margin = new Thickness(42,0,88,0);
            h.ClipToBounds = true;
            ribbon = bar;
            var swap = Btn(s.meetingWidget ? "切到日历" : "切到会议", () => {
                s.meetingWidget = !s.meetingWidget;
                Save();
                level = 1;
                Draw();
                var face = surface.Children.OfType<Canvas>().Last();
                if (Motion) Enter(face, 0, Playful ? 7 : 3);
            });
            swap.FontSize = 12;
            swap.ToolTip = "切换悬浮球";
            At(surface, swap, 249, 40);
            if (previous < 1)
                Unfold(bar, true);
            bar.MouseLeftButtonUp += (o, e) =>
            {
                if (s.meetingWidget) { OpenMeetingFromWidget(); return; }
                if (level == 2 && first != null)
                {
                    ShowJob(first, true);
                    return;
                }
                level = level == 1 ? 2 : 1;
                Draw();
            };
            bar.MouseEnter += (o, e) =>
            {
                if (!s.meetingWidget && first != null)
                    Quick(first, bar);
            };
        }
        double inset = level == 0 ? 6 : 58 - Ball / 2;
        var ring = At(surface, Ring(list.Count, done.Count), inset, inset);
        ring.LayoutTransform = new ScaleTransform(Ball / 88, Ball / 88);
        if (s.meetingWidget)
        {
            ring.Children.Clear();
            ring.Background = Brushes.Transparent;
            ring.ToolTip = "会议助手 · 点击展开";
            At(ring,new Ellipse { Width=84, Height=84, Fill=C(White), Stroke=C(A), StrokeThickness=4 },2,2);
            At(ring,new System.Windows.Shapes.Path { Data=Geometry.Parse("M39,29 C39,21 49,21 49,29 L49,44 C49,52 39,52 39,44 Z M32,41 L32,44 C32,60 56,60 56,44 L56,41 M44,56 L44,64 M36,64 L52,64"), Stroke=C(Ink), StrokeThickness=4, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round },0,0);
        }
        else if (Widget != 0 && lastTotal >= 0)
            ((ProgressArt)ring.Children[0]).Animate(lastTotal == 0 ? 0 : (double)lastDone / lastTotal);
        lastTotal = list.Count;
        if (level == 0)
        {
            bool showChange = !s.meetingWidget && Widget != 0 && Motion && !waitForExit && lastDone >= 0 && done.Count != lastDone;
            lastDone = done.Count;
            DockBall(ring, showChange);
            return;
        }
        waitForExit = false;
        if (!s.meetingWidget && lastDone >= 0)
            Progress(ring, lastDone, done.Count, list.Count);
        lastDone = done.Count;
        if (Motion && previous == 2 && level == 2)
        {
            surface.Measure(new Size(surface.Width, surface.Height));
            surface.Arrange(new Rect(0, 0, surface.Width, surface.Height));
            foreach (var r in Find<DockPanel>(surface).Where(r => r.Tag is Job))
            {
                double oldY;
                if (positions.TryGetValue((Job)r.Tag, out oldY))
                {
                    double dy = oldY - r.TranslatePoint(new Point(), surface).Y;
                    if (Math.Abs(dy) > 1)
                        Move(r, 0, dy);
                }
                else
                    Enter(r, 0, -12);
            }
        }

        w.Left = x - 14;
        w.Top = Math.Min(y - 14, area.Bottom - surface.Height + 5);
    }
    static void Item(P body, Job j, bool complete)
    {
        var row = new DockPanel { Height = 52, Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = j,
                                  AllowDrop = !complete };
        var rail = new Canvas { Width = 56, Height = 52 };
        At(rail, new Rectangle { Width = 2, Height = 52, Fill = C(Hair) }, 31, 0);
        At(rail, new Ellipse { Width = 17, Height = 17, Stroke = C(A), Fill = C(White), StrokeThickness = 1.5 }, 23,
           18);
        At(rail, new Ellipse { Width = 8, Height = 8, Fill = C(A) }, 27.5, 22.5);
        Add(row, rail);
        var labels = Add(row, new P { VerticalAlignment = VerticalAlignment.Center });
        Add(labels, T(j.name, 16, complete ? Mut : Ink));
        if (j.delay > 0)
            Add(labels, T("已延期" + j.delay + "次", 12, Mut));
        row.MouseEnter += (o, e) => Quick(j, row);
        Point p = new Point();
        row.MouseLeftButtonDown += (o, e) => p = e.GetPosition(row);
        row.MouseMove += (o, e) =>
        {
            if (!complete && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(row) - p).Length > 8)
            {
                CloseSide();
                DragDrop.DoDragDrop(row, j.id, DragDropEffects.Move);
            }
        };
        row.Drop += (o, e) =>
        {
            string id = e.Data.GetData(DataFormats.Text) as string;
            var from = s.jobs.FirstOrDefault(k => k.id == id);
            if (from != null && from != j)
            {
                int i = s.jobs.IndexOf(j);
                s.jobs.Remove(from);
                s.jobs.Insert(i, from);
                Refresh();
            }
        };
        row.MouseLeftButtonUp += (o, e) => ShowJob(j, true);
        Add(body, row);
    }
    static void Quick(Job j, FrameworkElement el)
    {
        if (hover == j && side != null)
            return;
        CloseSide();
        hover = j;
        var root = new P { Width = 350, Margin = new Thickness(12) };
        var row = Add(root, Row());
        if (j.status == 0)
        {
            Add(row, Btn("完成", () => Change(j, 1), true, 89));
            if (j.rule == "")
            {
                var postpone = Add(row, Btn("延期一天", () => Postpone(j, true), false, 88));
                postpone.Foreground = C(Ink);
                postpone.Background = C(Soft);
                postpone.MouseLeave += (o, e) => postpone.Background = C(Soft);
            }
            var cancel = Add(row, Btn("取消事件", () => Change(j, 2)));
            cancel.Foreground = C(TextAccent);
        }
        else
            Add(row, Btn("恢复", () => Change(j, 0)));
        Add(row, Btn("编辑", () => Edit(j, j.start)));
        if (!String.IsNullOrWhiteSpace(j.note))
        {
            var t = Add(root, T(j.note, 15));
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 23;
            t.MaxHeight = 46;
            t.Margin = new Thickness(9, 10, 8, 5);
            t.ToolTip = j.note;
        }
        side = Win("快捷操作", true);
        side.Owner = w;
        side.ShowActivated = false;
        var card = Card(root, C(White), 21, true);
        card.Margin = new Thickness(14);
        side.Content = card;
        double x = w.Left + w.ActualWidth - 14;
        side.Left = x + 420 < area.Right ? x - 7 : w.Left - 403;
        side.Top = Clamp(w.Top + el.TranslatePoint(new Point(0, el.ActualHeight / 2), surface).Y - 44, area.Top,
                         area.Bottom - 154);
        Enter(card, side.Left > w.Left ? -14 : 14, 0);
        side.Show();
    }
    static void ApplyTheme()
    {
        var r = Application.Current.Resources;
        r["UiFont"] = UiFont;
        if (s.theme < 0 || s.theme >= palettes.Count)
            s.theme = 0;
        LoadSkin();
        var colors = (s.skin == 0 ? palettes.Values.ElementAt(s.theme) : SkinColors[s.skin]).Split(' ');
        for (int i = 0; i < roles.Length; i++)
        {
            var brush = colorsByRole[roles[i]];
            brush.Color = (Color)ColorConverter.ConvertFromString("#" + colors[i]);
            r[roles[i]] = brushes[roles[i]];
        }
    }
    class DayControl : ContentControl
    {
        DateTime? selected;
        public event EventHandler SelectedDateChanged;
        readonly B button;
        readonly Popup popup;
        public DateTime? SelectedDate
        {
            get {
                return selected;
            }
            set {
                selected = value;
                PaintLabel();
                if (SelectedDateChanged != null)
                    SelectedDateChanged(this, EventArgs.Empty);
            }
        }
        void PaintLabel()
        {
            var row = Row();
            Add(row, Icon("calendar-days", A));
            var d = selected.Value;
            var stack = Add(row, new P { VerticalAlignment = VerticalAlignment.Center });
            var text = Add(
                stack,
                T(d == DateTime.Today ? "今天" : d.ToString(d.Year == DateTime.Today.Year ? "M月d日" : "yy/M/d"), 14));
            text.Margin = new Thickness(7, 0, 8, 0);
            Add(row, Icon("chevron-down", Mut, 15));
            button.Content = row;
            button.ToolTip = d.ToString("yyyy年M月d日");
        }
        public DayControl(DateTime d)
        {
            Width = 145;
            Height = 40;
            Margin = new Thickness(2);
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button = Btn("", () => OpenMonth(selected.Value));
            button.Padding = new Thickness(4);
            Content = button;
            SelectedDate = d;
            popup = new Popup { AllowsTransparency = true, PlacementTarget = button, Placement = PlacementMode.Bottom,
                                StaysOpen = false,         HorizontalOffset = -13,   VerticalOffset = -8 };
            Unloaded += (o, e) => popup.IsOpen = false;
        }
#if !DISTRIBUTE
        public void CaptureCalendar(string dir)
        {
            popup.Child.UpdateLayout();
            Snap((FrameworkElement)PresentationSource.FromVisual(popup.Child).RootVisual,
                 Path.Combine(dir, "date.png"));
            var target = selected.Value.Day == 1 ? 2 : 1;
            Find<B>(popup.Child)
                .First(b => Convert.ToString(b.Content) == target.ToString())
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(selected.Value.Day == target, "calendar selection");
        }
#endif
        public void OpenMonth(DateTime d)
        {
            var first = new DateTime(d.Year, d.Month, 1);
            var p = new P { Width = 280, Margin = new Thickness(14), Background = C(White) };
            var nav = Add(p, Row());
            Add(nav, Btn("‹", () => OpenMonth(first.AddMonths(-1)), false, 38));
            var title = Add(nav, T(first.ToString("yyyy年M月"), 16, Ink, true));
            title.TextAlignment = TextAlignment.Center;
            title.Width = 192;
            Add(nav, Btn("›", () => OpenMonth(first.AddMonths(1)), false, 38));
            var grid = Add(p, new UniformGrid { Columns = 7 });
            foreach (char k in "一二三四五六日")
            {
                var label = Add(grid, T(k.ToString(), 13, Mut));
                label.TextAlignment = TextAlignment.Center;
            }
            for (int i = 0; i < ((int)first.DayOfWeek + 6) % 7; i++)
                Add(grid, new Border());
            for (int i = 0; i < DateTime.DaysInMonth(first.Year, first.Month); i++)
            {
                var date = first.AddDays(i);
                var b = Add(grid, Btn(date.Day.ToString(),
                                      () =>
                                      {
                                          popup.IsOpen = false;
                                          SelectedDate = date;
                                      },
                                      date == selected));
                b.Padding = new Thickness(2);
                if (date == DateTime.Today && date != selected)
                    b.Foreground = C(Ink);
            }
            Add(p, Btn("今天",
                       () =>
                       {
                           popup.IsOpen = false;
                           SelectedDate = DateTime.Today;
                       }))
                .Foreground = C(Ink);
            var card = Card(p, C(White), 19, true);
            card.Margin = new Thickness(14);
            card.BorderBrush = (Brush)Application.Current.Resources["Hair"];
            card.BorderThickness = new Thickness(1);
            card.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, UiFont);
            popup.Child = card;
            Unfold(card, false);
            popup.IsOpen = true;
        }
    }
    static DayControl Date(DateTime d)
    {
        return new DayControl(d);
    }
    static TextBox Field(P p, string label, string value = "", bool multi = false)
    {
        bool plain = multi || label == "事件名称" || label == "提醒事项";
        if (!plain)
            Add(p, T(label, 13, Mut));
        var box = Add(p, new TextBox {
            Text = value, Tag = plain ? label : "", FontSize = plain && !multi ? 21 : 15,
            FontWeight = plain && !multi ? HeadingWeight : BodyWeight,
            Padding = plain ? new Thickness(1, 4, 1, 4) : new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 3, 0, 9), Background = C(White), Foreground = C(Ink), AcceptsReturn = multi,
            TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = multi ? 76 : 42,
            VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center,
            VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden
        });
        if (plain)
        {
            box.BorderThickness = new Thickness(0);
            box.SelectionOpacity = .28;
        }
        if (multi)
            Add(p, new Border { Height = 1, Background = (Brush)Application.Current.Resources["Hair"],
                                Margin = new Thickness(0, 0, 0, 12) });
        return box;
    }
    static ComboBox Pick(IEnumerable<string> values, string current)
    {
        return new ComboBox { ItemsSource = values.ToList(), SelectedItem = current, MinWidth = 118,     Height = 37,
                              Margin = new Thickness(3),     Foreground = C(Ink),    FontFamily = UiFont };
    }
    static bool Confirm(string text, bool question = true, string accept = "确定")
    {
        bool yes = false;
        Dialog("可划", (p, v) =>
                       {
                           Add(p, T(text, 17, Ink, true)).TextWrapping = TextWrapping.Wrap;
                           var row = Add(p, Row());
                           row.Margin = new Thickness(0, 18, 0, 0);
                           row.HorizontalAlignment = HorizontalAlignment.Right;
                           if (question)
                               Add(row, Btn("取消", v.Close));
                           Add(row, Btn(accept,
                                        () =>
                                        {
                                            yes = true;
                                            v.Close();
                                        },
                                        true, 85));
                       });
        return yes;
    }
    sealed class ModalHost : Grid
    {
        readonly Border shade;
        public ModalHost(FrameworkElement content, double radius = 0)
        {
            Children.Add(content);
            shade = new SmoothBorder { Background = C("#18202B"), Opacity = 0, IsHitTestVisible = false,
                                       Margin = content.Margin, CornerRadius = new CornerRadius(radius) };
            Children.Add(shade);
        }
        public double ShadeOpacity
        {
            get {
                return shade.Opacity;
            }
        }
        public void Dim(bool active)
        {
            double from = shade.Opacity, to = active ? .30 : 0;
            shade.Opacity = to;
            shade.BeginAnimation(OpacityProperty, Motion ? Frames(active ? 150 : 120, 0, false, from, to) : null);
        }
    }
    static Grid CalendarHost
    {
        get {
            return (Grid)((ModalHost)large.Content).Children[0];
        }
    }
    static void Dialog(string title, Action<P, Window> fill)
    {
        CloseSide();
        var prev = editor;
        var v = Win(title, true);
        editor = v;
        v.ShowInTaskbar = false;
        v.Owner = prev ?? (large != null && large.WindowState != WindowState.Minimized ? large : w);
        v.Topmost = v.Owner.Topmost;
        // A click handler can open another dialog before ShowDialog returns.
        var owner = v.Owner.Content as ModalHost;
        v.Closed += (o, e) =>
        {
            editor = prev;
            if (owner != null)
                owner.Dim(false);
        };
        var p = new P { Width = 345, Margin = new Thickness(22) };
        var sc = new ScrollViewer { Content = p, MaxHeight = area.Height - 118,
                                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var sheet = new DockPanel();
        var rings=Spiral();
        rings.Margin=new Thickness(18,2,18,0);
        rings.SetResourceReference(UIElement.VisibilityProperty,"BindingVisible");
        DockTo(sheet,rings,Dock.Top);
        var scene=new Border{Height=46,Margin=new Thickness(2,2,2,0),CornerRadius=new CornerRadius(15,15,0,0),
            IsHitTestVisible=false,OpacityMask=new LinearGradientBrush(Colors.White,Colors.Transparent,90)};
        scene.SetResourceReference(UIElement.VisibilityProperty,"SceneVisible");
        scene.SetResourceReference(Border.BackgroundProperty,"SceneBrush");
        DockTo(sheet,scene,Dock.Top);
        Add(sheet,sc);
        var card=Card(sheet,C(title=="事件"?Wash:White),23);
        card.SetResourceReference(Border.CornerRadiusProperty,"PopupRadius");
        card.SetResourceReference(UIElement.EffectProperty,"DialogShadow");
        card.Margin = new Thickness(15);
        v.Content = new ModalHost(card, card.CornerRadius.TopLeft);
        fill(p, v);
        v.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape)
                v.Close();
        };
        if (v.Owner != w)
            v.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        else
        {
            v.Left = Clamp(w.Left + 344 + 415 < area.Right ? w.Left + 330 : w.Left - 410, area.Left, area.Right - 420);
            v.Top = Clamp(w.Top, area.Top, Math.Max(area.Top, area.Bottom - 650));
        }
        v.MouseLeftButtonDown += (o, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                v.DragMove();
        };
        Enter(card);
        if (owner != null)
            owner.Dim(true);
        v.ShowDialog();
    }
    static void Footer(P p, Window v, Action save)
    {
        var row = Add(p, Row());
        row.Margin = new Thickness(0, 12, 0, 0);
        row.HorizontalAlignment = HorizontalAlignment.Right;
        Add(row, Btn("取消", v.Close));
        Add(row, Btn("保存", save, true, 86));
    }
    static TextBox TimeField(P p, string label, string value)
    {
        var row = Add(p, Row());
        Add(row, T(label, 14, Mut)).Width = 191;
        var field = Add(row, new TextBox { Text=value, Tag="9 或 930", Width=94, Height=36,
            Margin=new Thickness(2,4,0,4), TextAlignment=TextAlignment.Center, ToolTip="9 表示九点，930 表示九点半" });
        System.Windows.Automation.AutomationProperties.SetName(field,label);
        var popup=new Popup { PlacementTarget=field, Placement=PlacementMode.Bottom, StaysOpen=false, AllowsTransparency=true };
        var button=Add(row,Btn("⌄",()=>{
            var columns=Row();
            var content=new P { Margin=new Thickness(10) };
            Add(content,columns);
            var text=NormalizeTime(field.Text);
            var initial=text!=null && text.Length>0 ? TimeSpan.Parse(text) : DateTime.Now.TimeOfDay;
            Func<string,int,int,ListBox> column=(name,count,index)=>{
                var group=Add(columns,new P{Margin=new Thickness(3)});
                Add(group,T(name,13,Mut));
                var list=Add(group,new ListBox{Width=68,Height=136,Background=C(White),Foreground=C(Ink),
                    FontFamily=UiFont,BorderThickness=new Thickness(0)});
                System.Windows.Automation.AutomationProperties.SetName(list,name);
                for(int i=0;i<count;i++)list.Items.Add(i.ToString("00"));
                list.SelectedIndex=index;
                list.Loaded+=(o,e)=>list.ScrollIntoView(list.SelectedItem);
                list.PreviewMouseWheel+=(o,e)=>{
                    list.SelectedIndex=Math.Max(0,Math.Min(count-1,list.SelectedIndex-Math.Sign(e.Delta)));
                    list.ScrollIntoView(list.SelectedItem);
                    e.Handled=true;
                };
                return list;
            };
            var hours=column("时",24,initial.Hours);
            var minutes=column("分",60,initial.Minutes);
            Add(content,Btn("确定",()=>{
                field.Text=hours.SelectedItem+":"+minutes.SelectedItem;
                popup.IsOpen=false;
            },true));
            var card=Card(content,C(White),12,true);card.Margin=new Thickness(10);
            popup.Child=card;popup.IsOpen=true;
        },false,36));
        button.ToolTip="滚动选择时间";
        System.Windows.Automation.AutomationProperties.SetName(button,label+"，滚动选择时间");
        field.Unloaded+=(o,e)=>popup.IsOpen=false;
        return field;
    }

    static string NormalizeTime(string input)
    {
        string s=input.Trim().Replace('：',':');
        if(s.Length==0)return "";
        if(!s.Contains(":")){
            if(s.Length>4 || s.Any(c=>c<'0'||c>'9'))return null;
            s=s.Length<=2?s+":00":s.Insert(s.Length-2,":");
        }
        DateTime parsed;
        return DateTime.TryParseExact(s,new[]{"H:mm","HH:mm"},System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out parsed)?parsed.ToString("HH:mm"):null;
    }

    static bool Time(TextBox field)
    {
        string value=NormalizeTime(field.Text);
        if(value==null)return false;
        field.Text=value;
        return true;
    }
    static void Warn(string msg)
    {
        Confirm(msg, false);
    }
    sealed class EventTimePicker
    {
        readonly P content = new P { Margin = new Thickness(10,6,10,6) };
        readonly Border panel;
        readonly TextBox manual;
        readonly P wheels = Row();
        readonly ScrollViewer hour, minute;
        readonly B rolling, typing;
        B active;

        Action<string> commit;

        public EventTimePicker(Window window)
        {
            panel = new Border { Child=content, Background=C(Wash), CornerRadius=new CornerRadius(14) };
            var modes = Add(content,Row());
            modes.HorizontalAlignment = wheels.HorizontalAlignment = HorizontalAlignment.Center;
            rolling = Add(modes,Btn("滚动选择",()=>Mode(false)));
            typing = Add(modes,Btn("手动输入",()=>Mode(true)));
            var band = new Grid { Margin=new Thickness(0,4,0,4) };
            Add(content,band);
            Add(band,new Border { Height=28,Width=150,CornerRadius=new CornerRadius(9),Background=C(Soft) });
            Add(band,wheels);
            hour = Wheel("小时",24);
            minute = Wheel("分钟",60);
            manual = Add(content,new TextBox { Width=105,Height=36,VerticalContentAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Center,FontSize=19,Margin=new Thickness(0,8,0,8) });
            System.Windows.Automation.AutomationProperties.SetName(manual,"手动输入时间");
            manual.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Apply();}};
            var actions = Add(content,Row());
            actions.HorizontalAlignment=HorizontalAlignment.Right;
            Add(actions,Btn("取消选择",Close));
            Add(actions,Btn("确定",Apply));
            window.PreviewKeyDown+=(o,e)=>{if(active!=null && e.Key==Key.Escape){e.Handled=true;Close();}};
        }

        ScrollViewer Wheel(string label,int count)
        {
            var items=new P { Margin=new Thickness(0,28,0,28) };
            var view=Add(wheels,new ScrollViewer { Content=items,Width=66,Height=84,Focusable=true,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                CanContentScroll=false,PanningMode=PanningMode.VerticalOnly });
            System.Windows.Automation.AutomationProperties.SetName(view,label);
            for(int i=0;i<count;i++){
                int index=i;
                var text=Add(items,T(i.ToString("00"),16,Ink));
                text.Height=28;text.TextAlignment=TextAlignment.Center;text.Padding=new Thickness(0,2,0,0);
                text.Cursor=Cursors.Hand;
                text.MouseLeftButtonUp+=(o,e)=>{view.ScrollToVerticalOffset(index*28);e.Handled=true;};
            }
            var slide=new TranslateTransform();
            items.RenderTransform=slide;
            view.ScrollChanged+=(o,e)=>{
                if(Motion && e.ViewportHeightChange==0 && Math.Abs(e.VerticalChange)==28)
                    slide.BeginAnimation(TranslateTransform.YProperty,Frames(125,0,false,e.VerticalChange,0));
                int selected=(int)Math.Round(view.VerticalOffset/28);
                for(int i=0;i<count;i++)items.Children[i].Opacity=i==selected?1:.52;
            };
            view.PreviewMouseWheel+=(o,e)=>{view.ScrollToVerticalOffset((Math.Round(view.VerticalOffset/28)-Math.Sign(e.Delta))*28);e.Handled=true;};
            view.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Up || e.Key==Key.Down){
                view.ScrollToVerticalOffset((Math.Round(view.VerticalOffset/28)+(e.Key==Key.Up?-1:1))*28);e.Handled=true;}};
            return view;
        }

        string WheelValue(){return ((int)Math.Round(hour.VerticalOffset/28)).ToString("00")+":"+((int)Math.Round(minute.VerticalOffset/28)).ToString("00");}
        void SetWheels(string value){
            TimeSpan t=TimeSpan.Parse(String.IsNullOrEmpty(value)?"09:00":value);
            hour.ScrollToVerticalOffset(t.Hours*28);minute.ScrollToVerticalOffset(t.Minutes*28);
        }
        void Mode(bool type){
            var band=(Grid)wheels.Parent;
            if(type && !manual.IsVisible)manual.Text=WheelValue().Replace(":","");
            string value=NormalizeTime(manual.Text);
            if(!type && value==null){Warn("请输入有效时间。");return;}
            band.Visibility=type?Visibility.Collapsed:Visibility.Visible;
            manual.Visibility=type?Visibility.Visible:Visibility.Collapsed;
            rolling.FontWeight=type?BodyWeight:HeadingWeight;
            typing.FontWeight=type?HeadingWeight:BodyWeight;
            if(type){manual.Focus();manual.SelectAll();}else SetWheels(value);
        }
        public void Open(P slot,B button,string value,Action<string> setter){
            bool same=active==button;Close();if(same)return;
            active=button;commit=setter;
            Add(slot,panel);
            manual.Text=value;Mode(false);panel.UpdateLayout();SetWheels(value);
            Grow(panel);
        }
        void Apply(){ TryApply(); }
        public bool TryApply(){
            if(active==null)return true;
            string value=manual.IsVisible?NormalizeTime(manual.Text):WheelValue();
            if(value==null){Warn("请输入有效时间。");return false;}
            commit(value);Close();return true;
        }
        public void Close(){
            if(active==null)return;
            ((P)panel.Parent).Children.Remove(panel);active.Focus();active=null;
        }
    }
    static void Edit(Job j, DateTime d)
    {
        Dialog("事件",
               (p, v) =>
               {
                   var header=Add(p,new DockPanel());
                   DockTo(header,Btn("取消",v.Close),Dock.Left);
                   Action save=null;
                   DockTo(header,Btn("保存",()=>save(),true),Dock.Right);
                   var heading=Add(header,T(j==null?"新建日程":"编辑日程",19,Ink,true));
                   heading.HorizontalAlignment=HorizontalAlignment.Center;
                   heading.VerticalAlignment=VerticalAlignment.Center;
                   Func<P> section=()=>{
                       var group=new P {Margin=new Thickness(10,6,10,6)};
                       Add(p,new Border {Child=group,Background=C(White),CornerRadius=new CornerRadius(16),
                           Margin=new Thickness(0,9,0,0)});
                       return group;
                   };
                   var intro=section();
                   var name=Field(intro,"事件名称",j==null?"":j.name);
                   var note=Field(intro,"事件描述",j==null?"":j.note,true);
                   intro.Children.RemoveAt(intro.Children.Count-1);
                   note.Height=double.NaN; note.MinHeight=40; note.MaxHeight=92;
                   var dates=section();
                   var allRow=Add(dates,new DockPanel {Height=40});
                   var all= new CheckBox {IsChecked=j==null || (j.clock=="" && j.finish==""),VerticalAlignment=VerticalAlignment.Center};
                   System.Windows.Automation.AutomationProperties.SetName(all,"全天");
                   DockTo(allRow,all,Dock.Right);
                   Add(allRow,T("全天",15)).VerticalAlignment=VerticalAlignment.Center;
                   var picker=new EventTimePicker(v);
                   string time=j==null?"":j.clock,finish=j==null?"":j.finish,alarm=j==null?"":j.alarm;
                   Func<P,string,DayControl,Func<string>,Action<string>,B> timeRow=(group,label,date,get,set)=>{
                       var line=Add(group,new DockPanel {MinHeight=42});
                       var slot=Add(group,new P());
                       B button=null;
                       Action paint=()=>button.Content=(get()==""?(date==null?(j!=null && j.lead>=0?"沿用相对提醒":"不提醒"):"选择时间"):get())+"　›";
                       button=Btn("",()=>picker.Open(slot,button,get(),value=>{set(value);paint();}));
                       button.Foreground=C(Mut);paint();
                       System.Windows.Automation.AutomationProperties.SetName(button,label+"时间");
                       DockTo(line,button,Dock.Right);
                       if(date!=null){date.Width=124;DockTo(line,date,Dock.Right);}
                       Add(line,T(label,15)).VerticalAlignment=VerticalAlignment.Center;
                       return button;
                   };
                   var start=Date(j==null?d:j.start);
                   var end=Date(j==null?d:j.end);
                   var beginButton=timeRow(dates,"开始",start,()=>time,x=>time=x);
                   var endButton=timeRow(dates,"结束",end,()=>finish,x=>finish=x);
                   Action syncAll=()=>{
                       picker.Close();
                       beginButton.Visibility=endButton.Visibility=all.IsChecked==true?Visibility.Collapsed:Visibility.Visible;
                       if(all.IsChecked!=true && time=="" && finish==""){
                           time="09:00";finish="10:00";beginButton.Content=time+"　›";endButton.Content=finish+"　›";
                       }
                   };
                   syncAll();all.Click+=(o,e)=>syncAll();
                   var options=section();
                   timeRow(options,"提醒",null,()=>alarm,x=>alarm=x);
                   ComboBox repeat=null;
                   if(j==null){
                       var more=new P {Visibility=Visibility.Collapsed};
                       var toggle=Add(options,Btn("更多设置",()=>{
                           bool open=more.Visibility!=Visibility.Visible;
                           more.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                           if(open)Grow(more);
                       }));
                       toggle.HorizontalAlignment=HorizontalAlignment.Left;
                       Add(options,more);
                       var cycle=Add(more,new DockPanel());
                       repeat=Pick(new[]{"不重复","每天","每个工作日","每周","每月","每年"},"不重复");
                       DockTo(cycle,repeat,Dock.Right);Add(cycle,T("重复周期",14,Mut)).VerticalAlignment=VerticalAlignment.Center;
                   }
                   DateTime old = d;
                   start.SelectedDateChanged += (o, e) =>
                   {
                       if (start.SelectedDate.HasValue)
                       {
                           if (end.SelectedDate == old || end.SelectedDate < start.SelectedDate)
                               end.SelectedDate = start.SelectedDate;
                           old = start.SelectedDate.Value;
                       }
                   };
                   v.Loaded += (o, e) => name.Focus();
                   save = () =>
                          {
                              if(!picker.TryApply())return;
                              string savedTime=all.IsChecked==true?"":time, savedFinish=all.IsChecked==true?"":finish;
                              if (name.Text.Trim() == "" || !start.SelectedDate.HasValue ||
                                  !end.SelectedDate.HasValue || end.SelectedDate < start.SelectedDate ||
                                  
                                  (start.SelectedDate == end.SelectedDate && savedTime != "" && savedFinish != "" &&
                                   TimeSpan.Parse(savedFinish) < TimeSpan.Parse(savedTime)))
                              {
                                  Warn("请检查名称、起止日期和时间。时间可输入 9、930 或 15:00。");
                                  return;
                              }
                              var k = j ?? new Job();
                              if (j == null && (string)repeat.SelectedItem == "不重复")
                              {
                                  s.jobs.Add(k);
                                  k.original = end.SelectedDate.Value;
                              }
                              bool reschedule = j == null || k.start != start.SelectedDate || k.alarm != alarm ||
                                                k.clock != savedTime;
                              k.name = name.Text.Trim();
                              k.note = note.Text;
                              if (k.start != start.SelectedDate.Value || k.end != end.SelectedDate.Value)
                                  k.canUndoDelay = false;
                              k.start = start.SelectedDate.Value;
                              k.end = end.SelectedDate.Value;
                              k.finish = savedFinish;
                              if (alarm != "" || savedTime == "")
                                  k.lead = -1;
                              k.clock = savedTime;
                              k.alarm = alarm;
                              if (reschedule)
                                  Schedule(k);
                              if (repeat != null && (string)repeat.SelectedItem != "不重复")
                              {
                                  string kind = (string)repeat.SelectedItem;
                                  s.rules.Add(Repeat.FromEvent(k, kind));
                                  Roll(DateTime.Today);
                              }
                              if (large != null && detail == null)
                                  focus = k.start;
                              Saved(v);
                              Refresh();
                          };
               });
    }

    static void Rules()
    {
        Dialog("周期提醒",
               (p, v) =>
               {
                   Action paint = null;
                   paint = () =>
                   {
                       p.Children.Clear();
                       Add(p, T("周期提醒", 21, Ink, true));
                       foreach (var r in s.rules)
                       {
                           var head = Add(p, new DockPanel { Margin = new Thickness(0, 21, 0, 4) });
                           var sw = new CheckBox { IsChecked = !r.paused, ToolTip = r.paused ? "恢复" : "暂停",
                                                   VerticalAlignment = VerticalAlignment.Center };
                           DockPanel.SetDock(sw, Dock.Right);
                           Add(head, sw);
                           var glyph = Card(Icon(Icons["周期提醒"], A), C(Wash), 12);
                           glyph.Width = 40;
                           glyph.Height = 40;
                           glyph.Margin = new Thickness(0, 0, 12, 0);
                           Add(head, glyph);
                           var lines = Add(head, new P());
                           Add(lines, T(r.name, 16, Ink, true));
                           Add(lines, T(r.kind + (r.kind == "每周" ? "" : " ") + r.days + "    " + r.time, 14, Mut))
                               .Margin = new Thickness(0, 5, 0, 0);
                           sw.Click += (o, e) =>
                           {
                               r.paused = sw.IsChecked != true;
                               SyncRule(r);
                               sw.ToolTip = r.paused ? "恢复" : "暂停";
                               SwitchMotion(sw);
                           };
                           var bar = Add(p, Row());
                           bar.Margin = new Thickness(40, 0, 0, 8);
                           Add(bar, Btn("编辑",
                                        () =>
                                        {
                                            Rule(r);
                                            paint();
                                        }))
                               .Foreground = C(Ink);
                           var removeRule = Add(bar, Btn("删除", () =>
                                                                 {
                                                                     if (Confirm("删除这条周期提醒？"))
                                                                     {
                                                                         r.paused = true;
                                                                         s.rules.Remove(r);
                                                                         SyncRule(r);
                                                                         paint();
                                                                     }
                                                                 }));
                           removeRule.Margin = new Thickness(2);
                           removeRule.Foreground = C(TextAccent);
                           Add(p, new Border { Height = 1, Background = (Brush)Application.Current.Resources["Hair"] });
                       }
                       Add(p, new Border { Height = 15 });
                       Add(p, Btn("新增",
                                  () =>
                                  {
                                      Rule(null);
                                      paint();
                                  },
                                  true));
                       Add(p, Btn("关闭", v.Close));
                   };
                   paint();
               });
    }
    static void SyncRule(Repeat r)
    {
        s.jobs.RemoveAll(j => j.rule == r.id && j.start >= DateTime.Today && j.status == 0);
        Roll(DateTime.Today);
        Refresh();
    }
    static void Rule(Repeat r)
    {
        Dialog(
            "周期提醒",
            (p, v) =>
            {
                var k = r ?? new Repeat();
                var name = Field(p, "提醒事项", k.name);
                var note = Field(p, "事件描述", k.note, true);
                var kind = Add(p, Pick(new[] { "每天", "每个工作日", "每周", "每月", "每年" }, k.kind));
                var opts = Add(p, new P());
                var checks = new List<CheckBox>();
                ComboBox month = null;
                DayControl annual = null;
                Action render = () =>
                {
                    opts.Children.Clear();
                    checks.Clear();
                    string q = (string)kind.SelectedItem;
                    if (q == "每周")
                    {
                        var b = Add(opts, Row());
                        foreach (char ch in "一二三四五六日")
                            checks.Add(Add(
                                b, new CheckBox { Style = (Style)Application.Current.Resources["WeekDay"],
                                                  Content = ch.ToString(), IsChecked = k.days.Contains(ch.ToString()),
                                                  Foreground = C(Ink), Margin = new Thickness(5, 14, 4, 14) }));
                    }
                    if (q == "每月")
                        month =
                            Add(opts, Pick(Enumerable.Range(1, 31).Select(i => i.ToString()).Concat(new[] { "月末" }),
                                           k.kind == q ? k.days : "月末"));
                    if (q == "每年")
                        annual = Add(opts, Date(k.kind == q ? DateTime.Parse("2028-" + k.days) : DateTime.Today));
                };
                kind.SelectionChanged += (o, e) => render();
                render();
                var clock = TimeField(p, "开始时间", k.clock);
                var finish = TimeField(p, "结束时间", k.finish);
                var time = TimeField(p, "提醒时间", k.time);
                Footer(p, v,
                       () =>
                       {
                           string q = (string)kind.SelectedItem;
                           string days =
                               q == "每周"
                                   ? String.Concat(
                                         checks.Where(c => c.IsChecked == true).Select(c => c.Content.ToString()))
                               : q == "每月" ? (string)month.SelectedItem
                               : q == "每年" && annual.SelectedDate.HasValue
                                   ? annual.SelectedDate.Value.ToString("MM-dd")
                                   : "";
                           if (name.Text.Trim() == "" || !Time(time) || !Time(clock) || !Time(finish) ||
                               (k.span == 0 && clock.Text != "" && finish.Text != "" &&
                                TimeSpan.Parse(finish.Text) < TimeSpan.Parse(clock.Text)) ||
                               ((q == "每周" || q == "每年") && days == ""))
                           {
                               Warn("请检查提醒事项、日期和时间");
                               return;
                           }
                           k.name = name.Text.Trim();
                           k.note = note.Text;
                           k.clock = clock.Text;
                           k.finish = finish.Text;
                           k.kind = q;
                           k.days = days;
                           k.time = time.Text;
                           if (r == null)
                               s.rules.Add(k);
                           SyncRule(k);
                           Saved(v);
                       });
            });
    }
    static void Notify(Job j, bool preview)
    {
        var v = Win("可划", true);
        if (j.important)
            v.ShowInTaskbar = true;
        if (j.sound || j.important)
            System.Media.SystemSounds.Exclamation.Play();
        if (j.sound)
        {
            var ring = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            ring.Tick += (o, e) => System.Media.SystemSounds.Exclamation.Play();
            v.Closed += (o, e) => ring.Stop();
            ring.Start();
        }
        v.Tag = j;
        alerts.Add(v);
        v.Closed += (o, e) => alerts.Remove(v);
        var p = new P { Width = 370, Margin = new Thickness(18) };
        var bd = Card(p, C(White), 10, true);
        bd.Margin = new Thickness(13);
        v.Content = bd;
        var title = Add(p, T(j.important ? "可划 · 重要提醒" : "可划", 13, Mut));
        title.Cursor = Cursors.SizeAll;
        title.MouseLeftButtonDown += (o, e) =>
        {
            v.DragMove();
            s.rx = v.Left;
            s.ry = v.Top;
            Save();
        };
        Add(p, T(j.name, 19, Ink, true));
        var countdown = Add(p, T("", 14, Ink));
        Action tick = () =>
        {
            if (j.clock == "")
            {
                countdown.Visibility = Visibility.Collapsed;
                return;
            }
            int n = (int)Math.Ceiling((j.start.Add(TimeSpan.Parse(j.clock)) - DateTime.Now).TotalMinutes);
            countdown.Text = j.clock + "  " + (n > 0 ? n + "分钟后开始" : n == 0 ? "现在开始" : "已到时间");
        };
        tick();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timer.Tick += (o, e) => tick();
        timer.Start();
        v.Closed += (o, e) => timer.Stop();
        if (j.note != "")
        {
            var text = Add(p, T(j.note, 14, Ink));
            text.TextWrapping = TextWrapping.Wrap;
            text.MaxHeight = 85;
        }
        var row = Add(p, new UniformGrid { Columns = 3, Margin = new Thickness(0, 14, 0, 0) });
        Action<string, Action> button = (label, act) =>
        {
            var b = Add(row, Btn(label, act));
            b.Background = C(White);
            b.Foreground = C(Ink);
            b.MouseEnter += (o, e) => b.Background = C(Soft);
            b.MouseLeave += (o, e) => b.Background = C(White);
        };
        button("知道了", () => Dismiss(v));
        var options = Add(
            p, new UniformGrid { Columns = 4, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 7, 0, 0) });
        Action<DateTime> later = d =>
        {
            if (!preview)
            {
                j.due = d;
                Save();
            }
            else
            {
                var tm = new DispatcherTimer { Interval = d - DateTime.Now };
                tm.Tick += (o, e) =>
                {
                    tm.Stop();
                    Notify(j, true);
                };
                tm.Start();
            }
            Dismiss(v);
        };
        foreach (int n in new[] { 5, 15, 30 })
        {
            var item = Add(options, Btn(n + "分钟", () => later(DateTime.Now.AddMinutes(n))));
            item.Foreground = C(Ink);
            item.MouseEnter += (o, e) => item.Background = C(Soft);
        }
        var custom =
            Add(options, Btn("自定义", () => Dialog("稍后提醒", (panel, win) =>
                                                                {
                                                                    var num = Field(panel, "多少分钟后再次提醒", "10");
                                                                    Footer(panel, win,
                                                                           () =>
                                                                           {
                                                                               int n;
                                                                               if (!int.TryParse(num.Text, out n) ||
                                                                                   n < 1 || n > 525600)
                                                                               {
                                                                                   Warn("请输入有效分钟数");
                                                                                   return;
                                                                               }
                                                                               win.Close();
                                                                               later(DateTime.Now.AddMinutes(n));
                                                                           });
                                                                })));
        custom.Foreground = C(Ink);
        custom.MouseEnter += (o, e) => custom.Background = C(Soft);
        button("稍后提醒", () =>
                           {
                               options.Visibility = options.IsVisible ? Visibility.Collapsed : Visibility.Visible;
                               v.UpdateLayout();
                               v.Top = Math.Min(v.Top, area.Bottom - v.ActualHeight);
                           });
        button("已完成", () =>
                         {
                             if (!preview)
                                 Change(j, 1);
                             else
                                 Dismiss(v);
                         });
        v.Left = Clamp(s.rx < 0 ? area.Right - 436 : s.rx, area.Left, area.Right - 435);
        v.Top = Clamp((s.ry < 0 ? area.Bottom - 255 : s.ry) - (alerts.Count - 1) * 220, area.Top, area.Bottom - 270);
        Enter(bd, Flow ? 0 : 40, Flow ? 28 : 0);
        v.Show();
    }
    static void Settings()
    {
        Dialog("设置", (p, v) =>
                       {
                           Add(p, T("设置", 22, Ink, true));
                           var fontRow = Add(p, new DockPanel { Margin = new Thickness(0, 16, 0, 0) });
                           DockTo(fontRow, T("微软雅黑", 15, Mut), Dock.Right);
                           Add(fontRow, T("界面字体", 16, Ink, true));
                           SkinSettings(p);
                           Add(p, new Border { Height = 1, Background = (Brush)Application.Current.Resources["Hair"],
                                               Margin = new Thickness(0, 15, 0, 12) });
                           Add(p, Btn("预览桌面提醒",
                                      () =>
                                      {
                                          v.Close();
                                          Notify(new Job { name = "日程提醒 · 演示", start = DateTime.Today,
                                                           clock = DateTime.Now.AddMinutes(15).ToString("HH:mm"),
                                                           note = "这是一条示例提醒。" },
                                                 true);
                                      }));

                           Add(p, Btn("关闭", v.Close));
                       });
    }
    static void Open(string title, bool fromBall = false)
    {
        if (flight != null)
            flight.Finish();
        bool launch = Motion && title == "日历" && detail == null &&
                      (fromBall || large == null || large.WindowState == WindowState.Minimized);
        Point origin = new Point();
        if (launch)
        {
            w.UpdateLayout();
            var ring = surface.Children.OfType<Canvas>().Last();
            origin = PresentationSource.FromVisual(ring).CompositionTarget.TransformFromDevice.Transform(
                ring.PointToScreen(new Point(44, 44)));
        }
        CloseSide();
        if (large == null)
        {
            large = Win(title);
            large.Width = Math.Min(920, area.Width - 40);
            large.Height = Math.Min(850, area.Height - 40);
            large.MinWidth = 560;
            large.MinHeight = 480;
            large.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            InstallCaption(large);
            large.SizeChanged += (o, e) => FitPaper();
            large.KeyDown += (o, e) =>
            {
                if (detail != null && e.Key == Key.Escape)
                {
                    e.Handled = true;
                    BackToCalendar();
                }
            };
            large.Closing += async (o,e)=>{
                if(meetingPage==null)return;
                e.Cancel=true;
                await System.Threading.Tasks.Task.Yield();
                if(await LeaveMeeting())large.Close();
            };
            large.Closed += (o, e) =>
            {
                if (movingSelection != null)
                    movingSelection.Finish();
                parts.Clear();
                calendarRoot = null;
                detailPage = null;
                large = null;
                detail = null;
            };
        }
        if(meetingPage!=null)
        {
            meetingPage.Visibility=Visibility.Collapsed;
            CalendarHost.Visibility=Visibility.Visible;
        }
        large.Title = "可划 · " + title;
        level = 0;
        Draw();
        RenderLarge(launch);
        if (launch)
            flight = new CalendarFlight(large, origin);
        try
        {
            if (large.WindowState == WindowState.Minimized)
                large.WindowState = WindowState.Normal;
            large.Show();
            large.Activate();
            if (flight != null)
                flight.Start();
        }
        catch
        {
            if (flight != null)
                flight.Finish();
            throw;
        }
    }
    static void MoveDates(Job j, int edge, int days)
    {
        if (days != 0)
            j.canUndoDelay = false;
        if (edge <= 0)
            j.start = j.start.AddDays(days);
        if (edge >= 0)
            j.end = j.end.AddDays(days);
        Schedule(j);
    }
    static void RenderLarge(bool launching = false)
    {
        if (flight != null)
            flight.Finish();
        if (detail != null)
        {
            RenderDetail();
            return;
        }
        detailPage = null;
        CalendarTransition(launching);
    }
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    static bool wasDown;
    static int away;
    static void Poll()
    {
        if (waitForExit && surface.Width == DockSize && !w.IsMouseOver)
            waitForExit = false;
        short mouse = GetAsyncKeyState(1);
        bool down = mouse < 0;
        bool outside = (down && !wasDown) || (mouse & 1) != 0;
        wasDown = down;
        if (side != null && !side.IsMouseOver && !w.IsMouseOver)
        {
            if (++away >= 4)
                CloseSide();
        }
        else
            away = 0;
        if (s.last != DateTime.Today)
        {
            day = DateTime.Today;
            Roll(day);
            Refresh();
        }
        foreach (var j in s.jobs
                     .Where(k => k.status == 0 && k.due != DateTime.MinValue && k.due <= DateTime.Now &&
                                 (k.rule == "" || k.start == DateTime.Today))
                     .ToList())
        {
            j.due = DateTime.MinValue;
            Save();
            Notify(j, false);
        }
        if (editor == null && level > 0 && outside && !w.IsMouseOver && (side == null || !side.IsMouseOver) &&
            Mouse.Captured == null && !Application.Current.Windows.OfType<Window>().Any(v => v.IsMouseOver))
        {
            level = 0;
            Draw();
        }
    }
    static void Serve(string pipeName)
    {
        var acl = new System.IO.Pipes.PipeSecurity();
        acl.AddAccessRule(new System.IO.Pipes.PipeAccessRule(
            System.Security.Principal.WindowsIdentity.GetCurrent().User, System.IO.Pipes.PipeAccessRights.FullControl,
            System.Security.AccessControl.AccessControlType.Allow));
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        while (true)
            using (var pipe = new System.IO.Pipes.NamedPipeServerStream(
                       pipeName, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte,
                       System.IO.Pipes.PipeOptions.None, 4096, 4096, acl))
            {
                pipe.WaitForConnection();
                try
                {
                    var reader = new StreamReader(pipe);
                    var writer = new StreamWriter(pipe, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
                    var line = reader.ReadLine();
                    if (line == null)
                        continue;
                    var q = json.Deserialize<Dictionary<string, object>>(line);
                    var result = w.Dispatcher.Invoke(new Func<object>(() => Request(q, json)));
                    writer.WriteLine(json.Serialize(result));
                }
                catch (IOException)
                {
                    continue;
                }
            }
    }
    static object Request(Dictionary<string, object> q, JavaScriptSerializer json)
    {
        string action = (string)q["action"];
        if (action == "tasks")
        {
            DateTime a = DateTime.Parse((string)q["start"]), b = DateTime.Parse((string)q["end"]);
            bool completed = (bool)q["completed"];
            string st = (string)q["status"];
            return new { tasks = (completed ? s.jobs.AsEnumerable() : s.jobs.Concat(Upcoming(a, b)))
                                     .Where(j => (st == "全部" || statuses[j.status] == st) &&
                                                 (completed ? j.status == 1 && j.done.Date >= a && j.done.Date <= b
                                                            : j.start <= b && j.end >= a))
                                     .Select(j => new { j.name, j.note, start = j.start.ToString("yyyy-MM-dd"),
                                                        end = j.end.ToString("yyyy-MM-dd"),
                                                        original = j.original.ToString("yyyy-MM-dd"), j.clock, j.finish,
                                                        j.lead, j.alarm, j.delay, status = statuses[j.status],
                                                        completedAt =
                                                            j.status == 1 ? j.done.ToString("yyyy-MM-dd HH:mm") : "" })
                                     .ToArray() };
        }
        if (action == "add")
        {
            var rows = json.ConvertToType<List<Dictionary<string, string>>>(q["items"]);
            var batch = new List<Job>();
            var cycles = new List<Repeat>();
            foreach (var r in rows)
            {

                var j = new Job { name = r["name"],
                                  note = r["note"],
                                  start = DateTime.Parse(r["start"]),
                                  end = DateTime.Parse(r["end"]),
                                  clock = r["clock"],
                                  finish = r.ContainsKey("finish") ? r["finish"] : "",
                                  alarm = r["alarm"] };
                j.original = j.end;
                Schedule(j);
                if (r.ContainsKey("repeat") && r["repeat"] != "不重复")
                    cycles.Add(Repeat.FromEvent(j, r["repeat"]));
                else
                    batch.Add(j);
            }
            s.jobs.AddRange(batch);
            s.rules.AddRange(cycles);
            if (cycles.Count > 0)
                Roll(DateTime.Today);
            Refresh();
            return new { added = rows.Count };
        }
        return new { error = "未知操作" };
    }
    static IEnumerable<TV> Find<TV>(DependencyObject root)
        where TV : DependencyObject
    {
        if (root is TV)
            yield return (TV)root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var item in Find<TV>(VisualTreeHelper.GetChild(root, i)))
                yield return item;
    }
#if !DISTRIBUTE
    static void Click(Window v, string label)
    {
        Find<B>(v)
            .First(b => Convert.ToString(b.Content) == label ||
                        System.Windows.Automation.AutomationProperties.GetName(b) == label)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void FormTest(string dir)
    {
        var d = DateTime.Today;
        w.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
                       {
                           var v = editor;
                           var fields = Find<TextBox>(v).ToList();
                           fields[0].Text = "月度数据分析";
                           fields[1].Text = "核对本月和上月的汇总表。";
                           v.UpdateLayout();
                           Snap(v, Path.Combine(dir, "edit.png"));
                           var date = Find<DayControl>(v).First();
                           date.OpenMonth(d);
                           date.CaptureCalendar(dir);
                           date.SelectedDate = d;
                           var all=Find<CheckBox>(v).First(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="全天");
                           all.IsChecked=false;
                           all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                           Click(v,"开始时间");
                           v.UpdateLayout();
                           Click(v,"手动输入");
                           Find<TextBox>(v).First(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="手动输入时间").Text="930";
                           Click(v,"确定");
                           Click(v,"结束时间");
                           v.UpdateLayout();
                           var minutes=Find<ScrollViewer>(v).First(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="分钟");
                           minutes.ScrollToVerticalOffset(15*28);
                           v.UpdateLayout();
                           Click(v,"确定");
                           Click(v, "更多设置");
                           v.UpdateLayout();
                           Snap(v, Path.Combine(dir, "expanded.png"));
                           Click(v, "保存");
                       }));
        Edit(null, d);
        Check(s.jobs.Last().name == "月度数据分析" && s.jobs.Last().clock=="09:30" && s.jobs.Last().finish=="10:15", "create with inline time picker");
        var j = s.jobs.Last();
        j.due = DateTime.Now.AddSeconds(-1);
        Poll();
        Check(alerts.Count == 1, "alert");
        var a = alerts[0];
        a.UpdateLayout();
        Snap(a, Path.Combine(dir, "alert.png"));
        Click(a, "知道了");
        Check(j.status == 0 && alerts.Count == 0, "dismiss");
        s.jobs.Remove(j);
        Refresh();
        w.UpdateLayout();
        var el = Find<DockPanel>(w).First();
        Quick(s.jobs[1], el);
        side.UpdateLayout();
        Snap(side, Path.Combine(dir, "actions.png"));
        CloseSide();
    }
    static void Check(bool ok, string what)
    {
        if (!ok)
            throw new Exception(what);
    }
    static void Test(string dir)
    {
        var d = DateTime.Today;
        Check(s.jobs.Count == 8, "seed");
        var j = s.jobs[2];
        MoveDates(j, 0, 2);
        MoveDates(j, 1, 3);
        Check(j.start == d.AddDays(2) && j.end == d.AddDays(5) && j.original == d, "drag");
        Change(j, 1);
        Check(j.status == 1, "done");
        Change(j, 0);
        Change(j, 3);
        Check(j.delay == 1, "defer");
        Check(s.rules.All(r => !r.Matches(d)), "paused");
        s.rules[0].paused = false;
        s.rules[0].kind = "每天";
        Roll(d);
        Roll(d);
        Check(s.jobs.Count(k => k.rule != "") == 1, "repeat");
        Roll(d.AddDays(2));
        Check(s.jobs[0].delay == 2 && s.jobs[0].start == d.AddDays(2), "roll");
        Save();
        File.WriteAllText(Path.Combine(dir, "test.txt"), "OK");
    }
    static void Snap(FrameworkElement v, string path)
    {
        v.UpdateLayout();
        foreach (var text in Find<TextBlock>(v).Where(t => t.IsVisible && !String.IsNullOrWhiteSpace(t.Text)))
        {
            GlyphTypeface glyph;
            var face = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch);
            Check(face.TryGetGlyphTypeface(out glyph) && glyph.StyleSimulations == StyleSimulations.None &&
                      glyph.FamilyNames.Values.Any(name => name.Contains("YaHei") || name.Contains("微软雅黑")),
                  "font " + path + " " + text.Text + " " + text.FontFamily);
        }
        var dpi = VisualTreeHelper.GetDpi(v);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(v.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(v.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(v);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using (var f = File.Create(path)) encoder.Save(f);
    }
#endif
    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiFont = new FontFamily("Microsoft YaHei");
        bool sandbox = args.Length > 0 && args[0] == "--sandbox";
#if DISTRIBUTE
        bool test = false;
#else
        bool test = args.Length > 0 && args[0] == "--test";
#endif
        still = test;
        string dir =
            test || sandbox
                ? args[1]
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KehuaDemo");
        Directory.CreateDirectory(dir);
        System.Threading.Mutex mutex = null;
        if (!test && !sandbox)
        {
            bool first;
            mutex = new System.Threading.Mutex(true, "Local\\KehuaDemoDesktop", out first);
            if (!first)
                return;
        }
        try
        {
            s = Store.Read(Path.Combine(dir, "demo.sqlite"), test || sandbox);
            if (!test)
                level = args.Contains("--show") ? 2 : 0;
            if (s.x == -1 && s.y == -1)
            {
                s.x = area.Left + Math.Max(72, area.Width * .19);
                s.y = area.Top + area.Height * .19;
            }
            using (var stream = typeof(Kehua).Assembly.GetManifestResourceStream("Theme.xaml")) app.Resources =
                (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
            if (!s.motionChosen && s.motion == 1)
                s.motion = 4;
            if(Styled)compact=true;
            ApplyTheme();
            Roll(DateTime.Today);
            Save();
            w = Win("可划", true);
            app.MainWindow = w;
            Draw();
            w.Show();
#if !DISTRIBUTE
            if (test)
            {
                w.UpdateLayout();
                Snap(w, Path.Combine(dir, "widget.png"));
                FormTest(dir);
                level = 2;
                Draw();
                w.UpdateLayout();
                Snap(w, Path.Combine(dir, "menu.png"));
                Action<string> capture = name => w.Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle, new Action(() =>
                                                                   {
                                                                       editor.UpdateLayout();
                                                                       Snap(editor, Path.Combine(dir, name + ".png"));
                                                                       editor.Close();
                                                                   }));
                capture("settings");
                Settings();
                capture("repeat");
                Rule(null);
                capture("rules");
                Rules();
                capture("confirm");
                Confirm("确认取消该事件？");
                capture("edit");
                Edit(s.jobs[1], day);
                level = 2;
                Draw();
                w.UpdateLayout();
                Click(w, "更多");
                large.UpdateLayout();
                Snap(large, Path.Combine(dir, "calendar.png"));
                var dateButton = Find<B>(large).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == day.ToString("yyyy-MM-dd"));
                var dateTarget = (Grid)dateButton.Parent;
                Func<double,double,bool> hitsDate = (x,y) => {
                    var hit = dateTarget.InputHitTest(dateButton.TranslatePoint(new Point(x,y),dateTarget)) as DependencyObject;
                    return hit == dateButton || (hit != null && dateButton.IsAncestorOf(hit));
                };
                Check(hitsDate(dateButton.ActualWidth / 2,25) && hitsDate(2,25) &&
                    !hitsDate(-2,25) && !hitsDate(0,0) && !hitsDate(dateButton.ActualWidth / 2,54), "date tile hit bounds");
                Click(large, day.ToString("yyyy-MM-dd"));
                large.UpdateLayout();
                Snap(large, Path.Combine(dir, "split.png"));
                w.Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle,
                    new Action(() =>
                               {
                                   var theme = Find<ComboBox>(editor).Single(c => c.Name == "PaletteChoice");
                                   var paper = (SolidColorBrush)C(White);
                                   Check(theme.SelectedIndex == 0, "original palette by default");
                                   for (int i = palettes.Count - 1; i >= 0; i--)
                                   {
                                       theme.SelectedIndex = i;
                                       Pump(60);
                                       var expected = palettes.Values.ElementAt(i).Split(' ')[4];
                                       Check(Store.Load().theme == i &&
                                                 paper.Color == (Color)ColorConverter.ConvertFromString("#" + expected),
                                             "live palette and saved selection");
                                       if (i >= 5)
                                           Snap(editor, Path.Combine(dir, "theme" + i + ".png"));
                                   }
                                   editor.Close();
                               }));
                Settings();
                TestCaption();
                TestSkins(dir);
                var originalMonth = parts["month"];
                Click(large, s.jobs[0].name);
                large.UpdateLayout();
                Check(detail == s.jobs[0], "detail");
                w.Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle,
                    new Action(() =>
                               {
                                   var v = editor;
                                   double dx = v.Left + v.ActualWidth / 2 - large.Left - large.ActualWidth / 2;
                                   double dy = v.Top + v.ActualHeight / 2 - large.Top - large.ActualHeight / 2;
                                   File.WriteAllText(Path.Combine(dir, "dialog-offset.txt"), dx + " " + dy);
                                   Check(v.Owner == large && !v.Topmost && Math.Abs(dx) < 3 && Math.Abs(dy) < 3,
                                         "confirmation centered over calendar: " + dx + ", " + dy);
                                   var host = (ModalHost)large.Content;
                                   Check(host.ShadeOpacity == .30, "calendar dimmed");
                                   w.Dispatcher.BeginInvoke(
                                       DispatcherPriority.ApplicationIdle,
                                       new Action(() =>
                                                  {
                                                      Check(host.ShadeOpacity == .30 &&
                                                                ((ModalHost)v.Content).ShadeOpacity == .30,
                                                            "nested dialog dims its owner");
                                                      Click(editor, "确定");
                                                  }));
                                   Warn("测试");
                                   Check(host.ShadeOpacity == .30 && ((ModalHost)v.Content).ShadeOpacity == 0,
                                         "nested close keeps calendar dimmed");
                                   Click(v, "取消");
                               }));
                Click(large, "取消事件");
                Check(detail.status == 0, "dismiss leaves event unchanged");
                Check(((ModalHost)large.Content).ShadeOpacity == 0, "calendar brightness restored");
                Snap(large, Path.Combine(dir, "detail.png"));
                Click(large, "返回");
                large.UpdateLayout();
                Check(ReferenceEquals(originalMonth, parts["month"]), "return keeps month");
                var times = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    ShowJob(s.jobs[0]);
                    large.UpdateLayout();
                    double enter = watch.Elapsed.TotalMilliseconds;
                    var back =
                        Find<B>(large).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "返回");
                    watch.Restart();
                    back.RaiseEvent(new RoutedEventArgs(B.ClickEvent));
                    large.UpdateLayout();
                    times.Add(enter.ToString("F2") + " " + watch.Elapsed.TotalMilliseconds.ToString("F2"));
                }
                File.WriteAllLines(Path.Combine(dir, "detail-ms.txt"), times);
                Click(large, "展开月历");
                large.UpdateLayout();
                Check(!compact && Find<B>(large).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) ==
                                                          s.jobs[0].name),
                      "visible task");
                Check(Find<B>(large).Count(b => System.Windows.Automation.AutomationProperties.GetName(b) ==
                                                "整理测试结果") >= 1,
                      "span");

                foreach (string tab in new[] { "年", "周", "日", "月" })
                {
                    large.UpdateLayout();
                    Click(large, tab);
                    large.UpdateLayout();
                    Snap(large, Path.Combine(dir, tab + ".png"));
                }
                string h, r;
                Check(Lunar(new DateTime(2026, 12, 9), out h, out r) == "冬月", "lunar");
                Lunar(new DateTime(2026, 12, 7), out h, out r);
                Check(h == "大雪", "term");
                var early = new Job { start = day, clock = "00:05", lead = 10 };
                Schedule(early);
                Check(early.due == day.AddMinutes(-5), "relative reminder");
                large.Close();
                MotionTest(dir);
                Test(dir);
                s = new Data();
                level = 2;
                Draw();
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => editor.Close()));
                Rule(null);
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                         new Action(() =>
                                                    {
                                                        Find<TextBox>(editor).First().Text = "首个事件";
                                                        Click(editor, "保存");
                                                    }));
                Edit(null, DateTime.Today);
                Check(s.jobs.Single().name == "首个事件" && Store.Load().jobs.Single().name == "首个事件",
                      "first event");
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                         new Action(() =>
                                                    {
                                                        Find<TextBox>(editor).First().Text = "每周事件";
                                                        Click(editor, "更多设置");
                                                        Find<ComboBox>(editor).Single().SelectedItem = "每周";
                                                        Click(editor, "保存");
                                                    }));
                Edit(null, DateTime.Today);
                Check(s.rules.Count == 1 && s.jobs.Count == 2 &&
                          Upcoming(DateTime.Today, DateTime.Today.AddDays(7)).Single().name == "每周事件",
                      "weekly event");
                for (int i = 0; i < 24; i++)
                    s.jobs.Add(new Job { name = "滚动测试" + i, start = day, end = day, original = day });
                period = 1;
                focus = day;
                compact = true;
                Open("日历");
                Pump(100);
                var agenda = (ScrollViewer)parts["agenda"];
                agenda.ScrollToVerticalOffset(220);
                Pump(80);
                double savedOffset = agenda.VerticalOffset;
                Check(savedOffset > 0, "scroll test setup");
                var eventCard = Find<B>(agenda).First(b => b.Content is Border);
                testingMotion = true;
                eventCard.RaiseEvent(new MouseButtonEventArgs(
                    Mouse.PrimaryDevice, Environment.TickCount,
                    MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
                Pump(220);
                Check(((ScaleTransform)((Border)eventCard.Content).RenderTransform).ScaleX < .99, "press stays down");
                eventCard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(260);
                Check(detail != null, "release opens detail");
                BackToCalendar();
                testingMotion = false;
                eventCard.RaiseEvent(new MouseButtonEventArgs(
                    Mouse.PrimaryDevice, Environment.TickCount,
                    MouseButton.Right) { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
                Pump(80);
                var menuClose = PresentationSource.CurrentSources.Cast<PresentationSource>()
                                    .Where(src => src.RootVisual != null && !(src.RootVisual is Window))
                                    .SelectMany(src => Find<B>(src.RootVisual))
                                    .First(b => (string)b.ToolTip == "延期一天");
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Click(editor, "取消")));
                menuClose.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(detail == null, "right click stays in calendar");
                ShowJob(s.jobs[0]);
                Pump(60);
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(large), 0,
                                           Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
                large.RaiseEvent(key);
                Pump(60);
                Check(detail == null && agenda.VerticalOffset == savedOffset, "escape keeps scroll");
                ShowJob(s.jobs[0]);
                large.UpdateLayout();
                var pageBefore = detailPage;
                var editButton = Find<B>(detailPage).First(b => (string)b.ToolTip == "编辑");
                var position = editButton.TranslatePoint(new Point(), large);
                testingMotion = true;
                Click(large, "完成");
                Pump(345);
                Check(detailPage == pageBefore && editButton.TranslatePoint(new Point(), large) == position &&
                          Store.Load().jobs[0].status == 1,
                      "completion saves without moving toolbar");
                Snap(large, Path.Combine(dir, "burst.png"));
                Click(large, "恢复");
                Check(Store.Load().jobs[0].status == 0, "undo during burst");
                Click(large, "完成");
                Pump(1450);
                Snap(large, Path.Combine(dir, "undo.png"));
                Click(large, "恢复");
                testingMotion = false;
                Click(large, "完成");
                large.UpdateLayout();
                Check(!Find<CompletionMark>(detailPage).Any(), "reduced motion");
                Click(large, "返回");
                Pump(100);
                Check(s.jobs[0].status == 1 && ((ScrollViewer)parts["agenda"]).VerticalOffset == savedOffset,
                      "refresh after completion keeps scroll");
                ShowJob(Upcoming(day.AddDays(7), day.AddDays(7)).Single());
                large.UpdateLayout();
                Check(detail.name == "每周事件" && editor == null, "future occurrence opens details");
                Click(large, "返回");
                large.Close();
                var boundary = new DateTime(day.Year + 1, 1, 1);
                var delayed = new Job { name = "跨月事件", start = boundary.AddDays(-1), end = boundary,
                                        original = boundary, alarm = "09:00" };
                s.jobs.Add(delayed);
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Click(editor, "取消")));
                Postpone(delayed, true);
                Check(delayed.delay == 0 && delayed.end == boundary, "cancel keeps date");
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                         new Action(() => Click(editor, "确认延期")));
                Postpone(delayed, true);
                large.UpdateLayout();
                Check(detail == delayed && focus == boundary && delayed.delay == 1 &&
                          delayed.due == boundary.AddHours(9) && Store.Load().jobs.Last().canUndoDelay,
                      "postpone from widget");
                Click(large, "返回");
                large.UpdateLayout();
                Check(focus == boundary && compact, "locate delayed event");
                ShowJob(delayed);
                large.UpdateLayout();
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Click(editor, "取消")));
                Click(large, "延期一天");
                Check(delayed.delay == 1, "second click needs confirmation");
                Click(large, "撤销本次延期");
                Check(delayed.delay == 0 && delayed.end == boundary && focus == boundary.AddDays(-1) &&
                          delayed.due == focus.AddHours(9) && !Store.Load().jobs.Last().canUndoDelay,
                      "undo postponement");
                var selectedDate = focus;
                int selectedPeriod = period;
                bool wasCompact = compact;
                large.UpdateLayout();
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Click(editor, "取消")));
                Click(large, "取消事件");
                Check(detail == delayed && delayed.status == 0, "dismiss keeps detail");
                w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Click(editor, "确定")));
                Click(large, "取消事件");
                large.UpdateLayout();
                Check(detail == null && calendarRoot.IsVisible && focus == selectedDate && period == selectedPeriod &&
                          compact == wasCompact,
                      "cancel returns to same calendar view");
                Check(Store.Load().jobs.Last().status == 2 &&
                          !Find<B>(calendarRoot).Any(b => b.ToolTip as string == delayed.name),
                      "cancel persists and removes event from calendar");
                large.Close();
                foreach (bool left in new[] { true, false })
                {
                    level = 2;
                    PlaceBall(area.Left + area.Width / 2, area.Top + 180);
                    Check(level == 2, "middle stays expanded");
                    Draw();
                    testingMotion = true;
                    PlaceBall(left ? area.Left + 15 : area.Right - 15, area.Top + 180);
                    Draw();
                    Pump(Pace + 200);
                    Check(level == 0 && surface.Width == DockSize && waitForExit &&
                              Math.Abs(w.Left - (left ? area.Left : area.Right - DockSize)) < 1,
                          "dock after drag");
                    var tab = surface.Children.OfType<Border>().Single();
                    var ball = surface.Children.OfType<Canvas>().Single();
                    tab.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                    Check(!ball.IsVisible, "release does not reopen");
                    surface.RaiseEvent(
                        new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                    tab.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                    Pump(220);
                    Check(ball.IsVisible && Math.Abs(ball.TranslatePoint(new Point(44, 44), surface).X - 32) < 1,
                          "edge reveal");
                    testingMotion = false;
                }
                TestLiveProgress(dir);
                app.Shutdown();
                return;
            }
#endif
            if (args.Contains("--calendar"))
                Open("日历");
            var worker =
                new System.Threading.Thread(() => Serve(sandbox ? args[2] : "KehuaDemoLocal")) { IsBackground = true };
            worker.Start();
            tray = new F.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(
                                          System.Reflection.Assembly.GetExecutingAssembly().Location),
                                      Text = "可划", Visible = true };
            Window trayMenu = null;
            Action restore = () =>
            {
                s.x = area.Left + area.Width * .2;
                s.y = area.Top + area.Height * .2;
                level = 2;
                Draw();
                w.Activate();
            };
            tray.DoubleClick += (o, e) => restore();
            tray.MouseUp += (o, e) =>
            {
                if (e.Button != F.MouseButtons.Right)
                    return;
                if (trayMenu != null)
                    trayMenu.Close();
                var popup = Win("可划", true);
                trayMenu = popup;
                var p = new P { Width = 160, Margin = new Thickness(7) };
                Action<string, Action> item = (label, action) => Add(p, Btn(label, () =>
                                                                                   {
                                                                                       popup.Close();
                                                                                       action();
                                                                                   }));
                item("显示可划", restore);
                item("日历", () =>
                             {
                                 detail = null;
                                 Open("日历", true);
                             });
                item("退出", async () => {if(meetingPage==null || await LeaveMeeting())app.Shutdown();});
                var card = Card(p, C(White), 17, true);
                card.Margin = new Thickness(14);
                popup.Content = card;
                var pos = F.Cursor.Position;
                var loc = PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(
                    new Point(pos.X, pos.Y));
                popup.Left = Clamp(loc.X - 100, area.Left, area.Right - 205);
                popup.Top = Clamp(loc.Y - 188, area.Top, area.Bottom - 202);
                popup.Closed += (a, b) => trayMenu = null;
                popup.Deactivated += (a, b) =>
                {
                    if (popup.IsVisible)
                        popup.Close();
                };
                Enter(card);
                popup.Show();
                popup.Activate();
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (o, e) => Poll();
            timer.Start();
            app.Run();
            GC.KeepAlive(mutex);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString());
            Environment.ExitCode = 1;
            if (!test)
                MessageBox.Show("可划运行出错：" + e.Message, "可划");
        }
        finally
        {
            if (tray != null)
                tray.Dispose();
        }
    }
}
