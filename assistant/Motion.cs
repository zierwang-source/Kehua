using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using P = System.Windows.Controls.StackPanel;

partial class Kehua
{
    // Draw beyond the icon bounds without changing the toolbar's layout or hit targets.
    sealed class CompletionMark : FrameworkElement
    {
        const double End = 1345;
        static readonly DependencyProperty TimeProperty = DependencyProperty.Register(
            "Elapsed", typeof(double), typeof(CompletionMark),
            new FrameworkPropertyMetadata(End, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly Color ink = ((SolidColorBrush)C(Notebook?On:Slate)).Color;
        readonly Color coral = ((SolidColorBrush)C(Notebook?On:Coral)).Color;
        public CompletionMark()
        {
            Width = Height = 23;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            BeginAnimation(
                TimeProperty,
                new DoubleAnimation(0, End, TimeSpan.FromMilliseconds(End)) { FillBehavior = FillBehavior.Stop });
        }
        static double Ease(double x)
        {
            x = Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }
        static Pen Stroke(Brush color, double width)
        {
            return new Pen(color, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
                                           LineJoin = PenLineJoin.Round };
        }
        protected override void OnRender(DrawingContext dc)
        {
            double t = (double)GetValue(TimeProperty);
            dc.PushTransform(new ScaleTransform(23.0 / 24, 23.0 / 24));
            if (t >= End)
            {
                dc.DrawGeometry(null, Stroke(new SolidColorBrush(ink), 2), (Geometry)FindResource("lucide.undo-2"));
                dc.Pop();
                return;
            }
            double z = 1 - .13 * Ease(t / 85) + 1.01 * Ease((t - 85) / 205) - .94 * Ease((t - 290) / 265) +
                       .06 * Ease((t - 555) / 120);
            if(Notebook)z=1+(z-1)*.28;
            double m = Ease((t - 655) / 690), tint = Ease(t / 160) * (1 - Ease((t - 940) / 405));
            var color =
                Color.FromRgb((byte)(ink.R + (coral.R - ink.R) * tint), (byte)(ink.G + (coral.G - ink.G) * tint),
                              (byte)(ink.B + (coral.B - ink.B) * tint));
            double phase = Ease((t - 155) / 560);
            if (SkinMotion == 1 || SkinMotion == 5)
            {
                var wash = new SolidColorBrush(coral) { Opacity = (1 - phase) * .32 };
                double radius = 9 + 25 * phase;
                if (SkinMotion == 1)
                    dc.DrawEllipse(null, Stroke(wash, 2), new Point(12, 12), radius, radius);
                else
                    dc.DrawEllipse(wash, null, new Point(12, 12), radius, radius * .9);
            }
            if (SkinMotion == 4 || SkinMotion == 6)
            {
                var stamp = new SolidColorBrush(Notebook?((SolidColorBrush)C(A)).Color:coral) { Opacity = 1 - phase };
                dc.DrawRoundedRectangle(null, Stroke(stamp, 1.5), new Rect(-3, -3, 30, 30), SkinMotion == 4 ? 15 : 6,
                                        SkinMotion == 4 ? 15 : 6);
            }
            for (int i = 0; i < 14 && SkinMotion != 3 && SkinMotion != 4; i++)
            {
                double u = (t - 235 - i % 3 * 19) / 585;
                if (u <= 0 || u >= 1)
                    continue;
                double a = i * Math.PI / 7 + .15;
                var dir = new Vector(Math.Cos(a), Math.Sin(a));
                double r = 12.5 + (18.5 + 5.5 * (i % 3)) * (1 - Math.Pow(1 - u, 3));
                var p = new Point(12, 12 + 3.5 * u * u) + dir *r;
                var particle = coral;
                if (SkinMotion == 2 || SkinMotion == 6)
                    particle = new[] { coral, Colors.SandyBrown, Colors.MediumSeaGreen, Colors.LightCoral }[i % 4];
                var brush = new SolidColorBrush(particle) { Opacity = 1 - Ease((u - .33) / .67) };
                double size = (1 - Math.Pow(u, 1.5)) * Ease(u / .12);
                if (i % 2 == 0)
                    dc.DrawEllipse(brush, null, p, 1.25 * size, 1.25 * size);
                else
                    dc.DrawLine(Stroke(brush, 1.8 * size), p, p + dir * (6 * (1 - u)));
            }
            dc.PushTransform(new ScaleTransform(z, z, 12, 12));
            var pen = Stroke(new SolidColorBrush(color), 2);
            var tip = new Point(9 - 5 * m, 17 - 8 * m);
            var start = new Point(4 + 5 * m - 8 * m * (1 - m), 12 - 8 * m);
            var end = new Point(20 - 11 * m, 6 + 8 * m);
            double trace = (SkinMotion == 3 || SkinMotion == 4) ? Ease(t / 430) : 1;
            dc.DrawLine(pen, start, start + (tip - start) * Math.Min(1, trace * 3));
            if (trace > 1.0 / 3)
                dc.DrawLine(pen, tip, tip + (end - tip) * ((trace * 3 - 1) / 2));
            // Grow the curved return stroke from the moving vertex into the Lucide undo outline.
            double length = Ease((t - 755) / 590) * (14 + 5.5 * Math.PI);
            if (length > 0)
            {
                var tail = new StreamGeometry();
                using (var path = tail.Open())
                {
                    path.BeginFigure(tip, false, false);
                    path.LineTo(tip + new Vector(Math.Min(length, 10.5), 0), true, false);
                    if (length > 10.5)
                    {
                        double angle = Math.Min(Math.PI, (length - 10.5) / 5.5);
                        path.ArcTo(tip + new Vector(10.5 + 5.5 * Math.Sin(angle), 5.5 * (1 - Math.Cos(angle))),
                                   new Size(5.5, 5.5), 0, false, SweepDirection.Clockwise, true, false);
                        if (length > 10.5 + 5.5 * Math.PI)
                            path.LineTo(tip + new Vector(21 + 5.5 * Math.PI - length, 11), true, false);
                    }
                }
                dc.DrawGeometry(null, pen, tail);
            }
            dc.Pop();
            dc.Pop();
        }
    }
    static readonly string[] styles = { "苹果式", "鸿蒙式", "灵动趣味", "混合", "跟随主题" };
    static bool still, testingMotion;
    static bool Motion
    {
        get {
            return testingMotion || (!still && SystemParameters.ClientAreaAnimation);
        }
    }
    static bool Flow
    {
        get {
            return StyleIndex == 1;
        }
    }
    static bool Playful
    {
        get {
            return StyleIndex == 2;
        }
    }
    static bool Mixed
    {
        get {
            return StyleIndex == 3;
        }
    }
    static int Pace
    {
        get {
            return SkinMotion == 0 ? (Flow      ? 420
                                      : Playful ? 470
                                      : Mixed   ? 230
                                                : 350)
                                   : new[] { 0, 410, 360, 210, 310, 460, 330 }[SkinMotion];
        }
    }
    static DoubleAnimationUsingKeyFrames Frames(int ms, int delay, bool spring, params double[] values)
    {
        var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(delay),
                                                    FillBehavior = FillBehavior.Stop };
        for (int i = 0; i < values.Length; i++)
        {
            var t = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * i / (values.Length - 1.0)));
            var curve = spring && Playful ? new KeySpline(.24, .56, .32, 1)
                        : Flow            ? new KeySpline(.28, 0, .12, 1)
                                          : new KeySpline(.18, .76, .26, 1);
            a.KeyFrames.Add(new SplineDoubleKeyFrame(values[i], t, curve));
        }
        return a;
    }
    static void Fade(UIElement el, double from, double to, int ms, int delay = 0, Action finish = null)
    {
        if (!Motion)
        {
            if (finish != null)
                finish();
            return;
        }
        var a = Frames(ms, delay, false, from, to);
        a.FillBehavior = FillBehavior.HoldEnd;
        el.Opacity = from;
        a.Completed += (o, e) =>
        {
            el.Opacity = to;
            el.BeginAnimation(UIElement.OpacityProperty, null);
            if (finish != null)
                finish();
        };
        el.BeginAnimation(UIElement.OpacityProperty, a);
    }
    static void Move(UIElement el, double x, double y, double sx = 1, double sy = 1, double ox = .5, double oy = .5,
                     int ms = 0)
    {
        if (!Motion)
            return;
        if (ms == 0)
            ms = Pace;
        var scale = new ScaleTransform();
        var shift = new TranslateTransform();
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(shift);
        el.RenderTransformOrigin = new Point(ox, oy);
        el.RenderTransform = group;
        Action<Animatable, DependencyProperty, double, double> run = (obj, prop, v, end) =>
        {
            if (v == end)
                return;
            double bounce = Playful ? .105 : StyleIndex == 0 ? .018 : 0;
            var a = bounce == 0 ? Frames(ms, 0, false, v, end) : Frames(ms, 0, true, v, end + (end - v) * bounce, end);
            obj.BeginAnimation(prop, a);
        };
        run(scale, ScaleTransform.ScaleXProperty, sx, 1);
        run(scale, ScaleTransform.ScaleYProperty, sy, 1);
        run(shift, TranslateTransform.XProperty, x, 0);
        run(shift, TranslateTransform.YProperty, y, 0);
    }
    // Only animate the changing page. Navigation and binding stay in place.
    static void PaperMotion(UIElement el, double direction = 1)
    {
        if (!Motion) return;
        int ms = Pace;
        switch (SkinMotion)
        {
            case 1:
                Move(el, 0, 11, .994, .994);
                Fade(el, .28, 1, ms * 3 / 4);
                break;
            case 2:
                Move(el, 0, 4, .95, .95);
                Fade(el, .55, 1, 110);
                break;
            case 3:
            case 5:
                bool wash = SkinMotion == 5;
                GradientBrush mask = wash
                    ? (GradientBrush)new RadialGradientBrush { Center=new Point(.38,.22), GradientOrigin=new Point(.38,.22), RadiusX=1, RadiusY=1 }
                    : new LinearGradientBrush { StartPoint=new Point(0,0), EndPoint=new Point(1,.05) };
                var front = new GradientStop(Colors.White,1.1);
                var edge = new GradientStop(Color.FromArgb(wash?(byte)65:(byte)95,255,255,255),1.5);
                mask.GradientStops.Add(front);
                mask.GradientStops.Add(edge);
                el.OpacityMask=mask;
                var sweep=Frames(ms,0,false,wash?-.42:-.14,1.1);
                sweep.Completed+=(o,e)=>{if(el.OpacityMask==mask)el.OpacityMask=null;};
                front.BeginAnimation(GradientStop.OffsetProperty,sweep);
                edge.BeginAnimation(GradientStop.OffsetProperty,Frames(ms,0,false,0,1.5));
                break;
            case 4:
                Move(el,0,direction<0?6:-6,1,.955,.5,0);
                Fade(el,.3,1,ms*2/3);
                break;
            case 6:
                Move(el,0,-7,.98,.98,.48,.05);
                var tilt=new RotateTransform();
                ((TransformGroup)el.RenderTransform).Children.Add(tilt);
                tilt.BeginAnimation(RotateTransform.AngleProperty,Frames(ms,0,true,direction<0?-1.3:1.3,-.18,0));
                Fade(el,.42,1,125);
                break;
        }
    }
    static void Enter(UIElement el, double x = 0, double y = 16)
    {
        if (!Motion)
            return;
        if(SkinMotion!=0){PaperMotion(el);return;}
        double z = Flow ? .84 : Playful ? .78 : Mixed ? 1 : .96;
        Move(el, x, y, z, z, Flow ? 0 : .5, Flow ? 0 : .5);
        Fade(el, 0, 1, Pace * 2 / 3);
    }
    static void Unfold(FrameworkElement el, bool horizontal)
    {
        if (!Motion)
            return;
        Move(el, 0, 0,
             horizontal ? (Flow      ? .14
                           : Playful ? .32
                                     : .72)
                        : 1,
             horizontal ? 1
                        : (Flow      ? .16
                           : Playful ? .42
                                     : .78),
             0, 0);
        Fade(el, 0, 1, Pace / 2);
    }
    static void Grow(FrameworkElement el)
    {
        if (!Motion)
            return;
        el.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
        el.Measure(new Size(345, double.PositiveInfinity));
        el.BeginAnimation(FrameworkElement.MaxHeightProperty, Frames(Pace, 0, false, 0, el.DesiredSize.Height));
        Fade(el, 0, 1, Pace * 2 / 3);
    }
    static void Press(Button button,bool down)
    {
        if(button.Cursor==Cursors.SizeNS || VisualTreeHelper.GetChildrenCount(button)==0)return;
        // Scale the template face so the hit target and page transition stay independent.
        var face=(FrameworkElement)VisualTreeHelper.GetChild(button,0);
        var scale=face.RenderTransform as ScaleTransform;
        if(scale==null || scale.IsFrozen){
            if(!down || !Motion)return;
            face.RenderTransformOrigin=new Point(.5,.5);
            face.RenderTransform=scale=new ScaleTransform();
        }
        double depth=SkinMotion==2?.91:SkinMotion==6?.93:SkinMotion==3?.98:.955;
        double rebound=SkinMotion==2?1.065:SkinMotion==6?1.04:Playful?1.035:1;
        double start=scale.ScaleX;
        scale.ScaleX=scale.ScaleY=down&&Motion?depth:1;
        foreach(var prop in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty}){
            var curve=down?Frames(85,0,false,start,depth):
                rebound>1?Frames(230,0,true,start,rebound,1):Frames(155,0,false,start,1);
            scale.BeginAnimation(prop,Motion?curve:null);
        }
    }
    static void SwitchMotion(CheckBox sw)
    {
        if (!Motion)
            return;
        var knob = sw.Template.FindName("knob", sw) as FrameworkElement;
        if (knob != null)
            Move(knob, sw.IsChecked == true ? -14 : 14, 0, Flow ? 1.3 : 1, 1, .5, .5, Pace * 2 / 3);
    }
    static void Progress(Canvas ring, int previous, int current, int total)
    {
        if (Widget != 0)
        {
            if (ring.Parent is Grid)
                ((ProgressArt)ring.Children[0]).Animate(total == 0 ? 0 : (double)previous / total);
            return;
        }
        if (!Motion || current <= previous || total == 0)
            return;
        int ms = Mixed ? 380 : Pace;
        var paths = ring.Children.OfType<System.Windows.Shapes.Path>().ToArray();
        for (int i = previous; i < current && i < paths.Length; i++)
        {
            var path = paths[i];
            var gray = new System.Windows.Shapes.Path { Data = path.Data, Stroke = C(Hair),
                                                        StrokeThickness = path.StrokeThickness,
                                                        StrokeStartLineCap = PenLineCap.Round,
                                                        StrokeEndLineCap = PenLineCap.Round };
            ring.Children.Insert(ring.Children.IndexOf(path), gray);
            double len = 245.0 / total / path.StrokeThickness;
            path.StrokeDashArray = new DoubleCollection { len, 2 * len };
            path.BeginAnimation(Shape.StrokeDashOffsetProperty, Frames(ms, 0, false, len, 0));
        }
        var text = ring.Children.OfType<TextBlock>().First();
        var old = T(previous + "/" + total, text.FontSize);
        old.Width = 88;
        old.TextAlignment = TextAlignment.Center;
        At(ring, old, 0, Canvas.GetTop(text));
        var up = new TranslateTransform();
        old.RenderTransform = up;
        up.BeginAnimation(TranslateTransform.YProperty, Frames(ms / 2, 0, false, 0, Flow ? -5 : -15));
        Fade(old, 1, 0, ms / 2, 0, () => ring.Children.Remove(old));
        Move(text, 0, Flow ? 0 : 14, Flow ? 1.35 : 1, Flow ? 1.35 : 1, .5, .5, ms);
        if (current != total)
            Fade(text, 0, 1, ms / 2);
        var zoom = new ScaleTransform();
        var jump = new TranslateTransform();
        var g = new TransformGroup();
        g.Children.Add(zoom);
        g.Children.Add(jump);
        ring.RenderTransformOrigin = new Point(.5, .5);
        ring.RenderTransform = g;
        double peak = Playful ? 1.13 : Flow ? 1.18 : Mixed ? 1.12 : 1.05;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            zoom.BeginAnimation(p, Frames(ms + 80, 0, true, 1, .96, peak, 1));
        if (Playful)
            jump.BeginAnimation(TranslateTransform.YProperty, Frames(ms + 80, 0, true, 0, 3, -12, 1, 0));
        if (Flow || Mixed || current == total)
        {
            var halo = At(
                ring,
                new Ellipse { Width = 78, Height = 78, Stroke = C(A), StrokeThickness = 1.5, IsHitTestVisible = false },
                5, 5);
            var z = new ScaleTransform();
            halo.RenderTransformOrigin = new Point(.5, .5);
            halo.RenderTransform = z;
            foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                z.BeginAnimation(prop, Frames(ms + 100, 0, false, 1, 1.36));
            Fade(halo, .7, 0, ms + 100, 0, () => ring.Children.Remove(halo));
        }
        if (Playful || (Mixed && current == total))
        {
            int count = Playful ? 10 : 6;
            for (int i = 0; i < count; i++)
            {
                double angle = 2 * Math.PI * i / count;
                var dot =
                    At(ring, new Ellipse { Width = 4, Height = 4, Fill = C(A), IsHitTestVisible = false }, 42, 42);
                var tr = new TranslateTransform();
                dot.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.XProperty,
                                  Frames(ms, 0, false, 34 * Math.Cos(angle), 49 * Math.Cos(angle)));
                tr.BeginAnimation(TranslateTransform.YProperty,
                                  Frames(ms, 0, false, 34 * Math.Sin(angle), 49 * Math.Sin(angle)));
                Fade(dot, 1, 0, ms, 0, () => ring.Children.Remove(dot));
            }
        }
        if (current == total)
        {
            var mark = At(ring, Icon("check", A, 42), 23, 23);
            mark.Opacity = 0;
            mark.BeginAnimation(UIElement.OpacityProperty, Frames(1250, ms, false, 0, 1, 1, 1, 0));
            text.Opacity = 1;
            var countFade = Frames(1250, ms, false, 1, 0, 0, 0, 1);
            text.BeginAnimation(UIElement.OpacityProperty, countFade);
        }
    }
    static Action MotionSettings(P p)
    {
        var row = Add(p, new DockPanel { Margin = new Thickness(0, 14, 0, 6) });
        var pick = Pick(styles, styles[s.motion]);
        pick.Width = 168;
        DockTo(row, pick, Dock.Right);
        Add(row, T("动效风格", 16, Ink, true));
        var sample = new Grid { Height = 126, IsHitTestVisible = false };
        Add(p, Card(sample, C(Wash), 18)).Margin = new Thickness(0, 8, 0, 8);
        Action preview = () =>
        {
            sample.Children.Clear();
            var ring = Add(sample, Ring(5, 3));
            Progress(ring, 2, 3, 5);
        };
        sample.Loaded += (o, e) => preview();
        pick.SelectionChanged += (o, e) =>
        {
            if (pick.SelectedIndex < 0)
                return;
            s.motion = pick.SelectedIndex;
            s.motionChosen = true;
            Save();
            preview();
        };
        Add(p, Btn("重播动效", preview));
        return preview;
    }
    static int shown = -1, lastDone = -1;
    static Border ribbon, drawer;
    static bool Fold()
    {
        if (!Motion || level != 0 || shown <= 0 || surface == null)
            return false;
        var old = surface;
        shown = 0;
        int ms = Pace * 2 / 3;
        if (waitForExit)
        {
            // Slide the ball to the same edge as the resting tab while the list closes.
            double target = s.x + 44 < area.Left + area.Width / 2 ? area.Left - 76 : area.Right - 40;
            var slide = Frames(ms, drawer == null ? 0 : ms / 2, false, w.Left, target);
            slide.FillBehavior = FillBehavior.HoldEnd;
            w.BeginAnimation(Window.LeftProperty, slide);
        }
        Action<Border, bool, int> hide = (el, horizontal, delay) =>
        {
            if (el == null)
                return;
            el.IsHitTestVisible = false;
            var z = new ScaleTransform();
            el.RenderTransform = z;
            el.RenderTransformOrigin = new Point(0, 0);
            z.BeginAnimation(horizontal ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty,
                             Frames(ms, delay, false, 1, .09));
            Fade(el, 1, 0, ms, delay,
                 horizontal ? (Action)(() =>
                                       {
                                           if (surface == old && level == 0)
                                               Draw();
                                       })
                            : null);
        };
        hide(drawer, false, 0);
        hide(ribbon, true, drawer == null ? 0 : ms / 2);
        return true;
    }
    static void Dismiss(Window v)
    {
        if (!Motion || !v.IsVisible)
        {
            v.Close();
            return;
        }
        if (!v.IsEnabled)
            return;
        v.IsEnabled = false;
        var t = new TranslateTransform();
        ((UIElement)v.Content).RenderTransform = t;
        t.BeginAnimation(TranslateTransform.XProperty, Frames(Pace / 2, 0, false, 0, Flow ? 0 : 26));
        t.BeginAnimation(TranslateTransform.YProperty, Frames(Pace / 2, 0, false, 0, Flow ? 24 : 0));
        Fade((UIElement)v.Content, 1, 0, Pace / 2, 0,
             () =>
             {
                 if (v.IsVisible)
                     v.Close();
             });
    }
    static void Saved(Window v)
    {
        v.Close();
        if (!Motion)
            return;
        var host = large != null ? large : w;
        if (!host.IsVisible)
            return;
        var saved = Row();
        Add(saved, Icon("check", Ink, 17)).Margin = new Thickness(0, 0, 6, 0);
        Add(saved, T("已保存", 14, Ink, true));
        var badge = Card(saved, C(White), 16, true);
        badge.Padding = new Thickness(16, 8, 16, 8);
        badge.Margin = new Thickness(12);
        var tip = new System.Windows.Controls.Primitives.Popup {
            PlacementTarget = host, Placement = System.Windows.Controls.Primitives.PlacementMode.Center,
            AllowsTransparency = true, Child = badge, IsHitTestVisible = false
        };
        tip.IsOpen = true;
        Move(badge, 0, 8, .95, .95);
        Fade(badge, 1, 0, 210, 510, () => tip.IsOpen = false);
    }

    static Dictionary<string, FrameworkElement> parts = new Dictionary<string, FrameworkElement>();
    static int lastPeriod = -1;
    static DateTime lastFocus;
    static MovingSelection movingSelection;

    // Week rows clip their contents while the month contracts. Draw the travelling
    // outline above those rows and follow the live destination as the grid moves.
    sealed class MovingSelection : FrameworkElement
    {
        static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(MovingSelection),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly FrameworkElement target;
        readonly Point start;
        readonly Pen pen;
        public MovingSelection(FrameworkElement circle, Point from)
        {
            target = circle;
            start = from;
            var ellipse=circle as Ellipse;
            pen=ellipse==null?new Pen(C(Ink),1.6):new Pen(ellipse.Stroke,ellipse.StrokeThickness);
            IsHitTestVisible = false;
            Panel.SetZIndex(this, 10);
        }
        public Point Position
        {
            get {
                var end = target.TranslatePoint(new Point(), large);
                return start + (end - start) * (double)GetValue(ProgressProperty);
            }
        }
        public void Start()
        {
            CalendarHost.Children.Add(this);
            if(target is Ellipse)((Ellipse)target).Stroke=Brushes.Transparent;else target.Opacity=0;
            var animation = Frames(Pace, 0, false, 0, 1);
            animation.FillBehavior = FillBehavior.HoldEnd;
            animation.Completed += (o, e) => Finish();
            BeginAnimation(ProgressProperty, animation);
        }
        public void Finish()
        {
            if (movingSelection != this)
                return;
            movingSelection = null;
            if(target is Ellipse)((Ellipse)target).Stroke=pen.Brush;else target.Opacity=1;
            ((Grid)Parent).Children.Remove(this);
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (movingSelection != this)
                return;
            var p = large.TranslatePoint(Position, this);
            double r = target.ActualWidth / 2;
            if(target is Border){
                dc.PushTransform(new RotateTransform(-5,p.X+r,p.Y+r));
                dc.DrawRoundedRectangle(null,pen,new Rect(p.X,p.Y,2*r,2*r),18,18);
                dc.Pop();return;
            }
            dc.DrawEllipse(null, pen, new Point(p.X + r, p.Y + r), r - pen.Thickness / 2, r - pen.Thickness / 2);
        }
    }

    static void CalendarTransition(bool launching)
    {
        var old = parts;

        var before = new Dictionary<string, Point>();
        bool existing = large.IsVisible && calendarRoot != null && calendarRoot.IsVisible && old.Count > 0;
        if (Motion && existing)
            foreach (var kv in old)
                if (kv.Value.IsVisible && large.IsAncestorOf(kv.Value))
                    before[kv.Key] = kv.Value.TranslatePoint(new Point(), large);
        if (movingSelection != null)
        {
            before["selection"] = movingSelection.Position;
            movingSelection.Finish();
        }
        parts = new Dictionary<string, FrameworkElement>();
        CalendarPage();
        var root = calendarRoot;
        if (Motion && !launching)
        {
            if (!existing)
            {
                double z = Flow ? .80 : Playful ? .88 : .98;
                Move(root, Flow ? 0 : 70, Flow ? 42 : 0, z, z, .5, Flow ? .74 : .5);
                Fade(root, 0, 1, Pace * 2 / 3);
            }
            else
            {
                bool tab = period != lastPeriod;
                bool flip =
                    !tab && ((period == 0 && focus.Year != lastFocus.Year) ||
                             (period == 1 && (focus.Year != lastFocus.Year || focus.Month != lastFocus.Month)) ||
                             (period == 2 &&
                              focus.AddDays(-(int)focus.DayOfWeek) != lastFocus.AddDays(-(int)lastFocus.DayOfWeek)) ||
                             (period == 3 && focus != lastFocus));
                large.UpdateLayout();
                if (!flip && old.ContainsKey("month") && parts.ContainsKey("month"))
                    ((MonthPanel)parts["month"]).ContinueFrom((MonthPanel)old["month"]);
                if (tab || flip)
                {
                    foreach (UIElement child in root.Children.Cast<UIElement>().SkipWhile(c=>c!=parts["header"]).Skip(1))
                    {
                        double z = tab && Flow ? (period > lastPeriod ? .74 : 1.16) : 1;
                        double dx = flip ? Math.Sign((focus - lastFocus).Days) * Math.Min(220, large.ActualWidth * .23)
                                    : tab && !Flow ? (period - lastPeriod) * 25
                                                   : 0;
                        if (SkinMotion != 0)
                            PaperMotion(child,dx);
                        else
                        {
                            Move(child, dx, 0, z, z);
                            Fade(child, 0, 1, Pace * 2 / 3);
                        }
                    }
                }
                foreach (var kv in parts)
                {
                    var el = kv.Value;
                    string key = kv.Key;
                    Point from;
                    if (!el.IsVisible)
                        continue;
                    if (key != "selection" && key != "tab" && !key.StartsWith("bar:"))
                        continue;
                    if (key.StartsWith("bar:") && !tab && !flip && !before.ContainsKey(key))
                    {
                        Unfold(el, true);
                        continue;
                    }
                    if (key == "tab" && !tab)
                        continue;
                    if (key != "tab" && (tab || flip))
                        continue;
                    if (!before.TryGetValue(key, out from))
                        continue;
                    Vector delta = from - el.TranslatePoint(new Point(), large);
                    if (delta.Length > .5 && key == "selection")
                    {
                        movingSelection = new MovingSelection(el, from);
                        movingSelection.Start();
                    }
                    else if (delta.Length > .5)
                    {
                        if(key=="tab" && parts.ContainsKey("tabLabel") && s.skin!=3){
                            // Keep the selected label legible until its moving background arrives.
                            var label=(TextBlock)parts["tabLabel"];
                            var ink=new SolidColorBrush(((SolidColorBrush)C(On)).Color);
                            label.Foreground=ink;
                            var colors=new ColorAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                            colors.KeyFrames.Add(new DiscreteColorKeyFrame(((SolidColorBrush)C(Ink)).Color,KeyTime.FromTimeSpan(TimeSpan.Zero)));
                            colors.KeyFrames.Add(new LinearColorKeyFrame(ink.Color,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Pace*.45))));
                            ink.BeginAnimation(SolidColorBrush.ColorProperty,colors);
                            Fade(el,.25,1,Pace/2);
                        }
                        Move(el, delta.X, delta.Y);
                    }
                }
            }
        }
        lastPeriod = period;
        lastFocus = focus;
    }
    static void TaskFeedback(Job j, int action, Point? pos)
    {
        if (!Motion || !pos.HasValue || level != 2)
            return;
        var host = surface;
        var line = new DockPanel();
        if (action == 1)
        {
            var check = Icon("check", TextAccent, 17);
            check.Margin = new Thickness(0, 0, 6, 0);
            DockTo(line, check, Dock.Left);
        }
        var t = Add(line, T(j.name, 15, action == 1 ? TextAccent : Ink));
        if (action == 1)
            t.TextDecorations = TextDecorations.Strikethrough;
        var ghost = Card(line, C(Wash), 12);
        ghost.Padding = new Thickness(10, 6, 10, 6);
        ghost.Width = 216;
        ghost.IsHitTestVisible = false;
        At(host, ghost, 95, pos.Value.Y + 6);
        var tr = new TranslateTransform();
        ghost.RenderTransform = tr;
        tr.BeginAnimation(TranslateTransform.XProperty, Frames(Pace, 0, false, 0, action == 3 ? 112 : 0));
        tr.BeginAnimation(TranslateTransform.YProperty, Frames(Pace, 0, false, 0,
                                                               action == 1   ? 40
                                                               : action == 2 ? -12
                                                                             : 0));
        Fade(ghost, 1, 0, Pace, 0, () => host.Children.Remove(ghost));
    }
