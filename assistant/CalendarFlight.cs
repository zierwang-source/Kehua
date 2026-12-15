using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Kehua
{
    static CalendarFlight flight;

    // A native window cannot draw outside its frame. Move the rendered calendar
    // across the desktop, then reveal the live window at the same client bounds.
    sealed class CalendarFlight
    {
        const int ExStyle = -20, Transparent = 0x20, NoActivate = 0x08000000;
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int Style(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetStyle(IntPtr hwnd, int index, int value);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        const int DwmCloak = 13, DwmCloaked = 14;
        bool Cloak(int value)
        {
            return DwmSetWindowAttribute(hwnd, DwmCloak, ref value, sizeof(int)) == 0;
        }
        readonly Window target;
        readonly Point start;
        readonly IntPtr hwnd;
        bool landed, cloaked;
        readonly Stopwatch clock = new Stopwatch();
        readonly MatrixTransform transform = new MatrixTransform();
        readonly RectangleGeometry clip = new RectangleGeometry();
        readonly int duration = Flow ? 540 : Playful ? 580 : Mixed ? 340 : 450;
        Window overlay;
        FrameworkElement image;
        Rect destination;
        Point origin;
        public CalendarFlight(Window window, Point screenPoint)
        {
            target = window;
            start = screenPoint;
            hwnd = new WindowInteropHelper(target).EnsureHandle();
            cloaked = Cloak(1);

            target.Closing += Closing;
            target.PreviewMouseDown += Interrupt;
            target.PreviewKeyDown += InterruptKey;
            target.LocationChanged += Moved;
        }
        void Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Finish();
        }
        void Interrupt(object sender, MouseButtonEventArgs e)
        {
            Finish();
        }
        void InterruptKey(object sender, KeyEventArgs e)
        {
            Finish();
        }
        void Moved(object sender, EventArgs e)
        {
            if (clock.IsRunning)
                Finish();
        }
        public void Start()
        {
            bool started = false;
            try
            {

                if (!cloaked)
                    return;
                target.UpdateLayout();
                var client = (FrameworkElement)VisualTreeHelper.GetChild(target, 0);
                var source = PresentationSource.FromVisual(client);
                var toDip = source.CompositionTarget.TransformFromDevice;
                var dpi = VisualTreeHelper.GetDpi(client);
                destination = new Rect(toDip.Transform(client.PointToScreen(new Point())), client.RenderSize);
                var bounds = destination;
                bounds.Union(new Rect(start.X - 46, start.Y - 46, 92, 92));
                bounds.Inflate(16, 36);
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(destination.Width * dpi.DpiScaleX),
                                                    (int)Math.Ceiling(destination.Height * dpi.DpiScaleY),
                                                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                bitmap.Render(client);
                bitmap.Freeze();
                var page = new Image { Source = bitmap, Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(page, BitmapScalingMode.Linear);
                var canvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
                image = Add(canvas, new Border { Background = target.Background, Child = page,
                                                 Width = destination.Width, Height = destination.Height, Clip = clip,
                                                 RenderTransform = transform, Opacity = 0 });
                clip.Rect = new Rect(client.RenderSize);
                overlay = Win("可划", true);
                overlay.ShowInTaskbar = false;
                overlay.ShowActivated = false;
                overlay.Focusable = false;
                overlay.SizeToContent = SizeToContent.Manual;
                overlay.Left = bounds.Left;
                overlay.Top = bounds.Top;
                overlay.Width = bounds.Width;
                overlay.Height = bounds.Height;
                overlay.Content = canvas;
                var h = new WindowInteropHelper(overlay).EnsureHandle();
                overlay.Show();
                SetStyle(h, ExStyle, Style(h, ExStyle) | Transparent | NoActivate);
                overlay.UpdateLayout();
                origin = toDip.Transform(canvas.PointToScreen(new Point()));
                Position(0);
                clock.Start();
                CompositionTarget.Rendering += Frame;
                started = true;
            }
            finally
            {
                if (!started)
                    Finish();
            }
        }
        void Frame(object sender, EventArgs e)
        {
            double t = clock.Elapsed.TotalMilliseconds / duration;
            if (t >= 1)
            {
                Position(1);
                Finish();
                return;
            }
            Position(t);
        }
        void Position(double t)
        {
            double u = Math.Min(1, t / .90);
            double travel = 1 - Math.Pow(1 - u, 3) * (1 + 2.3 * u);
            double grow = Flow ? u * u * (3 - 2 * u) : 1 - Math.Pow(1 - u, Mixed ? 3 : 2);
            if (Playful)
                grow += .10 * Math.Sin(Math.PI * u) * u;
            double width = destination.Width, height = destination.Height;
            double startScale = 76 / Math.Max(width, height);
            double scale = startScale + (1 - startScale) * grow;
            double x = start.X + (destination.X + width / 2 - start.X) * travel;
            double y = start.Y + (destination.Y + height / 2 - start.Y) * travel;
            y -= (Playful ? 42 : Flow ? 24 : 10) * 4 * travel * (1 - travel);
            transform.Matrix =
                new Matrix(scale, 0, 0, scale, x - origin.X - width * scale / 2, y - origin.Y - height * scale / 2);
            clip.RadiusX = clip.RadiusY = (1 - grow) * (1 - grow) * Math.Min(width, height) / 2;
            image.Opacity = Math.Min(1, t / .12);
            if (t >= .90)
            {
                if (!landed)
                {
                    Cloak(0);
                    landed = true;
                }
                image.Opacity = Clamp((1 - t) / .10, 0, 1);
            }
        }
#if !DISTRIBUTE
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        public void Verify(string dir, Point ball)
        {
            int hidden;
            Check(DwmGetWindowAttribute(hwnd, DwmCloaked, out hidden, 4) == 0 && hidden != 0, "native frame hidden");
            Check(destination.Width > 500 && destination.Height > 350, "calendar measured");
            var center = new Point(destination.Width / 2, destination.Height / 2);
            Point initial = transform.Transform(center);
            Check((new Point(initial.X + origin.X, initial.Y + origin.Y) - ball).Length < 1,
                  "launch from visible ball");
            double first = transform.Matrix.M11;
            Pump(135);
            Check(transform.Matrix.M11 > first && transform.Matrix.M11 < 1, "in-flight scale");
            if (Flow)
                Snap((FrameworkElement)overlay.Content, System.IO.Path.Combine(dir, "flight.png"));
            Pump(duration + 100);
            Check(flight == null && target.IsVisible && !overlay.IsVisible, "native handoff");
            Check(Math.Abs(transform.Matrix.M11 - 1) < .01, "landing scale");
            Check((new Point(transform.Matrix.OffsetX + origin.X, transform.Matrix.OffsetY + origin.Y) -
                   destination.TopLeft)
                          .Length < 1,
                  "landing position");
            Check(DwmGetWindowAttribute(hwnd, DwmCloaked, out hidden, 4) == 0 && hidden == 0, "native style restored");
        }
#endif
        public void Finish()
        {
            if (flight != this)
                return;
            flight = null;
            clock.Stop();
            CompositionTarget.Rendering -= Frame;
            target.Closing -= Closing;
            target.PreviewMouseDown -= Interrupt;
            target.PreviewKeyDown -= InterruptKey;
            target.LocationChanged -= Moved;

            Cloak(0);
            if (overlay != null)
                overlay.Close();
        }
    }
}