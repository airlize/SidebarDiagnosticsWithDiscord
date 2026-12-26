using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SidebarDiagnostics.Discord
{
    /// <summary>アニメーションの長さと種類を設定に合わせる。OFFのときは即時に切り替える。</summary>
    internal static class DiscordAnimator
    {
        private static DiscordConfig Config { get { return DiscordService.Instance.Config; } }

        // 0:低速 1:標準 2:高速
        private static TimeSpan Length
        {
            get
            {
                double _scale = Config.AnimationSpeed == 0 ? 1.7 : Config.AnimationSpeed == 2 ? 0.6 : 1;
                return TimeSpan.FromMilliseconds(Math.Max(50, Config.AnimationMs) * _scale);
            }
        }

        private static DoubleAnimation Create(double from, double to)
        {
            DoubleAnimation _animation = new DoubleAnimation(from, to, new Duration(Length)) { EasingFunction = new CubicEase() };
            Timeline.SetDesiredFrameRate(_animation, 30);
            return _animation;
        }

        private static bool Enabled(UIElement element)
        {
            return Config.Animations && element.IsVisible;
        }

        /// <summary>フェードイン。標準スタイルでは横から少しずらして表示する。</summary>
        public static void Appear(FrameworkElement element, bool enabled, double offsetX = -12)
        {
            if (!Config.Animations || !enabled) return;

            element.BeginAnimation(UIElement.OpacityProperty, Create(0, 1));

            if (!Config.SimpleStyle)
            {
                TranslateTransform _move = new TranslateTransform();
                element.RenderTransform = _move;
                _move.BeginAnimation(TranslateTransform.XProperty, Create(offsetX, 0));
            }
        }

        public static void Disappear(UIElement element, bool enabled, Action done)
        {
            if (!enabled || !Enabled(element))
            {
                done();
                return;
            }

            DoubleAnimation _fade = Create(1, 0);
            _fade.Completed += (s, e) => done();
            element.BeginAnimation(UIElement.OpacityProperty, _fade);
        }

        /// <summary>セクションの展開と折りたたみ。</summary>
        public static void Expand(FrameworkElement element, bool open)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.LayoutTransform = Transform.Identity;

            if (!Config.Animations || !Config.AnimExpand)
            {
                element.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            element.Visibility = Visibility.Visible;

            DoubleAnimation _fade = Create(open ? 0 : 1, open ? 1 : 0);

            if (!open)
            {
                _fade.Completed += (s, e) =>
                {
                    bool _stillClosed = element.Tag as string != "open";

                    if (_stillClosed) element.Visibility = Visibility.Collapsed;

                    element.BeginAnimation(UIElement.OpacityProperty, null);
                    element.LayoutTransform = Transform.Identity;
                };
            }

            if (!Config.SimpleStyle)
            {
                ScaleTransform _scale = new ScaleTransform(1, 1);
                element.LayoutTransform = _scale;
                _scale.BeginAnimation(ScaleTransform.ScaleYProperty, Create(open ? 0 : 1, open ? 1 : 0));
            }

            element.BeginAnimation(UIElement.OpacityProperty, _fade);
        }

        /// <summary>発話中の枠を点滅させる。画像ではなく枠の色だけを動かす。</summary>
        public static Brush Speaking(Color color)
        {
            SolidColorBrush _brush = new SolidColorBrush(color);

            if (Config.Animations && Config.SpeakingPulse)
            {
                DoubleAnimation _pulse = Create(1, 0.35);
                _pulse.AutoReverse = true;
                _pulse.RepeatBehavior = RepeatBehavior.Forever;
                _brush.BeginAnimation(Brush.OpacityProperty, _pulse);
            }

            return _brush;
        }
    }
}
