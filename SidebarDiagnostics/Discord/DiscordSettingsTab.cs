using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SidebarDiagnostics.Discord
{
    /// <summary>設定画面の「Discord」タブ。変更はその場で反映して保存する。</summary>
    internal static class DiscordSettingsTab
    {
        private static DiscordService Service { get { return DiscordService.Instance; } }
        private static DiscordConfig Config { get { return DiscordService.Instance.Config; } }

        public static void AddTo(Window window)
        {
            TabControl _tabs = (window.Content as Panel)?.Children.OfType<TabControl>().FirstOrDefault();

            if (_tabs == null) return;

            TabItem _tab = new TabItem { Header = "Discord" };
            Build(_tab);
            _tabs.Items.Add(_tab);
            window.Width = Math.Max(window.Width, 500);
        }

        private static void Build(TabItem tab)
        {
            StackPanel _root = new StackPanel();

            _root.Children.Add(new TextBlock { Text = "この画面の変更はすぐに反映されます", Opacity = 0.7 });
            _root.Children.Add(Check("Discord連携", c => c.Enabled, (c, v) => c.Enabled = v));
            _root.Children.Add(Check("通話参加者を表示", c => c.ShowVoice, (c, v) => c.ShowVoice = v));
            _root.Children.Add(Check("SERVER CHATを表示", c => c.ShowChat, (c, v) => c.ShowChat = v));
            _root.Children.Add(Check("サーバー名を表示（通話）", c => c.VoiceServer, (c, v) => c.VoiceServer = v));
            _root.Children.Add(Check("通知を表示", c => c.Notifications, (c, v) => c.Notifications = v));
            _root.Children.Add(Check("アニメーション", c => c.Animations, (c, v) => c.Animations = v));
            _root.Children.Add(Named("アニメーション速度", new[] { "低速", "標準", "高速" }, c => c.AnimationSpeed, (c, v) => c.AnimationSpeed = v));

            StackPanel _detail = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };

            _detail.Children.Add(Heading("全体"));
            _detail.Children.Add(Check("Discordセクションを表示", c => c.ShowSection, (c, v) => c.ShowSection = v));
            _detail.Children.Add(Check("「DISCORD」タイトル", c => c.ShowTitle, (c, v) => c.ShowTitle = v));

            _detail.Children.Add(Heading("通話参加者"));
            _detail.Children.Add(Check("セクションタイトル", c => c.VoiceTitle, (c, v) => c.VoiceTitle = v));
            _detail.Children.Add(Check("ボイスチャンネル名", c => c.VoiceChannel, (c, v) => c.VoiceChannel = v));
            _detail.Children.Add(Check("参加人数", c => c.VoiceCount, (c, v) => c.VoiceCount = v));
            _detail.Children.Add(Check("プロフィールアイコン", c => c.VoiceAvatar, (c, v) => c.VoiceAvatar = v));
            _detail.Children.Add(Check("ユーザー名", c => c.VoiceName, (c, v) => c.VoiceName = v));
            _detail.Children.Add(Check("発話状態", c => c.VoiceSpeaking, (c, v) => c.VoiceSpeaking = v));
            _detail.Children.Add(Check("ミュート", c => c.VoiceMute, (c, v) => c.VoiceMute = v));
            _detail.Children.Add(Check("スピーカーミュート", c => c.VoiceDeaf, (c, v) => c.VoiceDeaf = v));
            _detail.Children.Add(Check("補足テキスト", c => c.VoiceHint, (c, v) => c.VoiceHint = v));
            _detail.Children.Add(Check("アイコンを横並びにする", c => c.HorizontalMembers, (c, v) => c.HorizontalMembers = v));

            _detail.Children.Add(Heading("SERVER CHAT"));
            _detail.Children.Add(Check("タイトル「SERVER CHAT」", c => c.ChatTitle, (c, v) => c.ChatTitle = v));
            _detail.Children.Add(Check("サーバー名", c => c.ChatServer, (c, v) => c.ChatServer = v));
            _detail.Children.Add(Check("チャンネル名", c => c.ChatChannelName, (c, v) => c.ChatChannelName = v));
            _detail.Children.Add(Check("プロフィールアイコン", c => c.ChatAvatar, (c, v) => c.ChatAvatar = v));
            _detail.Children.Add(Check("ユーザー名", c => c.ChatName, (c, v) => c.ChatName = v));
            _detail.Children.Add(Check("メッセージ本文", c => c.ChatBody, (c, v) => c.ChatBody = v));
            _detail.Children.Add(Check("投稿日時", c => c.ChatTime, (c, v) => c.ChatTime = v));
            _detail.Children.Add(Check("画像プレビュー", c => c.ChatImage, (c, v) => c.ChatImage = v));
            _detail.Children.Add(Check("補足テキスト", c => c.ChatHint, (c, v) => c.ChatHint = v));

            ComboBox _channels = new ComboBox { ItemsSource = Service.TextChannels.ToList(), DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = Service.ChatId };
            _channels.SelectionChanged += async (s, e) =>
            {
                string _id = _channels.SelectedValue as string;
                if (_id != null) await Service.SelectChat(_id);
            };
            _detail.Children.Add(Labeled("表示チャンネル", _channels));
            _detail.Children.Add(Choice("表示件数", new[] { 10, 20, 30, 50, 100 }, c => c.ChatCount, (c, v) => c.ChatCount = v));

            _detail.Children.Add(Heading("通知"));
            _detail.Children.Add(Check("入室通知", c => c.NotifyJoin, (c, v) => c.NotifyJoin = v));
            _detail.Children.Add(Check("退出通知", c => c.NotifyLeave, (c, v) => c.NotifyLeave = v));
            _detail.Children.Add(Check("新着メッセージ通知", c => c.NotifyMessage, (c, v) => c.NotifyMessage = v));
            _detail.Children.Add(Check("通知タイトル", c => c.NotifyTitle, (c, v) => c.NotifyTitle = v));
            _detail.Children.Add(Check("通知の補足テキスト", c => c.NotifyDetail, (c, v) => c.NotifyDetail = v));
            _detail.Children.Add(Choice("通知の表示秒数", new[] { 3, 5, 10, 20 }, c => c.NotifySeconds, (c, v) => c.NotifySeconds = v));

            _detail.Children.Add(Heading("アニメーション"));
            _detail.Children.Add(Named("スタイル", new[] { "標準", "シンプル" }, c => c.SimpleStyle ? 1 : 0, (c, v) => c.SimpleStyle = v == 1));
            _detail.Children.Add(Choice("時間（ミリ秒）", new[] { 150, 250, 400, 600 }, c => c.AnimationMs, (c, v) => c.AnimationMs = v));
            _detail.Children.Add(Check("発話中の強調アニメーション", c => c.SpeakingPulse, (c, v) => c.SpeakingPulse = v));

            _detail.Children.Add(Heading("レイアウト"));
            _detail.Children.Add(Check("CPUなどの表示より上に置く", c => c.AboveMonitors, (c, v) => c.AboveMonitors = v));
            _detail.Children.Add(Check("チャットを通話より上に置く", c => c.ChatFirst, (c, v) => c.ChatFirst = v));
            _detail.Children.Add(Choice("アイコンサイズ", new[] { 16, 20, 24, 32, 40 }, c => c.IconSize, (c, v) => c.IconSize = v));
            _detail.Children.Add(Choice("チャットの高さ", new[] { 160, 240, 320, 480, 640 }, c => c.ChatHeight, (c, v) => c.ChatHeight = v));
            _detail.Children.Add(Choice("上下の余白", new[] { 0, 4, 8, 16, 24 }, c => c.Spacing, (c, v) => c.Spacing = v));

            _root.Children.Add(new Expander { Header = "詳細設定", Content = _detail, Margin = new Thickness(0, 10, 0, 0) });

            WrapPanel _buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            _buttons.Children.Add(Button("接続設定…", () => new DiscordPanel().OpenSetup()));
            _buttons.Children.Add(Button("初期設定に戻す", () =>
            {
                if (MessageBox.Show("Discordの表示設定を初期状態に戻しますか？", "Discord", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

                Service.ResetSettings();
                Build(tab);
            }));
            _root.Children.Add(_buttons);

            tab.Content = new ScrollViewer { Content = _root, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static CheckBox Check(string label, Func<DiscordConfig, bool> get, Action<DiscordConfig, bool> set)
        {
            CheckBox _box = new CheckBox { Content = label, IsChecked = get(Config), Margin = new Thickness(0, 6, 0, 0) };
            _box.Click += (s, e) =>
            {
                set(Config, _box.IsChecked == true);
                Service.ApplySettings();
            };
            return _box;
        }

        private static FrameworkElement Choice(string label, int[] values, Func<DiscordConfig, int> get, Action<DiscordConfig, int> set)
        {
            ComboBox _box = new ComboBox { ItemsSource = values, SelectedItem = get(Config) };
            _box.SelectionChanged += (s, e) =>
            {
                if (_box.SelectedItem is int)
                {
                    set(Config, (int)_box.SelectedItem);
                    Service.ApplySettings();
                }
            };
            return Labeled(label, _box);
        }

        private static FrameworkElement Named(string label, string[] names, Func<DiscordConfig, int> get, Action<DiscordConfig, int> set)
        {
            ComboBox _box = new ComboBox { ItemsSource = names, SelectedIndex = get(Config) };
            _box.SelectionChanged += (s, e) =>
            {
                set(Config, _box.SelectedIndex);
                Service.ApplySettings();
            };
            return Labeled(label, _box);
        }

        private static FrameworkElement Labeled(string label, FrameworkElement control)
        {
            DockPanel _row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            _row.Children.Add(new TextBlock { Text = label, Width = 130, VerticalAlignment = VerticalAlignment.Center });
            _row.Children.Add(control);
            return _row;
        }

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 0) };
        }

        private static Button Button(string label, Action action)
        {
            Button _button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 0) };
            _button.Click += (s, e) => action();
            return _button;
        }
    }
}
