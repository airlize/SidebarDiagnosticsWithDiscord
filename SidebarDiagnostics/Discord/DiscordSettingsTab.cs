using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SidebarDiagnostics.Discord
{
    /// <summary>設定画面の「Discord」タブ。左のメニューで分類を選ぶ。変更はその場で反映して保存する。</summary>
    internal static class DiscordSettingsTab
    {
        private const double TAB_WIDTH = 680, NORMAL_WIDTH = 500;

        private static readonly Brush ACCENT = new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xA8));
        private static readonly Brush SIDE = new SolidColorBrush(Color.FromRgb(0xEC, 0xF0, 0xF1));
        private static readonly Brush LINE = new SolidColorBrush(Color.FromRgb(0xDF, 0xE4, 0xE6));
        private static readonly Brush TEXT = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22));

        private static DiscordService Service { get { return DiscordService.Instance; } }
        private static DiscordConfig Config { get { return DiscordService.Instance.Config; } }

        public static void AddTo(Window window)
        {
            TabControl _tabs = (window.Content as Panel)?.Children.OfType<TabControl>().FirstOrDefault();

            if (_tabs == null) return;

            TabItem _tab = new TabItem { Header = "Discord" };
            Build(_tab, 0);
            _tabs.Items.Add(_tab);

            window.Width = Math.Max(window.Width, NORMAL_WIDTH);

            // Discordタブを開いている間だけ横に広げる
            _tabs.SelectionChanged += (s, e) =>
            {
                if (e.Source == _tabs) window.Width = _tabs.SelectedItem == _tab ? TAB_WIDTH : NORMAL_WIDTH;
            };
        }

        private static void Build(TabItem tab, int selected)
        {
            KeyValuePair<string, Action<Panel>>[] _pages =
            {
                new KeyValuePair<string, Action<Panel>>("基本", Basic),
                new KeyValuePair<string, Action<Panel>>("通話", Voice),
                new KeyValuePair<string, Action<Panel>>("チャット", Chat),
                new KeyValuePair<string, Action<Panel>>("通知", Notify),
                new KeyValuePair<string, Action<Panel>>("動き", Motion)
            };

            DockPanel _root = new DockPanel { Height = 500 };

            // 一番上：どの分類を開いていても操作できる
            StackPanel _top = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            _top.Children.Add(Check("Discordセクションを表示", c => c.ShowSection, (c, v) => c.ShowSection = v));
            _top.Children.Add(Check("Discord連携", c => c.Enabled, (c, v) => c.Enabled = v));
            Dock(_root, new Border { Child = _top, BorderBrush = LINE, BorderThickness = new Thickness(0, 0, 0, 1) }, System.Windows.Controls.Dock.Top);

            // 下に固定するボタン
            DockPanel _footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            _footer.Children.Add(Command("接続設定…", () => new DiscordPanel().OpenSetup()));
            _footer.Children.Add(Command("初期設定に戻す", () =>
            {
                if (MessageBox.Show("Discordの表示設定を初期状態に戻しますか？", "Discord", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

                int _current = selected;
                Service.ResetSettings();
                Build(tab, _current);
            }));
            _footer.Children.Add(new TextBlock { Text = "変更はすぐ反映", Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right });
            Dock(_root, _footer, System.Windows.Controls.Dock.Bottom);

            StackPanel _menu = new StackPanel();
            ScrollViewer _body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16, 0, 8, 0) };
            Dock(_root, new Border { Child = _menu, Width = 120, Background = SIDE, Padding = new Thickness(6) }, System.Windows.Controls.Dock.Left);
            _root.Children.Add(_body);

            List<Border> _items = new List<Border>();

            Action<int> _show = index =>
            {
                selected = index;

                for (int i = 0; i < _items.Count; i++)
                {
                    _items[i].Background = i == index ? ACCENT : Brushes.Transparent;
                    ((TextBlock)_items[i].Child).Foreground = i == index ? Brushes.White : TEXT;
                }

                StackPanel _page = new StackPanel();
                _page.Children.Add(new TextBlock { Text = _pages[index].Key, FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 4) });
                _pages[index].Value(_page);
                _body.Content = _page;
                _body.ScrollToTop();
            };

            for (int i = 0; i < _pages.Length; i++)
            {
                int _index = i;
                Border _item = new Border
                {
                    Child = new TextBlock { Text = _pages[i].Key, FontWeight = FontWeights.Bold },
                    Padding = new Thickness(10),
                    Margin = new Thickness(0, 0, 0, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Focusable = true
                };
                _item.MouseLeftButtonUp += (s, e) => _show(_index);
                _item.KeyDown += (s, e) =>
                {
                    if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Space) _show(_index);
                };
                _items.Add(_item);
                _menu.Children.Add(_item);
            }

            _show(selected);
            tab.Content = _root;
        }

        private static void Basic(Panel page)
        {
            Add(page, Sized("「DISCORD」見出し", c => c.ShowTitle, (c, v) => c.ShowTitle = v, c => c.TitleSize, (c, v) => c.TitleSize = v));
            Add(page, Heading("位置と余白"));
            Add(page, Check("CPUなどより上に置く", c => c.AboveMonitors, (c, v) => c.AboveMonitors = v));
            Add(page, Check("チャットを通話より上に置く", c => c.ChatFirst, (c, v) => c.ChatFirst = v));
            Add(page, Choice("上下の余白", new[] { 0, 4, 8, 16, 24 }, "px", c => c.Spacing, (c, v) => c.Spacing = (int)v));
        }

        private static void Voice(Panel page)
        {
            Add(page, Check("通話参加者を表示", c => c.ShowVoice, (c, v) => c.ShowVoice = v));
            Add(page, Heading("見出しと情報"));
            Add(page, Sized("「VOICE CHANNEL」見出し", c => c.VoiceTitle, (c, v) => c.VoiceTitle = v, c => c.VoiceTitleSize, (c, v) => c.VoiceTitleSize = v));
            Add(page, Check("サーバー名", c => c.VoiceServer, (c, v) => c.VoiceServer = v));
            Add(page, Check("ボイスチャンネル名", c => c.VoiceChannel, (c, v) => c.VoiceChannel = v));
            Add(page, Check("参加人数", c => c.VoiceCount, (c, v) => c.VoiceCount = v));
            Add(page, Heading("参加者"));
            Add(page, Check("プロフィールアイコン", c => c.VoiceAvatar, (c, v) => c.VoiceAvatar = v));
            Add(page, Check("ユーザー名", c => c.VoiceName, (c, v) => c.VoiceName = v));
            Add(page, Check("発話状態", c => c.VoiceSpeaking, (c, v) => c.VoiceSpeaking = v));
            Add(page, Check("マイクミュート", c => c.VoiceMute, (c, v) => c.VoiceMute = v));
            Add(page, Check("スピーカーミュート", c => c.VoiceDeaf, (c, v) => c.VoiceDeaf = v));
            Add(page, Check("アイコンを横並びにする", c => c.HorizontalMembers, (c, v) => c.HorizontalMembers = v));
            Add(page, Choice("アイコンサイズ", new[] { 16, 20, 24, 32, 40 }, "", c => c.IconSize, (c, v) => c.IconSize = (int)v));
            Add(page, Choice("ミュートの影", new[] { 0.5, 1, 1.5, 2 }, "px", c => c.IconShadow, (c, v) => c.IconShadow = v));
        }

        private static void Chat(Panel page)
        {
            Add(page, Check("SERVER CHATを表示", c => c.ShowChat, (c, v) => c.ShowChat = v));

            ComboBox _channels = new ComboBox { ItemsSource = Service.TextChannels.ToList(), DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = Service.ChatId, Width = 180 };
            _channels.SelectionChanged += async (s, e) =>
            {
                string _id = _channels.SelectedValue as string;
                if (_id != null) await Service.SelectChat(_id);
            };
            Add(page, Row("表示チャンネル", _channels));

            Add(page, Heading("文字（表示とサイズ）"));
            Add(page, Sized("「SERVER CHAT」見出し", c => c.ChatTitle, (c, v) => c.ChatTitle = v, c => c.ChatTitleSize, (c, v) => c.ChatTitleSize = v));
            Add(page, Sized("ユーザー名", c => c.ChatName, (c, v) => c.ChatName = v, c => c.NameSize, (c, v) => c.NameSize = v));
            Add(page, Sized("メッセージ本文", c => c.ChatBody, (c, v) => c.ChatBody = v, c => c.BodySize, (c, v) => c.BodySize = v));
            Add(page, Sized("投稿日時", c => c.ChatTime, (c, v) => c.ChatTime = v, c => c.TimeSize, (c, v) => c.TimeSize = v));

            Add(page, Heading("その他の表示"));
            Add(page, Check("サーバー名", c => c.ChatServer, (c, v) => c.ChatServer = v));
            Add(page, Check("チャンネル名", c => c.ChatChannelName, (c, v) => c.ChatChannelName = v));
            Add(page, Check("プロフィールアイコン", c => c.ChatAvatar, (c, v) => c.ChatAvatar = v));
            Add(page, Check("画像プレビュー", c => c.ChatImage, (c, v) => c.ChatImage = v));
            Add(page, Choice("表示件数", new[] { 10, 20, 30, 50, 100 }, "件", c => c.ChatCount, (c, v) => c.ChatCount = (int)v));
            Add(page, Choice("欄の高さ", new[] { 160, 240, 320, 480, 640 }, "px", c => c.ChatHeight, (c, v) => c.ChatHeight = (int)v));
        }

        private static void Notify(Panel page)
        {
            Add(page, Check("通知を表示", c => c.Notifications, (c, v) => c.Notifications = v));
            Add(page, Heading("通知する出来事"));
            Add(page, Check("入室", c => c.NotifyJoin, (c, v) => c.NotifyJoin = v));
            Add(page, Check("退出", c => c.NotifyLeave, (c, v) => c.NotifyLeave = v));
            Add(page, Check("新着メッセージ", c => c.NotifyMessage, (c, v) => c.NotifyMessage = v));
            Add(page, Heading("通知の中身"));
            Add(page, Check("タイトル", c => c.NotifyTitle, (c, v) => c.NotifyTitle = v));
            Add(page, Choice("表示する秒数", new[] { 3, 5, 10, 20 }, "秒", c => c.NotifySeconds, (c, v) => c.NotifySeconds = (int)v));
        }

        private static void Motion(Panel page)
        {
            Add(page, Check("アニメーション（全体）", c => c.Animations, (c, v) => c.Animations = v));
            Add(page, Named("速度", new[] { "低速", "標準", "高速" }, c => c.AnimationSpeed, (c, v) => c.AnimationSpeed = v));
            Add(page, Named("スタイル", new[] { "標準", "シンプル" }, c => c.SimpleStyle ? 1 : 0, (c, v) => c.SimpleStyle = v == 1));
            Add(page, Choice("時間", new[] { 150, 250, 400, 600 }, "ms", c => c.AnimationMs, (c, v) => c.AnimationMs = (int)v));
            Add(page, Heading("個別のON / OFF"));
            Add(page, Check("入室のフェードイン", c => c.AnimJoin, (c, v) => c.AnimJoin = v));
            Add(page, Check("退出のフェードアウト", c => c.AnimLeave, (c, v) => c.AnimLeave = v));
            Add(page, Check("発話中の点滅", c => c.SpeakingPulse, (c, v) => c.SpeakingPulse = v));
            Add(page, Check("新着メッセージの出現", c => c.AnimMessage, (c, v) => c.AnimMessage = v));
            Add(page, Check("通知が現れる", c => c.AnimToastIn, (c, v) => c.AnimToastIn = v));
            Add(page, Check("通知が消える", c => c.AnimToastOut, (c, v) => c.AnimToastOut = v));
            Add(page, Check("欄の展開と折りたたみ", c => c.AnimExpand, (c, v) => c.AnimExpand = v));
        }

        private static void Add(Panel page, FrameworkElement element)
        {
            page.Children.Add(element);
        }

        private static void Dock(DockPanel panel, UIElement element, System.Windows.Controls.Dock side)
        {
            DockPanel.SetDock(element, side);
            panel.Children.Add(element);
        }

        private static CheckBox Check(string label, Func<DiscordConfig, bool> get, Action<DiscordConfig, bool> set)
        {
            CheckBox _box = new CheckBox { Content = label, IsChecked = get(Config), Margin = new Thickness(0, 8, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _box.Click += (s, e) =>
            {
                set(Config, _box.IsChecked == true);
                Service.ApplySettings();
            };
            return _box;
        }

        // 表示ON/OFFと文字サイズ（10～24px、2px刻み）を1行にまとめる
        private static FrameworkElement Sized(string label, Func<DiscordConfig, bool> get, Action<DiscordConfig, bool> set, Func<DiscordConfig, int> getSize, Action<DiscordConfig, int> setSize)
        {
            TextBlock _value = new TextBlock { Text = DiscordConfig.FontSize(getSize(Config)) + "px", Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            Action<int> _step = delta =>
            {
                int _size = Math.Max(10, Math.Min(24, DiscordConfig.FontSize(getSize(Config)) + delta));
                setSize(Config, _size);
                _value.Text = _size + "px";
                Service.ApplySettings();
            };

            StackPanel _stepper = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            _stepper.Children.Add(Step("−", () => _step(-2)));
            _stepper.Children.Add(_value);
            _stepper.Children.Add(Step("＋", () => _step(2)));

            DockPanel _row = new DockPanel();
            Dock(_row, _stepper, System.Windows.Controls.Dock.Right);
            _row.Children.Add(Check(label, get, set));
            return _row;
        }

        private static FrameworkElement Choice(string label, int[] values, string unit, Func<DiscordConfig, double> get, Action<DiscordConfig, double> set)
        {
            return Choice(label, values.Select(v => (double)v).ToArray(), unit, get, set);
        }

        private static FrameworkElement Choice(string label, double[] values, string unit, Func<DiscordConfig, double> get, Action<DiscordConfig, double> set)
        {
            string[] _names = values.Select(v => v.ToString(CultureInfo.InvariantCulture) + unit).ToArray();
            ComboBox _box = new ComboBox { ItemsSource = _names, SelectedIndex = Array.IndexOf(values, get(Config)), Width = 120 };
            _box.SelectionChanged += (s, e) =>
            {
                if (_box.SelectedIndex < 0) return;

                set(Config, values[_box.SelectedIndex]);
                Service.ApplySettings();
            };
            return Row(label, _box);
        }

        private static FrameworkElement Named(string label, string[] names, Func<DiscordConfig, int> get, Action<DiscordConfig, int> set)
        {
            ComboBox _box = new ComboBox { ItemsSource = names, SelectedIndex = get(Config), Width = 120 };
            _box.SelectionChanged += (s, e) =>
            {
                set(Config, _box.SelectedIndex);
                Service.ApplySettings();
            };
            return Row(label, _box);
        }

        private static FrameworkElement Row(string label, FrameworkElement control)
        {
            DockPanel _row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            Dock(_row, control, System.Windows.Controls.Dock.Right);
            _row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            return _row;
        }

        private static FrameworkElement Heading(string text)
        {
            TextBlock _text = new TextBlock { Text = text, FontWeight = FontWeights.Bold, Opacity = 0.7 };
            return new Border { Child = _text, BorderBrush = LINE, BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(0, 0, 0, 4) };
        }

        private static Button Step(string label, Action action)
        {
            Button _button = new Button { Content = label, Width = 32, MinWidth = 32, Padding = new Thickness(0) };
            _button.Click += (s, e) => action();
            return _button;
        }

        private static Button Command(string label, Action action)
        {
            Button _button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Left };
            DockPanel.SetDock(_button, System.Windows.Controls.Dock.Left);
            _button.Click += (s, e) => action();
            return _button;
        }
    }
}