#if !DISTRIBUTE
    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (o, e) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static bool Animating(UIElement el)
    {
        var g = el.RenderTransform as TransformGroup;
        return g != null && g.Children.Any(t => t.HasAnimatedProperties);
    }
    static void CheckDivider(string dir)
    {
        var panel = (MonthPanel)parts["month"];
        var handle = parts["handle"];
        var selected = parts["selection"];
        var row = parts["week:" + ((day.Day - 1 + (int)new DateTime(day.Year, day.Month, 1).DayOfWeek) / 7)];
        Func<FrameworkElement, double> y = el => el.TranslatePoint(new Point(), panel).Y;
        Action tap = () =>
        {
            foreach (var ev in new[] { UIElement.PreviewMouseLeftButtonDownEvent,
                                       UIElement.PreviewMouseLeftButtonUpEvent })
                handle.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount,
                                                           MouseButton.Left) { RoutedEvent = ev });
        };
        panel.Seek(0);
        panel.SetSplit(false);
        Pump(50);
        double full = y(handle), relative = y(selected) - y(row);
        tap();
        Pump(Pace / 3);
        double mid = y(handle);
        Check(compact && mid < full && panel.Progress < 1, "divider moves on pointer click "+compact+" "+mid+"/"+full+" progress="+panel.Progress+" active="+large.IsActive);
        tap();
        Check(Math.Abs(mid - y(handle)) < 1, "reverse starts at displayed position");
        Pump(Pace + 90);
        Check(!compact && Math.Abs(y(handle) - full) < 1, "reverse settles");
        var frames = new List<string>();
        double last = full;
        bool opening = true;
        EventHandler sample = (o, e) =>
        {
            double now = y(handle);
            Check(opening ? now <= last + .1 : now >= last - .1, "divider direction");
            Check(Math.Abs(y(selected) - y(row) - relative) < .1, "selection stays with date");
            Check(ReferenceEquals(handle, parts["handle"]), "stable handle");
            frames.Add(panel.Progress.ToString("F4") + " " + now.ToString("F2") + " " + y(row).ToString("F2"));
            last = now;
        };
        CompositionTarget.Rendering += sample;
        try
        {
            tap();
            Pump(Pace + 100);
            Check(panel.Progress == 1 && last < full, "split endpoint");
            opening = false;
            tap();
            Pump(Pace + 100);
            Check(panel.Progress == 0 && Math.Abs(last - full) < 1, "month endpoint");
        }
        finally
        {
            CompositionTarget.Rendering -= sample;
        }
        Check(frames.Distinct().Count() > 4, "intermediate frames");
        System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "divider" + s.motion + ".txt"), frames);
        panel.Seek(.47);
        double released = y(handle);
        panel.SetSplit(true);
        Check(Math.Abs(y(handle) - released) < 1, "drag release continuity");
        Pump(Pace + 50);
    }
    static void MotionTest(string dir)
    {
        Check(StyleIndex == 1, "default motion");
        testingMotion = true;
        foreach (int style in new[] { 0, 2, 3, 1 })
        {
            w.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() =>
                           {
                               var v = editor;
                               var pick = Find<ComboBox>(v).Single(c => c.Items.Count == styles.Length);
                               pick.SelectedIndex = style;
                               Click(v, "重播动效");
                               Pump(100);
                               Check(s.motion == style && Store.Load().motion == style, "motion saved in SQLite");
                               Check(Find<Canvas>(v).Any(c => Animating(c)), "preview running");
                               v.Close();
                           }));
            Settings();
            level = 0;
            Draw();
            Pump(40);
            level = 1;
            Draw();
            Pump(35);
            level = 2;
            Draw();
            Pump(45);
            Check(Animating(drawer), "drawer animation");
            level = 0;
            Draw();
            Pump(45);
            level = 2;
            Draw();
            Pump(70);
            Check(surface.Width == 348, "reopen");
            var job = s.jobs.First(j => j.status == 0 && j.Includes(day));
            Change(job, 1);
            Pump(110);
            Check(Animating(surface.Children.OfType<Canvas>().Last()), "completion");
            Change(job, 0);
            detail = null;
            period = 1;
            compact = false;
            focus = day;
            s.x = style % 2 == 0 ? area.Left + 10 : area.Right - 100;
            s.y = style < 2 ? area.Top + 30 : area.Bottom - 110;
            level = 2;
            Draw();
            w.UpdateLayout();
            var ball = PresentationSource.FromVisual(surface).CompositionTarget.TransformFromDevice.Transform(
                surface.PointToScreen(new Point(58, 58)));
            Click(w, "更多");
            Check(flight != null, "calendar launch");
            flight.Verify(dir, ball);
            if (Flow)
            {
                Open("日历", true);
                Pump(65);
                Check(flight != null, "repeat launch");
                Click(large, "周");
                Check(flight == null && period == 2, "navigation interrupts launch");
                Click(large, "月");
            }
            if (Mixed)
            {
                Open("日历", true);
                Pump(50);
                large.Close();
                Check(flight == null && large == null, "close during launch");
                Open("日历");
                Pump(500);
            }
            Pump(70);
            Click(large, "周");
            Pump(60);
            Check(period == 2, "week");
            Click(large, "月");
            Pump(60);
            SelectDay(day);
            Pump(80);
            Check(parts.ContainsKey("agenda"), "agenda");
            CheckDivider(dir);
            var other = new DateTime(day.Year, day.Month, day.Day <= 14 ? 22 : 4);
            SelectDay(other);
            Pump(65);
            Check(movingSelection != null && movingSelection.Parent == CalendarHost &&
                      !movingSelection.IsHitTestVisible,
                  "selection above clipped weeks");
            if (Flow)
                Snap(large, System.IO.Path.Combine(dir, "moving.png"));
            SelectDay(day);
            Pump(Pace + 180);
            Check(movingSelection == null && ((Ellipse)parts["selection"]).Stroke != Brushes.Transparent,
                  "interrupted selection settles");
            Click(large, "展开月历");
            Pump(70);
            Check(!compact, "expanded");
            SelectDay(day);
            Pump(60);
            ShowJob(job);
            Pump(80);
            Click(large, "返回");
            Pump(60);
            large.Close();
            level = 0;
            Draw();
            Pump(650);
            Check(surface.Width == DockSize, "fold settled");
        }
        Notify(new Job { name = "提醒动效测试", start = day }, true);
        Pump(80);
        Click(alerts.Last(), "知道了");
        Pump(520);
        Check(alerts.Count == 0, "dismiss animation");
        testingMotion = false;
        level = 2;
        Draw();
    }
#endif
}
