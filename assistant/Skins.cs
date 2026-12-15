using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

partial class Kehua
{
    static readonly string[] Skins = { "系统默认", "晨雾", "手账", "铅笔素描", "松绿线圈本", "水彩", "拼贴" };
    static readonly string[] Widgets = { "跟随主题", "分段悬浮球", "云间彩虹", "花开",      "素描帆船",
                                         "拉链手账", "登顶",       "拼图猫",   "三维雨水瓶" };
    static readonly string[] SkinColors = { "",
                                            "167798 09617B 173448 415E72 F8FDFF E3F2F8 D2EBF4 B0CEDA FFFFFF 86A9B7",
                                            "FFBD41 963E14 292723 625648 FFFDF5 FFFBEF FFE5A4 42372C 24211E BAAF98",
                                            "AE4030 993226 343333 625D56 FFFDF8 F8F5EF EDE5DA B4A89D FFFFFF A5988A",
                                            "235F4C 174F3C 1D362F 50665C FFFFFF FCFCF8 EBF0E8 DCE5DC FFFFFF 92A59A",
                                            "167A79 0C6664 183F43 415E61 FFFFFB F2F8F5 D4EDE5 B6D3CB FFFFFF 83AAA2",
                                            "B45128 953E1D 393026 65574A FFFDF4 FBF5EA FFE5AE D8B99B FFFFFF B59C81" };
    static int Widget
    {
        get {
            return s.widget == 0 ? s.skin : s.widget - 1;
        }
    }
    static int StyleIndex
    {
        get {
            return s.motion == 4 ? new[] { 1, 1, 2, 3, 0, 1, 2 }[s.skin] : s.motion;
        }
    }
    static int SkinMotion
    {
        get {
            return s.motion == 4 ? s.skin : 0;
        }
    }
    internal static void SurfaceFinish(DrawingContext dc, Geometry outline, Brush background, double width,
                                       double height)
    {
        if (s == null || s.skin == 0 || width < 26 || height < 20 || background == null ||
            background == Brushes.Transparent)
            return;
        bool note = s.skin == 6 && width > 220 && height >= 42;
        if (background != C(White) && background != C(Wash) && background != C(Soft) && background != C(A) && !note)
            return;
        if (texture != null && background != C(A))
            dc.DrawGeometry(texture, null, outline);
        var pen = new Pen(C(Hair), s.skin == 2 ? 1.5 : 1);
        if (s.skin == 3)
            pen.DashStyle = new DashStyle(new double[] { 13, 1, 5, 1 }, 0);
        if (Notebook) return;
        if (s.skin == 1 || s.skin == 5)
        {
            dc.DrawGeometry(
                new LinearGradientBrush(Color.FromArgb(45, 255, 255, 255), Color.FromArgb(15, 35, 143, 151), 90), null,
                outline);
            pen = new Pen(Brushes.White, 1);
        }
        dc.DrawGeometry(null, pen, outline);
        if (note && height < 310)
        {
            dc.PushTransform(new RotateTransform(-4, width / 2, 5));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(170, 170, 207, 183)), null,
                             new Rect(width / 2 - 24, 1, 48, 9));
            dc.Pop();
        }
    }
    static int lastTotal = -1;
    static BitmapSource sheet;
    static int loadedWidget;
    static Brush wallpaper, texture;
    static ImageDrawing headerArt, bodyArt;
    static void FitPaper()
    {
        if (headerArt == null || large == null || large.ActualHeight < 1)
            return;
        double split = 850 * 96 / Math.Max(360, large.ActualHeight);
        double inset = s.skin == 6 ? Math.Min(580, 1200 * 195 / Math.Max(1,large.ActualWidth)) : 0;
        headerArt.Rect = new Rect(inset, 0, 1200-2*inset, split);
        bodyArt.Rect = new Rect(0, split, 1200, 850 - split);
    }
    static BitmapSource Asset(string name)
    {
        using (var stream = typeof(Kehua).Assembly.GetManifestResourceStream(name))
        {
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }
    }

    // The top illustration stays in the toolbar. The paper below stretches independently.
    static void LoadSkin()
    {
        if (s.skin < 0 || s.skin >= Skins.Length)
            s.skin = 0;
        if (s.widget < 0 || s.widget >= Widgets.Length)
            s.widget = 0;
        if (s.motion < 0 || s.motion >= styles.Length)
            s.motion = 1;
        var r = Application.Current.Resources;
        double radius = new double[] { 11, 18, 13, 4, 16, 16, 6 }[s.skin];
        r["SwitchRadius"]=new CornerRadius(s.skin==3?3:s.skin==6?5:10);
        r["SwitchStroke"]=Journal?C(Ink):s.skin==3?C(Mut):Brushes.Transparent;
        r["FieldEdge"]=new Thickness(Notebook?0:1,Notebook?0:1,Notebook?0:1,1);
        r["FieldRadius"]=new CornerRadius(Notebook?0:Math.Max(2,radius-2));
        r["PickerStroke"]=Journal||s.skin==3?C(Hair):Brushes.Transparent;
        r["DialogShadow"]=Journal?InkShadow():new System.Windows.Media.Effects.DropShadowEffect{
            BlurRadius=s.skin==3?5:20,ShadowDepth=s.skin==3?2:4,Opacity=.13};
        r["CaptionStroke"]=Journal?1.85:s.skin==3?1.15:1.4;
        r["BindingVisible"]=Notebook?Visibility.Visible:Visibility.Collapsed;
        r["ControlRadius"] = new CornerRadius(radius);
        r["PopupRadius"] = new CornerRadius(radius + 5);
        r["RowRadius"] = new CornerRadius(Math.Max(2, radius - 2));
        headerArt = bodyArt = null;
        texture = null;
        wallpaper = C(Wash);
        if (s.skin != 0 && !Journal && !Notebook)
        {
            var paper = Asset("paper" + s.skin + ".jpg");
            if (s.skin >= 3)
            {
                var grain = new CroppedBitmap(paper, new Int32Rect(280, 320, 560, 330));
                texture = new ImageBrush(grain) { Stretch = Stretch.Fill, Opacity = .24 };
                texture.Freeze();
            }
            var art = new DrawingGroup();
            double cut = new double[] { 0, 215, 95, 137, 100, 156, 154 }[s.skin];
            using (var dc = art.Open())
            {
                dc.DrawRectangle(C(Wash), null, new Rect(0, 0, 1200, 850));
                int trim = s.skin==6 ? 215 : 0;
                var top = new CroppedBitmap(paper, new Int32Rect(trim, 0, 1200-2*trim, (int)cut));
                var body = new CroppedBitmap(paper, new Int32Rect(0, (int)cut, 1200, 850 - (int)cut));
                headerArt = new ImageDrawing(top, new Rect(0, 0, 1200, 85));
                bodyArt = new ImageDrawing(body, new Rect(0, 85, 1200, 765));
            }
            if(s.skin==6){
                var fade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
                fade.GradientStops.Add(new GradientStop(Colors.Transparent,0));
                fade.GradientStops.Add(new GradientStop(Colors.White,.10));
                fade.GradientStops.Add(new GradientStop(Colors.White,.90));
                fade.GradientStops.Add(new GradientStop(Colors.Transparent,1));
                art.Children.Add(new DrawingGroup{OpacityMask=fade,Children={headerArt}});
            }else if(s.skin==5){
                var clear=new RadialGradientBrush{Center=new Point(1,0),GradientOrigin=new Point(1,0),RadiusX=.29,RadiusY=.62};
                clear.GradientStops.Add(new GradientStop(Colors.Transparent,.24));
                clear.GradientStops.Add(new GradientStop(Colors.White,1));
                art.Children.Add(new DrawingGroup{OpacityMask=clear,Children={headerArt}});
            }else art.Children.Add(headerArt);
            art.Children.Add(new DrawingGroup { Opacity = s.skin == 1 ? .24 : 1, Children = { bodyArt } });
            FitPaper();
            wallpaper = new DrawingBrush(art) { Stretch = Stretch.Fill };
        }
        bool landscape=s.skin==1 || s.skin==5;
        r["SceneVisible"]=landscape?Visibility.Visible:Visibility.Collapsed;
        r["SceneBrush"]=landscape?(Brush)new ImageBrush(headerArt.ImageSource){Stretch=Stretch.Fill}:Brushes.Transparent;
        if (large != null)
            large.Background = wallpaper;
    }

    sealed class ProgressArt : FrameworkElement
    {
        public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
            "Fraction", typeof(double), typeof(ProgressArt),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly ImageBrush frames;
        readonly int kind;
        public ProgressArt(int widget, double fraction)
        {
            kind = widget;
            if (loadedWidget != widget)
            {
                sheet = Asset("progress" + widget + ".png");
                loadedWidget = widget;
            }
            frames = new ImageBrush(sheet) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            Width = Height = 88;
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            SetValue(FractionProperty, fraction);
        }
        public double Fraction
        {
            get {
                return (double)GetValue(FractionProperty);
            }
        }
        static readonly DependencyProperty SparkProperty = DependencyProperty.Register(
            "Spark", typeof(double), typeof(ProgressArt),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        public void Animate(double from)
        {
            if (!Motion || Math.Abs(from - Fraction) < 1e-10)
                return;
            int ms = new[] { 0, 620, 540, 900, 440, 750, 630, 900 }[kind];
            BeginAnimation(FractionProperty, Frames(ms, 0, false, from, Fraction));
            if (Fraction == 1 && from < 1)
                BeginAnimation(SparkProperty, Frames(520, ms - 110, false, 0, 1));
            var scale = new ScaleTransform();
            RenderTransformOrigin = new Point(.5, .5);
            RenderTransform = scale;
            foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                scale.BeginAnimation(prop, Frames(ms, 0, true, 1, kind == 2 || kind == 6 ? 1.12 : 1.055, 1));
        }
        protected override void OnRender(DrawingContext dc)
        {
            double frame = Clamp(Fraction, 0, 1) * 200;
            int index = frame >= 200 ? 200 : Math.Min(199, (int)Math.Round(frame));
            if (frame > 0 && index == 0)
                index = 1;
            frames.Viewbox = new Rect(index % 16 * 128, index / 16 * 128, 128, 128);
            dc.DrawRectangle(frames, null, new Rect(0, 0, 88, 88));
            double spark = (double)GetValue(SparkProperty);
            if (spark > 0 && spark < 1)
            {
                dc.PushOpacity(Math.Sin(Math.PI * spark));
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4 + .2;
                    double radius = 30 + 14 * spark;
                    var center = new Point(44 + radius * Math.Cos(angle), 44 + radius * Math.Sin(angle));
                    var pen = new Pen(i % 2 == 0 ? C(A) : Brushes.Goldenrod, 1.8);
                    dc.DrawLine(pen, center - new Vector(3, 0), center + new Vector(3, 0));
                    dc.DrawLine(pen, center - new Vector(0, 3), center + new Vector(0, 3));
                }
                dc.Pop();
            }
            if (kind == 7 && HasAnimatedProperties && Fraction < (double)GetAnimationBaseValue(FractionProperty))
            {
                double y = 68 - 41 * Fraction;
                for (int i = 0; i < 3; i++)
                {
                    double t = (Fraction * 17 + i / 3.0) % 1;
                    dc.DrawEllipse(Brushes.DeepSkyBlue, null, new Point(44, 2 + (y - 2) * t * t), 1.4, 2.7);
                }
            }
        }
    }

    static ComboBox Choice(StackPanel panel, string label, string[] values, int selected)
    {
        var row = Add(panel, new DockPanel { Margin = new Thickness(0, 10, 0, 0) });
        var pick = Pick(values, values[selected]);
        pick.Width = 168;
        pick.Name = label == "界面主题" ? "SkinChoice" : label == "桌面挂件" ? "WidgetChoice" : "PaletteChoice";
        DockTo(row, pick, Dock.Right);
        Add(row, T(label, 16, Ink, true));
        return pick;
    }
    static void SkinSettings(StackPanel panel)
    {
        var skin = Choice(panel, "界面主题", Skins, s.skin);
        var palette = Choice(panel, "默认配色", palettes.Keys.ToArray(), s.theme);
        var widget = Choice(panel, "桌面挂件", Widgets, s.widget);
        var preview = MotionSettings(panel);
        var sample = panel.Children.OfType<Border>().Last();
        Action previewPaper = () => sample.Background = s.skin == 0 ? C(Wash) : wallpaper;
        previewPaper();
        Action visibility = () => ((FrameworkElement)palette.Parent).Visibility =
            s.skin == 0 ? Visibility.Visible : Visibility.Collapsed;
        visibility();
        skin.SelectionChanged += (o, e) =>
        {
            if (skin.SelectedIndex < 0)
                return;
            s.skin = skin.SelectedIndex;
            if(Styled)compact=true;
            visibility();
            ApplyTheme();
            previewPaper();
            if (large != null)
            {
                if (detail == null)
                    RenderLarge();
                else
                {
                    calendarDirty = true;
                    RenderDetail();
                }
            }
            Save();
            Draw();
            preview();
        };
        palette.SelectionChanged += (o, e) =>
        {
            if (palette.SelectedIndex < 0)
                return;
            s.theme = palette.SelectedIndex;
            ApplyTheme();
            Save();
        };
        widget.SelectionChanged += (o, e) =>
        {
            if (widget.SelectedIndex < 0)
                return;
            s.widget = widget.SelectedIndex;
            Save();
            Draw();
            preview();
        };
    }
