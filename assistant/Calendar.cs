using System;
using System.IO;
using System.Windows.Shell;
using System.Windows.Interop;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using B = System.Windows.Controls.Button;
using P = System.Windows.Controls.StackPanel;

partial class Kehua
{
    // Keep the caption outside the changing calendar page, under the modal shade.
    static void InstallCaption(Window window)
    {
        const double height=33, edge=5;
        var chrome=new WindowChrome{
            CaptionHeight=height-edge,ResizeBorderThickness=new Thickness(edge),
            // Keep a narrow DWM frame for the native shadow without adding layout padding.
            GlassFrameThickness=new Thickness(1),CornerRadius=new CornerRadius(0),
            UseAeroCaptionButtons=false
        };
        WindowChrome.SetWindowChrome(window,chrome);
        var pages=new Grid();
        var host=new ModalHost(pages);
        var caption=new DockPanel{Height=height,VerticalAlignment=VerticalAlignment.Top};
        host.Children.Insert(1,caption);
        window.Content=host;
        var actions=Row();
        actions.Margin=new Thickness(0,edge,edge,0);
        WindowChrome.SetIsHitTestVisibleInChrome(actions,true);
        DockTo(caption,actions,Dock.Right);
        var rings=Spiral();
        rings.Margin=new Thickness(22,2,12,0);
        rings.VerticalAlignment=VerticalAlignment.Top;
        rings.SetResourceReference(UIElement.VisibilityProperty,"BindingVisible");
        Add(caption,rings);

        const string square="M3,3 H13 V13 H3 Z";
        const string restore="M5,5 V2 H14 V11 H11 M2,5 H11 V14 H2 Z";
        System.Func<string,string,System.Action,B> button=(name,path,click)=>{
            var glyph=new System.Windows.Shapes.Path{
                Data=Geometry.Parse(path),Width=16,Height=16,Stroke=C(Ink),
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false
            };
            glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeThicknessProperty,"CaptionStroke");
            var b=Add(actions,Tap(name,glyph,click));
            b.Width=46;b.Height=height-edge;b.ToolTip=name;
            return b;
        };
        button("最小化","M3,8 H13",()=>SystemCommands.MinimizeWindow(window));
        var zoom=button("最大化",square,()=>{
            if(window.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(window);
            else SystemCommands.MaximizeWindow(window);
        });
        var close=button("关闭窗口","M3,3 L13,13 M13,3 L3,13",window.Close);
        var cross=(System.Windows.Shapes.Path)close.Content;
        close.MouseEnter+=(o,e)=>{close.Background=C("#C42B1C");cross.Stroke=Brushes.White;};
        close.MouseLeave+=(o,e)=>cross.Stroke=C(Ink);

        System.Action fit=()=>{
            bool max=window.WindowState==WindowState.Maximized;
            var inset=new Thickness();
            if(max && PresentationSource.FromVisual(host)!=null && host.ActualWidth>0){
                // Maximized resize borders can extend beyond this monitor's work area.
                var work=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
                var a=host.PointFromScreen(new Point(work.Left,work.Top));
                var z=host.PointFromScreen(new Point(work.Right,work.Bottom));
                inset=new Thickness(System.Math.Max(0,a.X),System.Math.Max(0,a.Y),
                    System.Math.Max(0,host.ActualWidth-z.X),System.Math.Max(0,host.ActualHeight-z.Y));
            }
            caption.Margin=inset;
            pages.Margin=new Thickness(inset.Left,inset.Top+height,inset.Right,inset.Bottom);
            ((System.Windows.Shapes.Path)zoom.Content).Data=Geometry.Parse(max?restore:square);
            string name=max?"还原":"最大化";
            zoom.ToolTip=name;
            System.Windows.Automation.AutomationProperties.SetName(zoom,name);
        };
        host.SizeChanged+=(o,e)=>fit();
        window.StateChanged+=(o,e)=>fit();
        fit();
    }

#if !DISTRIBUTE
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern System.IntPtr SendMessage(System.IntPtr hwnd,int message,System.IntPtr w,System.IntPtr l);
    static void TestCaption()
    {
        var hwnd=new WindowInteropHelper(large).Handle;
        var host=(ModalHost)large.Content;
        System.Func<double,double,System.IntPtr> point=(x,y)=>{
            var p=host.PointToScreen(new Point(x,y));
            return new System.IntPtr(((int)p.X&65535)|((int)p.Y<<16));
        };
        System.Func<double,double,int> hit=(x,y)=>SendMessage(hwnd,0x84,System.IntPtr.Zero,point(x,y)).ToInt32();
        Check(hit(80,17)==2,"native caption drag");
        Check(hit(2,100)==10 && hit(100,2)==12,"native resize edges");
        Check(hit(host.ActualWidth-28,18)==1,"interactive caption buttons");
        double width=large.ActualWidth;
        SendMessage(hwnd,0xA3,new System.IntPtr(2),point(80,17));
        Pump(240);
        Check(large.WindowState==WindowState.Maximized,"double-click maximize");
        Click(large,"还原");
        Pump(240);
        Check(large.WindowState==WindowState.Normal && System.Math.Abs(large.ActualWidth-width)<2,"restore bounds");
        Click(large,"最小化");
        Pump(220);
        Check(large.WindowState==WindowState.Minimized,"minimize");
        large.WindowState=WindowState.Normal;
        large.Activate();
        Pump(220);
    }

#endif
    static bool compact;
    static Job detail;
    const string Coral = A, Fog = Wash, Slate = Ink;
    static readonly System.Globalization.ChineseLunisolarCalendar lunar =
        new System.Globalization.ChineseLunisolarCalendar();
    static readonly Dictionary<string, string> dates = LoadDates();
    static Dictionary<string, string> LoadDates()
    {
        var map = new Dictionary<string, string>();
        using (var f = new StreamReader(typeof(Kehua).Assembly.GetManifestResourceStream("almanac")))
        {
            string line;
            while ((line = f.ReadLine()) != null)
                map[line.Substring(0, 10)] = line.Substring(11);
        }
        return map;
    }
    static readonly Dictionary<string, string> festivals =
        new Dictionary<string, string> { { "0101", "元旦" },      { "0501", "劳动节" }, { "1001", "国庆节" },
                                         { "1225", "圣诞节" },    { "1213", "公祭日" }, { "1220", "澳门回归" },
                                         { "1204", "国家宪法日" } };
    static readonly Dictionary<string, string> traditional =
        new Dictionary<string, string> { { "0101", "春节" },  { "0115", "元宵节" }, { "0505", "端午节" },
                                         { "0707", "七夕" },  { "0815", "中秋节" }, { "0909", "重阳节" },
                                         { "1208", "腊八节" } };
    static string Lunar(DateTime d, out string holiday, out string rest, bool full = false)
    {
        string term;
        dates.TryGetValue(d.ToString("yyyy-MM-dd"), out term);
        term = term ?? "";
        rest = term.StartsWith("休") || term.StartsWith("班") ? term.Substring(0, 1) : "";
        term = term.Substring(rest.Length);
        if (!festivals.TryGetValue(d.ToString("MMdd"), out holiday))
            holiday = term;
        if (d < lunar.MinSupportedDateTime || d > lunar.MaxSupportedDateTime)
            return "";
        int m = lunar.GetMonth(d), leap = lunar.GetLeapMonth(lunar.GetYear(d)), n = lunar.GetDayOfMonth(d);
        bool extra = m == leap;
        if (leap > 0 && m >= leap)
            m--;
        string fest;
        if (!extra && traditional.TryGetValue(m.ToString("00") + n.ToString("00"), out fest))
            holiday = fest;
        if (m == 12 && n >= 29 && lunar.GetDayOfMonth(d.AddDays(1)) == 1)
            holiday = "除夕";
        string month = (extra ? "闰" : "") + "正二三四五六七八九十冬腊"[m - 1] + "月";
        string num = n == 10   ? "初十"
                     : n == 20 ? "二十"
                     : n == 30 ? "三十"
                               : "初十廿" [n / 10].ToString() + "一二三四五六七八九"[n % 10 - 1];
        return full ? month + num : n == 1 ? month : num;
    }
    static string Hue(Job j)
    {
        return j.status == 0 ? Coral : Mut;
    }
    static B Tap(string name, object content, Action click)
    {
        var b = Btn("", click, false, 0, true);
        b.Content = content;
        b.Padding = new Thickness(0);
        b.Margin = new Thickness(0);
        b.MinHeight = 0;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }
    static B Round(string name, object content, Action click)
    {
        var g = new Grid { Width = 42, Height = 42 };
        if(Journal){g.Width=g.Height=39;Add(g,Sticker(null,Brushes.White,20));}
        else if (s.skin == 0)
            Add(g, new System.Windows.Shapes.Ellipse { Fill = C(White) });
        else if (!Notebook && s.skin!=3 && s.skin!=6)
            Add(g, Card(null, C(White), 21));
        var el = content as FrameworkElement ?? T(content.ToString(), 20, Slate, true);
        el.HorizontalAlignment = HorizontalAlignment.Center;
        Add(g, el);
        var b = Tap(name, g, click);
        b.ToolTip = name;
        b.Margin = new Thickness(3);
        return b;
    }
    static void DockTo(DockPanel root, FrameworkElement v, Dock edge)
    {
        DockPanel.SetDock(v, edge);
        Add(root, v);
    }
    static void SelectDay(DateTime d)
    {
        if (d == focus && parts.ContainsKey("month"))
        {
            ((MonthPanel)parts["month"]).SetSplit(true);
            return;
        }
        focus = d;
        compact = true;
        RenderLarge();
    }
    static DockPanel calendarRoot, detailPage;
    static bool calendarDirty;

