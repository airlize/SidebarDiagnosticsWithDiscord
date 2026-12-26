using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SidebarDiagnostics.Discord
{
    /// <summary>プロフィール画像に重ねるミュート表示。</summary>
    internal static class DiscordStatusIcons
    {
        // Google Material Icons の mic_off と headset_off（Apache License 2.0）。24×24の座標
        private const string MIC = "F1 M19,11 L17.3,11 C17.3,11.74 17.14,12.43 16.87,13.05 L18.1,14.28 C18.66,13.3 19,12.19 19,11 Z M14.98,11.17 C14.98,11.11 15,11.06 15,11 L15,5 C15,3.34 13.66,2 12,2 C10.34,2 9,3.34 9,5 L9,5.18 L14.98,11.17 Z M4.27,3 L3,4.27 L9.01,10.28 L9.01,11 C9.01,12.66 10.34,14 12,14 C12.22,14 12.44,13.97 12.65,13.92 L14.31,15.58 C13.6,15.91 12.81,16.1 12,16.1 C9.24,16.1 6.7,14 6.7,11 L5,11 C5,14.41 7.72,17.23 11,17.72 L11,21 L13,21 L13,17.72 C13.91,17.59 14.77,17.27 15.54,16.82 L19.73,21 L21,19.73 L4.27,3 Z";
        private const string PHONE = "F1 M12,4 C15.87,4 19,7.13 19,11 L19,13 L16.08,13 L21,17.92 L21,11 C21,6.03 16.97,2 12,2 C10.05,2 8.24,2.62 6.77,3.68 L8.21,5.12 C9.3,4.41 10.6,4 12,4 Z M2.27,1.72 L1,3 L4.33,6.32 C3.49,7.68 3,9.29 3,11 L3,18 C3,19.66 4.34,21 6,21 L9,21 L9,13 L5,13 L5,11 C5,9.83 5.29,8.74 5.79,7.78 L15,17 L15,21 L18,21 C18.3,21 18.59,20.94 18.86,20.86 L21,23 L22.27,21.73 L2.27,1.72 Z";

        private const double SPREAD = 2.4; // ぼかしの広がり
        private const int LAYERS = 10;

        // 一度作った画像はサイズごとに使い回す
        private static readonly Dictionary<string, ImageSource> _icons = new Dictionary<string, ImageSource>();
        private static readonly Brush SHADE = Frozen(Color.FromArgb(0x4D, 0, 0, 0)); // 黒30%

        /// <summary>状態に応じて画像の上に重ねる。どちらもOFFなら画像をそのまま返す。</summary>
        public static FrameworkElement Apply(FrameworkElement avatar, double size, bool muted, bool deafened, double shadow)
        {
            if (!muted && !deafened) return avatar;

            Grid _grid = new Grid { Width = size, Height = size };
            _grid.Children.Add(avatar);

            // 両方のときだけ画像全体を暗くする。アイコンは後から追加して手前に置く
            if (muted && deafened) _grid.Children.Add(new Ellipse { Fill = SHADE });

            // 影は24×24の座標の外にはみ出すため、その分だけ画像を広げて本体の大きさを保つ
            double _icon = size * 0.7;
            double _offset = shadow * 24 / _icon;
            double _margin = _offset * (SPREAD + 1);
            double _total = _icon * (24 + _margin * 2) / 24;

            _grid.Children.Add(new Image
            {
                Source = Get(deafened ? PHONE : MIC, _offset),
                Width = _total,
                Height = _total,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            return _grid;
        }

        private static ImageSource Get(string path, double offset)
        {
            string _key = offset + (path == MIC ? "mic" : "phone");
            ImageSource _image;

            if (!_icons.TryGetValue(_key, out _image))
            {
                _icons[_key] = _image = Draw(path, offset);
            }

            return _image;
        }

        private static ImageSource Draw(string path, double offset)
        {
            // ぼかしが広がる分を含めた余白（アイコンが中央に来るよう上下左右そろえる）
            double _margin = offset * (SPREAD + 1);

            DrawingGroup _group = new DrawingGroup();
            _group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(-_margin, -_margin, 24 + _margin * 2, 24 + _margin * 2))));

            Geometry _shape = Geometry.Parse(path);

            // 影：少し下にずらし、幅の違う薄い層を重ねてぼかす（濃さ40%）。
            // 画像は一度作って使い回すので、表示中の負荷は増えない
            DrawingGroup _shadow = new DrawingGroup { Transform = new TranslateTransform(0, offset) };
            Brush _soft = Frozen(Color.FromArgb(7, 0, 0, 0));

            for (int i = 1; i <= LAYERS; i++)
            {
                _shadow.Children.Add(new GeometryDrawing(null, Round(_soft, offset * 2 * SPREAD * i / LAYERS), _shape));
            }

            _shadow.Children.Add(new GeometryDrawing(Frozen(Color.FromArgb(12, 0, 0, 0)), null, _shape));
            _group.Children.Add(_shadow);
            _group.Children.Add(new GeometryDrawing(Brushes.White, null, _shape));

            DrawingImage _image = new DrawingImage(_group);
            _image.Freeze();
            return _image;
        }

        private static Pen Round(Brush brush, double thickness)
        {
            return new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }

        private static Brush Frozen(Color color)
        {
            SolidColorBrush _brush = new SolidColorBrush(color);
            _brush.Freeze();
            return _brush;
        }
    }
}