#if !DISTRIBUTE
    static void TestLiveProgress(string dir)
    {
        s.jobs.Clear();
        for (int i = 0; i < 12; i++)
            s.jobs.Add(new Job { name = "进度" + i, start = day, end = day, status = i < 5 ? 1 : 0 });
        s.motion = 4;
        for (int i = 1; i <= 7; i++)
        {
            s.skin = i <= 6 ? i : 0;
            s.widget = i == 7 ? 8 : 0;
            ApplyTheme();
            level = 1;
            Draw();
            Pump(60);
            Snap(w, System.IO.Path.Combine(dir, "live" + i + ".png"));
            Check(surface.Children.OfType<Canvas>().Single().Children.OfType<ProgressArt>().Single().Fraction ==
                      5d / 12,
                  "live 5/12");
            Change(s.jobs[5], 1);
            Check(surface.Children.OfType<Canvas>().Single().Children.OfType<ProgressArt>().Single().Fraction == .5,
                  "live completion");
            Change(s.jobs[5], 0);
            Check(surface.Children.OfType<Canvas>().Single().Children.OfType<ProgressArt>().Single().Fraction ==
                      5d / 12,
                  "live undo");
        }
        level = 0;
        waitForExit = false;
        Draw();
        testingMotion = true;
        Change(s.jobs[5], 1);
        Pump(220);
        var badge = surface.Children.OfType<Canvas>().Single().Children.OfType<ProgressArt>().Single();
        Check(badge.IsVisible && badge.Fraction > 5d / 12 && badge.Fraction < .5,
              "visible progress transition while docked");
        Pump(820);
        Check(badge.Fraction == .5, "progress settles");
        testingMotion = false;
    }
    static void TestSkins(string dir)
    {
        Check(s.skin == 0 && Widget == 0, "original ring by default");
        for (int i = 1; i <= 8; i++)
        {
            int skin = i <= 6 ? i : 0;
            w.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() =>
                           {
                               Find<ComboBox>(editor).Single(c => c.Name == "SkinChoice").SelectedIndex = skin;
                               Find<ComboBox>(editor).Single(c => c.Name == "WidgetChoice").SelectedIndex =
                                   i == 7 ? 8 : 0;
                               Pump(60);
                               Check(Widget == i % 8 && Store.Load().widget == s.widget && Store.Load().skin == skin,
                                     "skin persistence");
                               if (i == 5)
                                   Snap(editor, System.IO.Path.Combine(dir, "skin-settings.png"));
                               editor.Close();
                           }));
            Settings();
            Pump(180);
            if (i == 8)
                break;
            Snap(large, System.IO.Path.Combine(dir, "skin" + i + ".png"));
            if(i<=6){
                int savedMotion=s.motion;
                s.motion=4;
                testingMotion=true;
                Click(large,"周");
                Pump(55);
                Check(period==2 && parts["header"].RenderTransform.Value.IsIdentity,"fixed theme header "+i);
                Click(large,"月");
                Pump(Pace+90);
                Check(period==1 && parts["month"].OpacityMask==null,"theme transition settled "+i);
                testingMotion=false;
                s.motion=savedMotion;
                ShowJob(s.jobs[0]);
                large.UpdateLayout();
                Snap(large,System.IO.Path.Combine(dir,"details"+i+".png"));
                var badge=Find<ProgressArt>(detailPage).Single();
                double initial=badge.Fraction;
                testingMotion=true;
                s.motion=4;
                var action=Find<Button>(detailPage).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="完成");
                Press(action,true);
                Pump(130);
                var face=(FrameworkElement)VisualTreeHelper.GetChild(action,0);
                Check(face.RenderTransform.Value.M11<.999,"held button");
                Press(action,false);
                Click(large,"完成");
                Pump(280);
                Check(Find<CompletionMark>(detailPage).Any(),"local completion animation");
                Check(Math.Abs(face.RenderTransform.Value.M11-1)<.001,"button released");
                Snap(large,System.IO.Path.Combine(dir,"complete"+i+".png"));
                Pump(750);
                Check(badge.Fraction>initial,"detail progress increases");
                Click(large,"恢复");
                Pump(1050);
                testingMotion=false;
                s.motion=savedMotion;
                Check(badge.Fraction==initial,"detail progress restored");
                w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                    Snap(editor,System.IO.Path.Combine(dir,"form"+i+".png"));
                    editor.Close();
                }));
                Edit(s.jobs[0],focus);
                BackToCalendar();
                large.UpdateLayout();
            }

            foreach (int total in new[] { 0, 1, 6, 12, 37, 100, 309 })
            {
                foreach (int done in new[] { 0, total / 2, total })
                {
                    var art = (ProgressArt)Ring(total, done).Children[0];
                    Check(art.Fraction == (total == 0 ? 0 : (double)done / total), "proportional progress");
                }
            }
        }
    }
#endif
}