    static void ShowJob(Job j, bool fromWidget = false)
    {
        detail = j;
        if (fromWidget || large == null)
        {
            focus = j.Includes(focus) ? focus : j.start;
            calendarDirty = true;
            Open("日历");
            return;
        }
        RenderLarge();
    }

    static void RenderDetail()
    {
        if (movingSelection != null)
            movingSelection.Finish();
        var host = CalendarHost;
        bool entering = detailPage == null;
        double offset = entering ? 0 : Find<ScrollViewer>(detailPage).First().VerticalOffset;
        if (!entering)
            host.Children.Remove(detailPage);
        if (calendarRoot != null)
            calendarRoot.Visibility = Visibility.Hidden;
        large.Background = s.skin==3||s.skin==6 ? C(Wash) : wallpaper;
        detailPage = new DockPanel { Margin = new Thickness(22, Notebook ? 0 : 14, 22, 16) };
        if(Notebook) BindPage(detailPage);
        Details(detailPage, detail);
        host.Children.Add(detailPage);
        if (entering && large.IsActive)
            large.Focus();
        if (offset > 0)
            Find<ScrollViewer>(detailPage).First().ScrollToVerticalOffset(offset);
        if (entering && Motion && SkinMotion!=0)
        {
            foreach(UIElement child in detailPage.Children)
                if(child is ScrollViewer) PaperMotion(child);
        }
        else if (entering && Motion)
        {
            Move(detailPage, Flow ? 0 : 14, Flow ? 10 : 0, ms: Pace / 2);
            Fade(detailPage, .68, 1, 105);
        }
    }

    static void BackToCalendar()
    {
        detail = null;
        large.Background=wallpaper;
        CalendarHost.Children.Remove(detailPage);
        detailPage = null;
        if (calendarRoot == null || calendarDirty)
        {
            double offset = parts.ContainsKey("agenda") ? ((ScrollViewer)parts["agenda"]).VerticalOffset : 0;
            RenderLarge(true);
            if (offset > 0 && parts.ContainsKey("agenda"))
                ((ScrollViewer)parts["agenda"]).ScrollToVerticalOffset(offset);
        }
        else
            calendarRoot.Visibility = Visibility.Visible;
        if (Motion)
            Fade(calendarRoot, .88, 1, 90);
    }

