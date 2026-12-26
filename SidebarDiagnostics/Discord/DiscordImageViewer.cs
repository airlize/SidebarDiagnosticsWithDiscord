using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SidebarDiagnostics.Discord
{
    /// <summary>画像の拡大表示。外側のクリック、閉じるボタン、Escで閉じる。ホイールで拡大縮小。</summary>
    internal sealed class DiscordImageViewer : Window
    {
        private const double MIN_ZOOM = 0.25, MAX_ZOOM = 8;
        private const double SCREEN_RATIO = 0.6;

        private static DiscordImageViewer _current;

        private readonly Image _image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(16, 56, 16, 16), Cursor = Cursors.Hand };
        private readonly TextBlock _message = new TextBlock { Text = "読み込み中…", Foreground = Brushes.White, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        private readonly ScaleTransform _scale = new ScaleTransform(1, 1);
        private readonly TranslateTransform _move = new TranslateTransform();
        private Point? _drag;

        public static void Open(Window owner, DiscordImage source)
        {
            _current?.Close();
            _current = new DiscordImageViewer(owner, source);
            _current.Show();
            _current.Activate();
        }

        private DiscordImageViewer(Window owner, DiscordImage source)
        {
            Title = "画像プレビュー";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            // 周りは透明にする（透明度を1にしておくと、外側のクリックを受け取れる）
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            Topmost = true;
            ShowInTaskbar = false;

            // サイドバーがある画面に表示する
            if (owner != null)
            {
                Left = owner.Left;
                Top = owner.Top;
            }

            TransformGroup _transform = new TransformGroup();
            _transform.Children.Add(_scale);
            _transform.Children.Add(_move);
            _image.RenderTransform = _transform;
            _image.RenderTransformOrigin = new Point(0.5, 0.5);

            StackPanel _tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
            _tools.Children.Add(Tool("−", () => Zoom(_scale.ScaleX / 1.25, new Point())));
            _tools.Children.Add(Tool("＋", () => Zoom(_scale.ScaleX * 1.25, new Point())));
            _tools.Children.Add(Tool("全体表示", Fit));
            _tools.Children.Add(Tool("✕ 閉じる", Close));

            Grid _root = new Grid { Background = Brushes.Transparent, ClipToBounds = true };
            _root.Children.Add(_image);
            _root.Children.Add(_message);
            _root.Children.Add(_tools);
            // 画面の約60%の枠を中央に置く
            Border _card = new Border
            {
                Child = _root,
                Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x1E, 0x1E, 0x1E)),
                CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid _screen = new Grid { Background = Brushes.Transparent };
            _screen.Children.Add(_card);
            _screen.SizeChanged += (s, e) =>
            {
                _card.Width = e.NewSize.Width * SCREEN_RATIO;
                _card.Height = e.NewSize.Height * SCREEN_RATIO;
                Fit();
            };
            _screen.MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource == _screen) Close();
            };
            Content = _screen;

            // 別の画面や別のアプリをクリックした場合も閉じる
            bool _closing = false;
            Closing += (s, e) => _closing = true;
            Deactivated += (s, e) => { if (!_closing) Close(); };

            _root.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;

                if (e.OriginalSource != _image)
                {
                    Close();
                }
                else if (e.ClickCount == 2)
                {
                    if (_scale.ScaleX == 1) Zoom(2, FromCenter(e));
                    else Fit();
                }
                else
                {
                    _drag = e.GetPosition(this);
                    _image.CaptureMouse();
                }
            };
            _image.MouseMove += (s, e) =>
            {
                if (_drag == null) return;

                Point _now = e.GetPosition(this);
                _move.X += _now.X - _drag.Value.X;
                _move.Y += _now.Y - _drag.Value.Y;
                _drag = _now;
            };
            _image.MouseLeftButtonUp += (s, e) =>
            {
                _drag = null;
                _image.ReleaseMouseCapture();
            };
            _root.MouseWheel += (s, e) => Zoom(_scale.ScaleX * (e.Delta > 0 ? 1.2 : 1 / 1.2), FromCenter(e));
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Loaded += (s, e) => WindowState = WindowState.Maximized;
            Closed += (s, e) =>
            {
                _image.Source = null;
                if (_current == this) _current = null;
            };

            Load(source);
        }

        // 拡大表示の画像はキャッシュに残さず、閉じたら解放する
        private void Load(DiscordImage source)
        {
            try
            {
                BitmapImage _bitmap = new BitmapImage();
                _bitmap.BeginInit();
                _bitmap.UriSource = new Uri(source.Url);
                if (source.Width > 3840) _bitmap.DecodePixelWidth = 3840;
                _bitmap.CacheOption = BitmapCacheOption.OnLoad;
                _bitmap.EndInit();

                if (_bitmap.IsDownloading)
                {
                    _bitmap.DownloadCompleted += (s, e) => _message.Visibility = Visibility.Collapsed;
                    _bitmap.DownloadFailed += (s, e) => _message.Text = "画像を読み込めませんでした";
                    _bitmap.DecodeFailed += (s, e) => _message.Text = "画像を読み込めませんでした";
                }
                else
                {
                    _message.Visibility = Visibility.Collapsed;
                }

                _image.Source = _bitmap;
            }
            catch (Exception)
            {
                _message.Text = "画像を読み込めませんでした";
            }
        }

        private Point FromCenter(MouseEventArgs e)
        {
            FrameworkElement _root = (FrameworkElement)_image.Parent;
            Point _point = e.GetPosition(_root);
            return new Point(_point.X - _root.ActualWidth / 2, _point.Y - _root.ActualHeight / 2);
        }

        // 指定した位置を動かさずに拡大・縮小する
        private void Zoom(double value, Point at)
        {
            double _new = Math.Max(MIN_ZOOM, Math.Min(MAX_ZOOM, value));
            double _ratio = _new / _scale.ScaleX;

            _move.X = at.X - (at.X - _move.X) * _ratio;
            _move.Y = at.Y - (at.Y - _move.Y) * _ratio;
            _scale.ScaleX = _scale.ScaleY = _new;
        }

        private void Fit()
        {
            _scale.ScaleX = _scale.ScaleY = 1;
            _move.X = _move.Y = 0;
        }

        private static Button Tool(string label, Action action)
        {
            Button _button = new Button { Content = label, MinWidth = 40, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(4, 0, 0, 0) };
            _button.Click += (s, e) => action();
            return _button;
        }
    }
}
