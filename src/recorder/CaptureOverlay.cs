using System;
using SD = System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MMRecorder
{
    /// <summary>
    /// 全屏截图选区层：鼠标按住拖一个矩形，松开就截那一块。
    /// 覆盖整个虚拟屏幕，半透明变暗，选中区域用亮边框标出。
    /// </summary>
    public class CaptureOverlayWindow : Window
    {
        private readonly Canvas _canvas;
        private readonly Border _frame;
        private readonly TextBlock _sizeText;

        private System.Windows.Point _start;
        private bool _dragging;
        private bool _done;

        /// <summary>选中的屏幕区域（像素坐标）；取消时为 null。</summary>
        public SD.Rectangle? PickedPixels { get; private set; }

        /// <summary>选择完成或取消时触发。</summary>
        public event Action<bool> Finished;

        public CaptureOverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(90, 10, 10, 20));
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Cursor = Cursors.Cross;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            _canvas = new Canvas();
            Content = _canvas;

            _frame = new Border();
            _frame.BorderBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6));
            _frame.BorderThickness = new Thickness(2);
            _frame.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _frame.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_frame);

            _sizeText = new TextBlock();
            _sizeText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            _sizeText.Background = new SolidColorBrush(Color.FromArgb(200, 30, 23, 51));
            _sizeText.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            _sizeText.FontSize = 12;
            _sizeText.Padding = new Thickness(6, 2, 6, 2);
            _sizeText.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_sizeText);

            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            KeyDown += OnKey;
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Finish(false);
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (_done) return;
            _start = e.GetPosition(this);
            _dragging = true;
            _frame.Visibility = Visibility.Visible;
            _sizeText.Visibility = Visibility.Visible;
            UpdateFrame(_start);
            CaptureMouse();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging || _done) return;
            UpdateFrame(e.GetPosition(this));
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging || _done) return;
            _dragging = false;
            ReleaseMouseCapture();

            System.Windows.Point end = e.GetPosition(this);
            double x = Math.Min(_start.X, end.X), y = Math.Min(_start.Y, end.Y);
            double w = Math.Abs(end.X - _start.X), h = Math.Abs(end.Y - _start.Y);
            if (w < 4 || h < 4) { Finish(false); return; }

            // DIP -> 屏幕像素
            double scale = 1.0;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) scale = src.CompositionTarget.TransformToDevice.M11;
            }
            catch { }

            int px = (int)Math.Round(SystemParameters.VirtualScreenLeft + x * scale);
            int py = (int)Math.Round(SystemParameters.VirtualScreenTop + y * scale);
            int pw = (int)Math.Round(w * scale);
            int ph = (int)Math.Round(h * scale);
            PickedPixels = new SD.Rectangle(px, py, Math.Max(1, pw), Math.Max(1, ph));
            Finish(true);
        }

        private void UpdateFrame(System.Windows.Point cur)
        {
            double x = Math.Min(_start.X, cur.X), y = Math.Min(_start.Y, cur.Y);
            double w = Math.Abs(cur.X - _start.X), h = Math.Abs(cur.Y - _start.Y);

            Canvas.SetLeft(_frame, x);
            Canvas.SetTop(_frame, y);
            _frame.Width = w;
            _frame.Height = h;

            _sizeText.Text = ((int)w) + " x " + ((int)h);
            Canvas.SetLeft(_sizeText, x);
            Canvas.SetTop(_sizeText, Math.Max(0, y - 22));
        }

        private void Finish(bool ok)
        {
            if (_done) return;
            _done = true;
            try { Close(); } catch { }
            var cb = Finished;
            if (cb != null) cb(ok);
        }
    }
}