    static void Fly(B anchor, IEnumerable<KeyValuePair<string, Action>> entries,
                    PlacementMode placement = PlacementMode.Bottom)
    {
        var pop =
            new Popup { PlacementTarget = anchor, Placement = placement, StaysOpen = false, AllowsTransparency = true };
        var list = new P { Margin = new Thickness(6), MinWidth = 156 };
        foreach (var pair in entries)
        {
            var b = Add(list, Btn(pair.Key, () =>
                                            {
                                                pop.IsOpen = false;
                                                pair.Value();
                                            }));
            b.ToolTip = pair.Key;
        }
        list.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, UiFont);
        var card = Card(new ScrollViewer { Content = list, MaxHeight = 380, MaxWidth = 310,
                                           VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                        C(White), 18, true);
        card.Margin = new Thickness(16);
        pop.Child = card;
        Unfold(card, false);
        pop.IsOpen = true;
    }
    static void CalendarPage()
    {
        large.Background = wallpaper;
        var root = new DockPanel { Margin = new Thickness(22, Notebook ? 0 : 14, 22, 16), MaxWidth = 1140 };
        var host = CalendarHost;
        host.Children.Clear();
        calendarRoot = Add(host, root);
        calendarDirty = false;
        Action<int> step = n =>
        {
            focus = period == 0   ? focus.AddYears(n)
                    : period == 1 ? focus.AddMonths(n)
                                  : focus.AddDays(period == 2 ? 7 * n : n);
            RenderLarge();
        };
        if(Styled){
            root.Margin=new Thickness(Journal?40:25,Notebook?0:8,Journal?40:25,18);
            if(Notebook) BindPage(root);
            JournalHeader(root,step);
        }else{
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockTo(root, top, Dock.Top);
        B more = null;
        more = Round("菜单", Icon("layout-grid", Slate, 22),
                     () => Fly(more, new Dictionary<string, Action> { { "周期提醒", Rules }, { "设置", Settings } }));
        DockTo(top, more, Dock.Right);
        DockTo(top, MeetingButton(), Dock.Right);
        DockTo(top, Round("新增事件", Icon("plus", Slate, 24), () => Edit(null, focus)), Dock.Right);
        if (focus != DateTime.Today)
            DockTo(top,
                   Round("今天", T("今", 20, Coral, true),
                         () =>
                         {
                             focus = DateTime.Today;
                             RenderLarge();
                         }),
                   Dock.Right);
        top.LastChildFill = false;
        DockTo(top, Btn("‹", () => step(-1), false, 44), Dock.Left);
        var title = T(focus.ToString(period == 0              ? "yyyy年"
                                     : period == 3            ? "yyyy年M月d日"
                                     : focus.Year == day.Year ? "M月"
                                                              : "yyyy年M月"),
                      24, Slate, true);
        DockTo(top, title, Dock.Left);
        DockTo(top, Btn("›", () => step(1), false, 44), Dock.Left);
        var tabLayer = new Grid();
        var tracks =
            Add(tabLayer, new UniformGrid { Columns = 4, Margin = new Thickness(5), IsHitTestVisible = false });
        var tabs = new UniformGrid { Columns = 4, Margin = new Thickness(5) };
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            var label = "年月周日" [i].ToString();
            var t = T(label, 16, Slate, k == period);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var bg = Add(tracks, Card(null, k == period ? C(Fog) : Brushes.Transparent, 22));
            if (k == period)
                parts["tab"] = bg;
            var chip = Card(t, Brushes.Transparent, 22);
            chip.Height = 36;
            Add(tabs, Tap(label, chip,
                          () =>
                          {
                              period = k;
                              RenderLarge();
                          }))
                .HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        Add(tabLayer, tabs);
        DockTo(root, Card(tabLayer, C(White), 27), Dock.Top);
        }
        parts["header"]=(FrameworkElement)root.Children[root.Children.Count-1];
        DateTime first = new DateTime(focus.Year, focus.Month, 1);
        if (period == 0)
        {
            YearPage(root);
            return;
        }
        var start = period == 2 ? focus : first;
        start = start.AddDays(-(int)start.DayOfWeek);
        int weeks = period == 2 ? 1 : ((first - start).Days + DateTime.DaysInMonth(first.Year, first.Month) + 6) / 7;
        var end = start.AddDays(weeks * 7);
        var jobs = s.jobs.Where(j => j.status != 2 && j.start < end && j.end >= start)
                       .Concat(Upcoming(start, end.AddDays(-1)))
                       .ToList();

        if (period != 3)
        {
            var head = new UniformGrid { Columns = 7, Margin = Styled?new Thickness(0,7,0,17):new Thickness(32, 13, 0, 6) };
            foreach (char c in "日一二三四五六")
                Add(head, T((Styled?"周":"")+c, 14, Mut)).HorizontalAlignment = HorizontalAlignment.Center;
            DockTo(root, head, Dock.Top);
            if (period == 1)
            {
                parts["month"] = Add(root, new MonthPanel(start, weeks, jobs));
                return;
            }
            var week = Week(start, jobs, true, null);
            week.Height = 64;
            DockTo(root, week, Dock.Top);
        }
        Agenda(root, jobs);
    }
    // Keep both month layouts on the same visual tree. A single clock drives the
    // rows, their clips, the handle and the agenda, including interrupted drags.
    sealed class MonthPanel : Canvas
    {
        static readonly DependencyProperty ProgressProperty =
            DependencyProperty.Register("Progress", typeof(double), typeof(MonthPanel),
                                        new PropertyMetadata(0d, (o, e) => ((MonthPanel)o).Place()));
        public double Progress
        {
            get {
                return (double)GetValue(ProgressProperty);
            }
        }
        public readonly List<Tuple<TextBlock,string,int>> summaries=new List<Tuple<TextBlock,string,int>>();
        public readonly List<UIElement> fullMarks = new List<UIElement>(), smallMarks = new List<UIElement>();
        readonly List<Grid> rows = new List<Grid>();
        readonly Canvas dates = new Canvas { Background = Brushes.Transparent };
        readonly DockPanel agenda = new DockPanel();
        readonly ScrollBar scroll = new ScrollBar { Orientation = Orientation.Vertical, Width = 10 };
        readonly B handle;
        readonly RectangleGeometry viewport = new RectangleGeometry();
        readonly int selected;
        double fullHeight, smallHeight, fullOffset, smallOffset, smallRow=64;
        readonly bool journal=Styled;
        bool scrolling, dragging;
        double downY, downProgress;
        public MonthPanel(DateTime start, int weeks, List<Job> jobs)
        {
            ClipToBounds = true;
            dates.Clip = viewport;
            if(s.skin==1)dates.Background=LiveBrush(C(White),.48);
            Add(this, dates);
            selected = (focus - start).Days / 7;
            for (int i = 0; i < weeks; i++)
            {
                var row = Week(start.AddDays(i * 7), jobs, false, this);
                row.RenderTransform = new TranslateTransform();
                row.Clip = new RectangleGeometry();
                rows.Add(Add(dates, row));
                parts["week:" + i] = row;
            }
            var grip = Card(null, C(Rail), 3);
            if(Journal)grip.Background=C("#D8D4C8");
            grip.Width = 44;
            grip.Height = 5;
            grip.VerticalAlignment = VerticalAlignment.Center;
            handle = Tap("", grip, () => SetSplit(!compact));
            handle.Height = 28;
            handle.Cursor = Cursors.SizeNS;
            parts["handle"] = Add(this, handle);
            handle.PreviewMouseLeftButtonDown += (o, e) =>
            {
                e.Handled = true;
                downY = e.GetPosition(this).Y;
                downProgress = Progress;
                dragging = false;
                Seek(downProgress);
                handle.CaptureMouse();
            };
            handle.PreviewMouseMove += (o, e) =>
            {
                if (!handle.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                    return;
                double dy = e.GetPosition(this).Y - downY;
                if (Math.Abs(dy) > 4)
                    dragging = true;
                if (dragging)
                    Seek(Clamp(downProgress - dy / Math.Max(1, fullHeight - smallHeight), 0, 1));
            };
            handle.PreviewMouseLeftButtonUp += (o, e) =>
            {
                if (!handle.IsMouseCaptured)
                    return;
                e.Handled = true;
                double dy = e.GetPosition(this).Y - downY;
                bool target = !dragging ? !compact : Math.Abs(dy) > 12 ? dy < 0 : Progress >= .5;
                handle.ReleaseMouseCapture();
                SetSplit(target);
            };
            handle.LostMouseCapture += (o, e) =>
            {
                if (e.OriginalSource == handle && Mouse.LeftButton == MouseButtonState.Pressed)
                    SetSplit(compact);
            };
            handle.RenderTransform = new TranslateTransform();
            agenda.RenderTransform = new TranslateTransform();
            Add(this, agenda);
            Agenda(agenda, jobs);
            Add(this, scroll);
            scroll.ValueChanged += (o, e) =>
            {
                if (scrolling || scroll.Visibility != Visibility.Visible)
                    return;
                if (compact)
                    smallOffset = e.NewValue;
                else
                    fullOffset = e.NewValue;
                Place();
            };
            dates.MouseWheel += (o, e) =>
            {
                scroll.Value = Clamp(scroll.Value - e.Delta * .55, 0, scroll.Maximum);
                e.Handled = true;
            };
            SizeChanged += (o, e) => LayoutMonth();
            Seek(compact ? 1 : 0);
            NameHandle();
        }
        public void ContinueFrom(MonthPanel old)
        {
            fullOffset = old.fullOffset;
            smallOffset = old.smallOffset;
            LayoutMonth();
            Seek(old.Progress);
            SetSplit(compact);
        }
        void NameHandle()
        {
            System.Windows.Automation.AutomationProperties.SetName(handle, compact ? "展开月历" : "收起月历");
        }
        void LayoutMonth()
        {
            fullHeight = Math.Max(0, ActualHeight - handle.Height);
            smallHeight = Math.Min(rows.Count * 64, Math.Min(fullHeight * .6, large.ActualHeight * .47));
            if(journal){
                smallHeight=Math.Max(80,fullHeight-152);
                smallRow=Math.Max(87,smallHeight/rows.Count);
                smallHeight=Math.Min(smallHeight,rows.Count*smallRow);
            }
            double min = rows.Sum(r => Math.Max(90, r.MinHeight)), extra = Math.Max(0, fullHeight - min) / rows.Count;
            foreach (var row in rows)
            {
                row.Width = ActualWidth;
                row.Height = Math.Max(90, row.MinHeight) + extra;
            }
            fullOffset = Clamp(fullOffset, 0, Math.Max(0, min - fullHeight));
            smallOffset = Clamp(smallOffset, Math.Max(0, (selected + 1) * smallRow - smallHeight),
                                Math.Min(selected * smallRow, Math.Max(0, rows.Count * smallRow - smallHeight)));
            dates.Width = handle.Width = agenda.Width = ActualWidth;
            dates.Height = fullHeight;
            agenda.Height = Math.Max(0, fullHeight - smallHeight);
            SetLeft(scroll, Math.Max(0, ActualWidth - scroll.Width));
            Place();
        }
        void Place()
        {
            if (fullHeight <= 0)
                return;
            double p = Progress, h = fullHeight + (smallHeight - fullHeight) * p;
            double offset = fullOffset * (1 - p) + smallOffset * p, y = -offset;
            viewport.Rect = new Rect(0, 0, ActualWidth, h);
            foreach (var row in rows)
            {
                double height = row.Height + (smallRow - row.Height) * p;
                ((TranslateTransform)row.RenderTransform).Y = y;
                ((RectangleGeometry)row.Clip).Rect = new Rect(0, 0, ActualWidth, height);
                y += height;
            }
            foreach(var summary in summaries)summary.Item1.Text=summary.Item2+(p>.5?"  +"+summary.Item3:"");
            foreach (var el in fullMarks)
            {
                el.Opacity = Clamp(1 - p * 1.8, 0, 1);
                el.IsHitTestVisible = p < .5;
            }
            foreach (var el in smallMarks)
                el.Opacity = Clamp((p - .45) / .55, 0, 1);
            ((TranslateTransform)handle.RenderTransform).Y = h;
            ((TranslateTransform)agenda.RenderTransform).Y = h + handle.Height;
            agenda.Opacity = Clamp(p * 1.45, 0, 1);
            agenda.IsHitTestVisible = p > .15;
            agenda.Visibility = p == 0 ? Visibility.Hidden : Visibility.Visible;
            double range = Math.Max(0, y + offset - h);
            if (range <= .5)
            {
                scroll.Visibility = Visibility.Hidden;
                return;
            }
            scrolling = true;
            scroll.Maximum = range;
            scroll.ViewportSize = h;
            scroll.Value = offset;
            scroll.Height = h;
            scroll.Visibility = Visibility.Visible;
            scrolling = false;
        }
        public void Seek(double p)
        {
            SetValue(ProgressProperty, p);
            BeginAnimation(ProgressProperty, null);
        }
        public void SetSplit(bool target)
        {
            compact = target;
            NameHandle();
            double from = Progress, to = target ? 1 : 0;
            if (!Motion || Math.Abs(from - to) < .001)
            {
                Seek(to);
                return;
            }
            var ease = new KeySpline(Flow ? .28 : .2, Flow ? 0 : .65, Playful ? .12 : .23, 1);
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(
                to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Pace * Math.Sqrt(Math.Abs(to - from)))), ease));
            Seek(from);
            BeginAnimation(ProgressProperty, a);
        }
    }

    static void YearPage(DockPanel root)
    {
        var months = new UniformGrid { Columns = 3, Margin = new Thickness(0, 12, 0, 0) };
        for (int m = 1; m <= 12; m++)
        {
            var first = new DateTime(focus.Year, m, 1);
            var p = Add(months, new P { Margin = new Thickness(7) });
            Add(p, Btn(m + "月",
                       () =>
                       {
                           focus = first;
                           period = 1;
                           compact = Styled;
                           RenderLarge();
                       }))
                .Foreground = C(Coral);
            var days = Add(p, new UniformGrid { Columns = 7 });
            foreach (char c in "日一二三四五六")
                Add(days, T(c.ToString(), 11, Mut)).HorizontalAlignment = HorizontalAlignment.Center;
            for (int i = 0; i < (int)first.DayOfWeek; i++)
                Add(days, new Border());
            for (int i = 0; i < DateTime.DaysInMonth(first.Year, m); i++)
            {
                var d = first.AddDays(i);
                var t = T(d.Day.ToString(), 13, d == day ? Coral : Slate, d == day);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Height = 22;
                Add(days, Tap(d.ToShortDateString(), t,
                              () =>
                              {
                                  period = 1;
                                  SelectDay(d);
                              }));
            }
        }
        Add(root, new ScrollViewer { Content = months, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    static Grid Week(DateTime start, List<Job> jobs, bool small, MonthPanel month)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Styled?0:32) });
        for (int i = 0; i < 7; i++)
            g.ColumnDefinitions.Add(new ColumnDefinition());
        var th = start.AddDays(3);
        int week = (th.DayOfYear - 1) / 7 + 1;
        var number = Add(g, T(week + "\n周", 11, Mut));
        if(Styled)number.Visibility=Visibility.Collapsed;
        number.VerticalAlignment = VerticalAlignment.Top;
        number.Margin = new Thickness(0, 15, 0, 0);
        var lanes = new int[5];
        int[] overflow = new int[7];
        Action<Job, DateTime, DateTime, string> stripe = (j, a, z, name) =>
        {
            int mask = ((1 << ((z - a).Days + 1)) - 1) << (a - start).Days;
            int lane = Array.FindIndex(lanes, bits => (bits & mask) == 0);
            if (lane < 0)
            {
                for (var d = a; d <= z; d = d.AddDays(1))
                    overflow[(d - start).Days]++;
                return;
            }
            lanes[lane] |= mask;
            g.MinHeight = Math.Max(g.MinHeight, Styled?97+lane*29:90+lane*24);
            string color = j == null ? Mut : Hue(j);
            Brush tint=LiveBrush(C(color),.09);
            if(Styled){
                int row=(a.Day+6-(int)a.DayOfWeek)/7;
                int tone=j.status==1?1:j.clock!=""?0:row%4;
                tint=C(EventPaper(tone));
            }
            var line = new DockPanel();
            if(!Styled)DockTo(line, new Border { Background = C(color), Width = 3, CornerRadius = new CornerRadius(2) },
                   Dock.Left);
            var text = Add(line, T(name,13,Styled?Ink:color==Coral?TextAccent:Mut,Styled));
            if(Styled)text.HorizontalAlignment=HorizontalAlignment.Center;
            text.Margin = new Thickness(5, 0, 2, 0);
            if (j != null && j.status == 1)
                text.TextDecorations = TextDecorations.Strikethrough;
            int extraCount=Styled&&lane==0&&a==z?jobs.Count(x=>x.Includes(a))-1:0;
            var stripeCard=Styled?new Border{Background=tint,CornerRadius=new CornerRadius(s.skin==3||s.skin==6?3:11),Child=line}:Card(line,tint,4);
            if(extraCount>0)month.summaries.Add(Tuple.Create(text,name,extraCount));
            var b = Tap(name, stripeCard,
                        () =>
                        {
                            if (j == null || (compact && extraCount>0))
                                SelectDay(a);
                            else
                                ShowJob(j);
                        });
            b.ToolTip = name;
            if (j != null && j.rule == "" && j.status == 0)
            {
                Point origin = new Point();
                int offset = 0;
                b.PreviewMouseLeftButtonDown += (o, e) =>
                {
                    origin = e.GetPosition(b);
                    offset = (a - j.start).Days +
                             Math.Min((z - a).Days, (int)(origin.X * (1 + (z - a).Days) / b.ActualWidth));
                };
                b.PreviewMouseMove += (o, e) =>
                {
                    if (b.IsPressed && e.LeftButton == MouseButtonState.Pressed &&
                        (e.GetPosition(b) - origin).Length > 7)
                    {
                        b.ReleaseMouseCapture();
                        DragDrop.DoDragDrop(b, new DataObject("CalendarJob", Tuple.Create(j, offset)),
                                            DragDropEffects.Move);
                    }
                };
            }
            b.VerticalAlignment = VerticalAlignment.Top;
            b.Height = Styled?25:21;
            b.Margin = Styled?new Thickness(4,57+lane*29,4,0):new Thickness(2,60+lane*24,2,0);
            Grid.SetColumn(b, 1 + (a - start).Days);
            Grid.SetColumnSpan(b, 1 + (z - a).Days);
            if (j != null)
                parts["bar:" + j.id + ":" + start.Ticks] = b;
            if(month!=null && (!Styled||lane>0))month.fullMarks.Add(b);
            Panel.SetZIndex(b, 2);
            Add(g, b);
        };
        if (!small)
            foreach (var j in jobs.Where(j => j.start < start.AddDays(7) && j.end >= start)
                         .OrderByDescending(j => (j.end - j.start).Days)
                         .ThenBy(j => j.status)
                         .ThenBy(j => j.clock == "" ? "99" : j.clock))
                stripe(j, j.start < start ? start : j.start, j.end > start.AddDays(6) ? start.AddDays(6) : j.end,
                       j.name);
        for (int i = 0; i < 7; i++)
        {
            var d = start.AddDays(i);
            string holiday, rest;
            string lunarDay = Lunar(d, out holiday, out rest);
            if (!Styled && !(small || Styled) && holiday != "")
                stripe(null, d, d, holiday);
            bool chosen = d == focus, today = d == day, filled = chosen && (today || (Styled && s.skin!=3));
            var cell = new Grid();
            var circle = Add(cell, new System.Windows.Shapes.Ellipse {
                Width = 56, Height = 56, VerticalAlignment = VerticalAlignment.Top,
                Fill = filled ? C(Coral) : Brushes.Transparent, Stroke = chosen ? C(Coral) : null, StrokeThickness = 1.6
            });
            if(s.skin==3 && chosen)circle.Stroke=C(A);
            if(Journal){
                circle.Visibility=Visibility.Collapsed;
                if(chosen){
                    var mark=Add(cell,Sticker(null,C(A),18));
                    mark.Width=mark.Height=50;
                    mark.Margin=new Thickness(0,2,0,0);
                    mark.VerticalAlignment=VerticalAlignment.Top;
                    mark.RenderTransformOrigin=new Point(.5,.5);
                    mark.RenderTransform=new RotateTransform(-5);
                    parts["selection"]=mark;
                }
            }else if(chosen)parts["selection"]=circle;
            var p = Add(cell, new P { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0) });
            Add(p, T(d.Day.ToString(), Styled?22:19,
                     filled             ? On
                     : today            ? Coral
                     : Styled ? Ink : i == 0 || i == 6 ? Mut
                                        : Slate,
                     true))
                .HorizontalAlignment = HorizontalAlignment.Center;
            var sub = Add(p, T((small || Styled) && holiday != "" ? holiday : lunarDay, Styled?12:11,
                               filled                   ? On
                               : Styled ? (holiday!=""?TextAccent:Mut) : today || holiday != "" ? Coral
                                                        : Mut));
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            if (period == 1 && d.Month != focus.Month)
                cell.Opacity = .42;
            if (rest != "")
            {
                var r = Add(cell, T(rest, 11, Mut));
                r.HorizontalAlignment = HorizontalAlignment.Right;
                r.VerticalAlignment = VerticalAlignment.Top;
            }
            if (!Styled && month != null && holiday != "")
            {
                month.fullMarks.Add(sub);
                var alt = Add(cell, T(holiday, 11, filled ? On : Coral));
                alt.HorizontalAlignment = HorizontalAlignment.Center;
                alt.VerticalAlignment = VerticalAlignment.Top;
                alt.Margin = new Thickness(0, 30, 0, 0);
                month.smallMarks.Add(alt);
            }
            if ((!Styled || small) && jobs.Any(j => j.Includes(d)))
            {
                var dot = Add(p, new System.Windows.Shapes.Ellipse { Width = 4, Height = 4,
                                                                     Margin = new Thickness(0, 1, 0, 0),
                                                                     Fill = C(filled ? On : Coral) });
                if (month != null)
                    month.smallMarks.Add(dot);
            }
            if (overflow[i] > 0)
            {
                var extra = Add(cell, T("+" + overflow[i], 12, Coral));
                month.fullMarks.Add(extra);
                extra.HorizontalAlignment = HorizontalAlignment.Right;
                extra.VerticalAlignment = VerticalAlignment.Top;
            }
            var hoverTile = new SmoothBorder {
                CornerRadius = new CornerRadius(13), Background = C(Soft),
                BorderBrush = C(Journal ? TextAccent : A), BorderThickness = new Thickness(1),
                Opacity = 0, IsHitTestVisible = false
            };
            var b = Tap(d.ToString("yyyy-MM-dd"), hoverTile, () => SelectDay(d));
            b.MaxWidth = 80;
            b.Height = hoverTile.Height = 51;
            b.Margin = new Thickness(3, 1, 3, 0);
            b.VerticalAlignment = VerticalAlignment.Top;
            b.SizeChanged += (o,e) => b.Clip = new RectangleGeometry(new Rect(e.NewSize), 13, 13);
            b.MouseEnter += (o,e) => {
                b.Background = Brushes.Transparent;
                if (!chosen) hoverTile.Opacity = .84;
            };
            b.MouseLeave += (o,e) => hoverTile.Opacity = 0;
            if(Styled && holiday!="")b.ToolTip=holiday;
            // The row still accepts event drops in its whitespace.
            var target = new Grid { Background = Brushes.Transparent, AllowDrop = true };
            Add(target, b);
            cell.IsHitTestVisible = false;
            Add(target, cell);
            target.Drop += (o, e) =>
            {
                var item = e.Data.GetData("CalendarJob") as Tuple<Job, int>;
                if (item == null)
                    return;
                MoveDates(item.Item1, 0, (d - item.Item1.start).Days - item.Item2);
                Refresh();
            };
            Grid.SetColumn(target, i + 1);
            Add(g, target);
        }
        return g;
    }
    static void Agenda(DockPanel root, List<Job> jobs)
    {
        if(Styled){JournalAgenda(root,jobs);return;}
        string h, r;
        int delta = (focus - day).Days;
        string label = delta == 0    ? "今天"
                       : delta == 1  ? "明天"
                       : delta == -1 ? "昨天"
                                     : Math.Abs(delta) + (delta > 0 ? " 天后" : " 天前");
        var head = Row();
        head.Margin = new Thickness(6, 12, 0, 14);
        Add(head, T(label, 20, Slate, true));
        Add(head, T("    " + focus.ToString("M月d日") + "    农历" + Lunar(focus, out h, out r, true), 14, Mut));
        parts["agendaHead"] = head;
        DockTo(root, head, Dock.Top);
        var p = new P();
        var list = jobs.Where(j => j.Includes(focus)).OrderBy(j => j.clock).ToList();
        if (h != "")
            Add(p, T(h, 14, Coral)).Margin = new Thickness(14, 0, 0, 8);
        foreach (var j in list)
        {
            var line = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            DockTo(line, T(j.clock == "" ? "全天" : j.clock, 14, Mut), Dock.Left);
            DockTo(line,
                   new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = C(Hue(j)),
                                                       Margin = new Thickness(16, 0, 18, 0) },
                   Dock.Left);
            var title = Add(line, T(j.name, 17, Slate, true));
            if (j.status == 1)
                title.TextDecorations = TextDecorations.Strikethrough;
            Brush paper = C(White);
            if (s.skin == 6)
            {
                var colors = new[] { "#FFF0B9", "#DDF1E4", "#FFE0D1", "#E9E3FA" };
                paper = C(colors[p.Children.Count % colors.Length]);
            }
            var entry = Card(line, paper, 19, s.skin == 6);
            if (s.skin == 6)
                entry.BorderBrush = C(Hair);
            var b = Add(p, AgendaButton(j, entry));
            b.Margin = new Thickness(0, 0, 0, 8);
            b.ToolTip = j.name;
        }
        if (list.Count == 0)
            Add(p, T("暂无日程", 15, Mut)).HorizontalAlignment = HorizontalAlignment.Center;
        parts["agenda"] =
            Add(root, new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }
    static B AgendaButton(Job j, Border card)
    {
        var scale = new ScaleTransform();
        card.RenderTransformOrigin = new Point(.5, .5);
        card.RenderTransform = scale;
        bool held = false, opening = false;
        var b =
            Btn("",
                () =>
                {
                    if (opening)
                        return;
                    if (!Motion || !held)
                    {
                        ShowJob(j);
                        return;
                    }
                    held = false;
                    opening = true;
                    var release = Frames(145, 0, true, scale.ScaleX, 1.006, 1);
                    release.Completed += (o, e) =>
                    {
                        opening = false;
                        if (card.IsVisible && detail == null)
                            ShowJob(j);
                    };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, release);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, Frames(145, 0, true, scale.ScaleY, 1.006, 1));
                },
                stretch: true, press: false);
        b.Content = card;
        b.Padding = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(b, j.name);
        b.MouseEnter += (o, e) => b.Background = Brushes.Transparent;
        b.PreviewMouseLeftButtonDown += (o, e) =>
        {
            if (!Motion || opening)
                return;
            held = true;
            foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                var down = Frames(95, 0, false, (double)scale.GetValue(prop), .975);
                down.FillBehavior = FillBehavior.HoldEnd;
                scale.BeginAnimation(prop, down);
            }
        };
        b.LostMouseCapture += (o, e) =>
        {
            // Button releases capture just before raising Click.
            b.Dispatcher.BeginInvoke(new Action(
                () =>
                {
                    if (!held || b.IsMouseCaptured)
                        return;
                    held = false;
                    foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                        scale.BeginAnimation(prop, Frames(120, 0, false, (double)scale.GetValue(prop), 1));
                }));
        };
        Action<PlacementMode> menu = placement =>
        {
            var actions = new Dictionary<string, Action> { { "查看详情", () => ShowJob(j) } };
            if (!s.jobs.Contains(j))
                actions.Add("编辑周期提醒", () => Rule(s.rules.First(r => r.id == j.rule)));
            else
            {
                actions.Add(j.status == 0 ? "完成" : "恢复", () => Change(j, j.status == 0 ? 1 : 0));
                if (j.status == 0 && j.rule == "")
                    actions.Add("延期一天", () => Postpone(j, true));
                actions.Add("编辑", () => Edit(j, j.start));
                actions.Add("取消事件", () => Change(j, 2));
            }
            Fly(b, actions, placement);
        };
        b.PreviewMouseRightButtonUp += (o, e) =>
        {
            e.Handled = true;
            menu(PlacementMode.MousePoint);
        };
        b.ContextMenuOpening += (o, e) =>
        {
            e.Handled = true;
            if (e.CursorLeft < 0)
                menu(PlacementMode.Bottom);
        };
        return b;
    }
    static P Sheet(P parent)
    {
        var p = new P { Margin = new Thickness(22, 18, 22, 18) };
        Add(parent, Journal ? Sticker(p,C(parent.Children.Count==0?"#FFE6A9":"#E4F2E9"),19) : Card(p, Notebook ? Brushes.Transparent : s.skin==6 ? C(parent.Children.Count==0?"#FFF0BD":"#DEEFDF") : C(White), 24)).Margin = new Thickness(0, 0, 0, 15);
        return p;
    }
    static void Pair(P p, string label, FrameworkElement right)
    {
        if (p.Children.Count > 0)
            Add(p, new Border { Height = 1, Background = C(Hair), Margin = new Thickness(0, 10, 0, 10) });
        var row = Add(p, new DockPanel { MinHeight = 38 });
        DockTo(row, right, Dock.Right);
        Add(row, T(label, 16, Slate, true));
    }
    static void Details(DockPanel root, Job j)
    {
        root.MaxWidth = 660;
        var top = new DockPanel();
        top.Margin = new Thickness(0, 0, 0, 14);
        DockTo(top,Round("返回",Icon("chevron-left",Slate,24),BackToCalendar),Dock.Left);
        ProgressArt badge=null;
        Viewbox badgeHost=null;
        DateTime date=j.Includes(focus)?focus:j.start;
        Action<bool> updateBadge=animate=>{
            if(!Styled)return;
            var events=s.jobs.Where(x=>x.status!=2 && x.Includes(date)).Concat(Upcoming(date,date)).ToList();
            int done=events.Count(x=>x.status==1);
            double fraction=events.Count==0?0:(double)done/events.Count;
            if(badge==null){
                badge=new ProgressArt(s.skin,fraction);
                badgeHost=new Viewbox{Width=50,Height=50,Child=badge};
                DockTo(top,badgeHost,Dock.Right);
            }else{
                double previous=badge.Fraction;
                badge.BeginAnimation(ProgressArt.FractionProperty,null);
                badge.SetValue(ProgressArt.FractionProperty,fraction);
                if(animate)badge.Animate(previous);
            }
            badgeHost.ToolTip=date.ToString("M月d日")+"  "+done+"/"+events.Count;
        };
        updateBadge(false);
        Add(top, T("  日程", 23, Slate, true));
        DockTo(root, top, Dock.Top);
        var tools = Row();
        tools.Margin = new Thickness(14, 4, 14, 4);
        var title = T(j.name + (j.status == 0 ? "" : " · " + statuses[j.status]), 20, Slate, true);
        Func<string, string, Action, B> tool = (name, path, fn) =>
        {
            var b = Add(tools, Tap(name, Icon(path, Slate, 23), fn));
            b.Width = 62;
            b.Height = 44;
            b.ToolTip = name;
            return b;
        };
        B defer = null;
        if (j.rule == "")
        {
            var caption = Row();
            Add(caption, Icon("calendar-days", Mut, 18)).Margin = new Thickness(0, 0, 6, 0);
            Add(caption, T("延期一天", 14, Mut));
            defer = Tap("延期一天", caption, () => Postpone(j, false));
            if(Notebook)defer.Background=C(Soft);
            defer.Width = 104;
            defer.Height = 38;
            defer.Margin = new Thickness(12, 12, 0, 0);
            defer.VerticalAlignment = VerticalAlignment.Center;
            defer.ToolTip = "延期一天";
        }
        var series = j.rule != "" && !s.jobs.Contains(j) ? s.rules.FirstOrDefault(r => r.id == j.rule) : null;
        if (series != null)
        {
            tool("编辑", "square-pen",
                 () =>
                 {
                     Rule(series);
                     if (!series.Matches(j.start))
                         BackToCalendar();
                     else
                     {
                         detail = series.Occurrence(j.start);
                         RenderDetail();
                     }
                 });
        }
        else
        {
            B toggle = null;
            Action<bool> sync = animate =>
            {
                bool pending = j.status == 0;
                string label = pending ? "完成" : "恢复";
                var sticky=toggle.Content as Border;
                toggle.ToolTip = label;
                System.Windows.Automation.AutomationProperties.SetName(toggle, label);
                FrameworkElement glyph=animate && Motion ? (FrameworkElement)new CompletionMark()
                    : Icon(pending?"check":"undo-2",Notebook?On:Slate,Notebook?21:23);
                if(Notebook){
                    var face=new Grid{Width=38,Height=38};
                    Add(face,new System.Windows.Shapes.Ellipse{Fill=C(A)});
                    Add(face,glyph);
                    toggle.Content=face;
                }else if(sticky!=null)sticky.Child=glyph;
                else toggle.Content=glyph;
                if (defer != null)
                {
                    defer.IsEnabled = pending;
                    defer.Opacity = pending ? 1 : .35;
                }
                title.Text = j.name + (pending ? "" : " · " + statuses[j.status]);
            };
            toggle = tool("完成", "check",
                          () =>
                          {
                              if (j.status == 2)
                              {
                                  Change(j, 0);
                                  return;
                              }
                              bool complete = j.status == 0;
                              Change(j, complete ? 1 : 0, true);
                              sync(complete);
                              updateBadge(true);
                          });
            sync(false);
            tool("编辑", "square-pen", () => Edit(j, j.start));
            if (j.status != 2)
                tool("取消事件", "trash", () => Change(j, 2));
        }
        if(Notebook){
            tools.Margin=new Thickness(6,4,6,4);
            foreach(B action in tools.Children)action.Margin=new Thickness(4,0,4,0);
        }
        if(s.skin==6){
            tools.Margin=new Thickness(0);
            int index=0;
            foreach(B action in tools.Children){
                var icon=(UIElement)action.Content;
                action.Content=null;
                var note=Card(icon,C(new[]{"#FFE29C","#DCECE0","#FBD1C1"}[index%3]),5,true);
                note.Width=note.Height=44;
                note.RenderTransformOrigin=new Point(.5,.5);
                note.RenderTransform=new RotateTransform(index++%2==0?-3:2);
                action.Content=note;
            }
        }
        var bar = Journal ? Sticker(tools,C(White),24) : Card(tools, s.skin==6?Brushes.Transparent:Notebook?C(Soft):C(White), 30, !Notebook && s.skin!=6);
        if(Notebook)bar.CornerRadius=new CornerRadius(27);
        bar.HorizontalAlignment = HorizontalAlignment.Center;
        bar.Margin = new Thickness(0, 10, 0, 7);
        DockTo(root, bar, Dock.Bottom);
        var body = new P();
        Add(root, new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var info = Sheet(body);
        Add(info, title);
        title.TextWrapping = TextWrapping.Wrap;
        if (j.note != "")
        {
            var note = Add(info, T(j.note, 14, Mut));
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 8, 0, 0);
        }
        var dateRow = Add(info, new DockPanel());
        if (defer != null)
            DockTo(dateRow, defer, Dock.Right);
        var datesPanel = Add(dateRow, new P());
        Action<string, DateTime, string> stamp = (label, d, time) =>
        {
            var line = Add(datesPanel, Row());
            line.Margin = new Thickness(0, 12, 0, 0);
            Add(line, Icon("clock", Mut));
            Add(line, T("   " + label + "    " +
                            d.ToString(d.Year == day.Year ? "M月d日 dddd" : "yyyy年M月d日 dddd",
                                       System.Globalization.CultureInfo.GetCultureInfo("zh-CN")) +
                            "   " + time,
                        15, Mut));
        };
        stamp("开始", j.start, j.clock == "" ? "全天" : j.clock);
        stamp("结束", j.end, j.finish == "" && j.clock == "" ? "全天" : j.finish);
        if (j.canUndoDelay)
        {
            var undo = Add(info, Btn("撤销本次延期", () =>
                                                     {
                                                         MoveDates(j, 0, -1);
                                                         j.delay--;
                                                         focus = j.start;
                                                         compact = true;
                                                         Refresh();
                                                     }));
            undo.HorizontalAlignment = HorizontalAlignment.Left;
            undo.Foreground = C(TextAccent);
        }
        var reminders = Sheet(body);
        string labelAlarm = j.lead >= 0     ? (j.lead == 0 ? "开始时" : j.lead + " 分钟前")
                            : j.alarm == "" ? "不提醒"
                                            : j.alarm;
        if (series != null)
        {
            Pair(reminders, "提醒", T(labelAlarm, 14, Mut));
            Pair(reminders, "重复周期", T(series.kind + " " + series.days, 14, Mut));
            return;
        }
        B alarm = null;
        alarm = Btn("", () =>
                        {
                            var choices = new Dictionary<string, Action>();
                            Action<int> set = n =>
                            {
                                j.lead = n;
                                j.alarm = "";
                                Schedule(j);
                                Refresh();
                            };
                            choices["不提醒"] = () => set(-1);
                            if (j.clock != "")
                                foreach (int n in new[] { 0, 5, 10, 15, 30, 60 })
                                    choices[n == 0 ? "开始时" : n + " 分钟前"] = () => set(n);
                            choices["指定时间"] = () =>
                                Dialog("提醒时间", (p, v) =>
                                                   {
                                                       var t = TimeField(p, "提醒时间", j.alarm);
                                                       Footer(p, v,
                                                              () =>
                                                              {
                                                                  if (!Time(t) || t.Text == "")
                                                                  {
                                                                      Warn("请输入有效时间，例如 9 或 930");
                                                                      return;
                                                                  }
                                                                  j.lead = -1;
                                                                  j.alarm = t.Text;
                                                                  Schedule(j);
                                                                  v.Close();
                                                                  Refresh();
                                                              });
                                                   });
                            Fly(alarm, choices);
                        });
        var value = Row();
        Add(value, T(labelAlarm, 14, Mut)).Margin = new Thickness(0, 0, 7, 0);
        Add(value, Icon("chevron-right", Mut, 17));
        alarm.Content = value;
        System.Windows.Automation.AutomationProperties.SetName(alarm, "提醒 " + labelAlarm);
        Pair(reminders, "提醒", alarm);
        var sw = new CheckBox { IsChecked = j.important, VerticalAlignment = VerticalAlignment.Center };
        sw.Resources["Accent"] = C(Coral);
        sw.Click += (o, e) =>
        {
            j.important = sw.IsChecked == true;
            Save();
            SwitchMotion(sw);
        };
        Pair(reminders, "重要提醒", sw);
        var method = Pick(new[] { "通知提醒", "闹铃提醒" }, j.sound ? "闹铃提醒" : "通知提醒");
        method.Width = 150;
        method.Foreground = C(Mut);
        method.Resources["Tint"] = C(White);
        method.SelectionChanged += (o, e) =>
        {
            j.sound = method.SelectedIndex == 1;
            Save();
        };
        Pair(reminders, "提醒方式", method);
    }
}
