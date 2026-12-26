using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SidebarDiagnostics.Discord
{
    /// <summary>サイドバーに表示するDiscordセクション。変化した部分だけを更新する。</summary>
    public sealed class DiscordPanel : StackPanel
    {
        private const int CACHE_LIMIT = 100;

        private static readonly Brush SPEAKING = Frozen(Color.FromRgb(0x3B, 0xD1, 0x6F));
        private static readonly Dictionary<string, BitmapImage> _images = new Dictionary<string, BitmapImage>();
        private static readonly Queue<string> _imageOrder = new Queue<string>();

        private readonly DiscordService _service = DiscordService.Instance;
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _title = new TextBlock { Text = "DISCORD", FontWeight = FontWeights.Bold, Cursor = System.Windows.Input.Cursors.Hand };
        private readonly TextBlock _voiceTitle = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly StackPanel _members = new StackPanel();
        private readonly TextBlock _chatTitle = new TextBlock { TextWrapping = TextWrapping.Wrap, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 8, 0, 4) };
        private readonly StackPanel _chat = new StackPanel();
        private readonly ScrollViewer _scroll = new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly Dictionary<string, Border> _rings = new Dictionary<string, Border>();

        public DiscordPanel()
        {
            Margin = new Thickness(0, 8, 0, 8);

            _scroll.Content = _chat;

            foreach (UIElement _child in new UIElement[] { _title, _status, _voiceTitle, _members, _chatTitle, _scroll })
            {
                Children.Add(_child);
            }

            _title.ToolTip = "クリックでメニュー";
            _title.MouseLeftButtonUp += (s, e) => OpenMenu(_title);
            _chatTitle.MouseLeftButtonUp += (s, e) => OpenChannelMenu();

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            OnUnloaded(sender, e);

            _service.StatusChanged += RenderStatus;
            _service.VoiceChanged += RenderVoice;
            _service.SpeakingChanged += RenderSpeaking;
            _service.ChatReset += RenderChat;
            _service.MessageChanged += RenderMessage;
            _service.MessageRemoved += RemoveMessage;
            Framework.Settings.Instance.PropertyChanged += OnSettingsChanged;

            _service.Start();
            RenderAll();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _service.StatusChanged -= RenderStatus;
            _service.VoiceChanged -= RenderVoice;
            _service.SpeakingChanged -= RenderSpeaking;
            _service.ChatReset -= RenderChat;
            _service.MessageChanged -= RenderMessage;
            _service.MessageRemoved -= RemoveMessage;
            Framework.Settings.Instance.PropertyChanged -= OnSettingsChanged;
        }

        private void OnSettingsChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "FontColor" || e.PropertyName == "FontSetting")
            {
                RenderAll();
            }
        }

        private void RenderAll()
        {
            Brush _color;

            try
            {
                _color = (Brush)new BrushConverter().ConvertFromString(Framework.Settings.Instance.FontColor);
            }
            catch (Exception)
            {
                _color = Brushes.White;
            }

            // 子要素に引き継がれる
            SetValue(System.Windows.Documents.TextElement.ForegroundProperty, _color);
            SetValue(System.Windows.Documents.TextElement.FontSizeProperty, (double)Framework.Settings.Instance.FontSetting.FontSize);

            RenderStatus();
            RenderVoice();
            RenderChat();
        }

        private void RenderStatus()
        {
            _status.Text = _service.Status;
            _status.Visibility = string.IsNullOrEmpty(_service.Status) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RenderVoice()
        {
            _members.Children.Clear();
            _rings.Clear();

            bool _joined = _service.VoiceId != null;

            _voiceTitle.Text = _joined
                ? string.Join("\n", new[] { _service.GuildName, "🔊 " + _service.VoiceName + " (" + _service.Members.Count + "人)" }.Where(t => t != null))
                : "通話に参加していません";

            foreach (Member _member in _service.Members.Values.OrderBy(m => m.Name))
            {
                Border _ring = new Border
                {
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(14),
                    BorderBrush = _member.Speaking ? SPEAKING : Brushes.Transparent,
                    Child = Avatar(_member.Id, _member.Avatar, 24),
                    Margin = new Thickness(0, 0, 6, 0)
                };

                _rings[_member.Id] = _ring;

                string _marks = (_member.Muted ? " 🔇" : "") + (_member.Deafened ? " 🎧×" : "");

                DockPanel _row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                _row.Children.Add(_ring);
                _row.Children.Add(new TextBlock { Text = _member.Name + _marks, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                _members.Children.Add(_row);
            }

            RenderChatTitle();
        }

        private void RenderSpeaking(Member member)
        {
            Border _ring;

            if (_rings.TryGetValue(member.Id, out _ring))
            {
                _ring.BorderBrush = member.Speaking ? SPEAKING : Brushes.Transparent;
            }
        }

        private void RenderChatTitle()
        {
            _chatTitle.Visibility = _service.GuildId == null ? Visibility.Collapsed : Visibility.Visible;
            _chatTitle.Text = "SERVER CHAT  " + (_service.ChatName == null ? "（チャンネルを選択 ▼）" : "#" + _service.ChatName + " ▼");
        }

        private void RenderChat()
        {
            RenderChatTitle();
            _chat.Children.Clear();

            foreach (ChatMessage _message in _service.Messages)
            {
                _chat.Children.Add(Row(_message));
            }

            _scroll.ScrollToEnd();
        }

        private void RenderMessage(ChatMessage message)
        {
            bool _atBottom = _scroll.VerticalOffset >= _scroll.ScrollableHeight - 4;
            FrameworkElement _old = Find(message.Id);

            if (_old != null)
            {
                int _index = _chat.Children.IndexOf(_old);
                _chat.Children.RemoveAt(_index);
                _chat.Children.Insert(_index, Row(message));
            }
            else
            {
                _chat.Children.Insert(Math.Min(_service.Messages.IndexOf(message), _chat.Children.Count), Row(message));
            }

            // 過去を読んでいる間は勝手にスクロールしない
            if (_atBottom) _scroll.ScrollToEnd();
        }

        private void RemoveMessage(string id)
        {
            FrameworkElement _row = Find(id);

            if (_row != null) _chat.Children.Remove(_row);
        }

        private FrameworkElement Find(string id)
        {
            return _chat.Children.OfType<FrameworkElement>().FirstOrDefault(c => (string)c.Tag == id);
        }

        private FrameworkElement Row(ChatMessage message)
        {
            DockPanel _row = new DockPanel { Tag = message.Id, Margin = new Thickness(0, 0, 4, 6) };

            Ellipse _avatar = Avatar(message.AuthorId, message.Avatar, 20);
            _avatar.VerticalAlignment = VerticalAlignment.Top;
            _avatar.Margin = new Thickness(0, 2, 6, 0);
            _row.Children.Add(_avatar);

            StackPanel _body = new StackPanel();
            DateTime _local = message.Time.LocalDateTime;
            string _when = _local.ToString(_local.Date == DateTime.Today ? "H:mm" : "M/d H:mm");

            _body.Children.Add(new TextBlock { Text = message.Author + "  " + _when, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

            if (!string.IsNullOrEmpty(message.Text))
            {
                _body.Children.Add(new TextBlock { Text = message.Text, TextWrapping = TextWrapping.Wrap });
            }

            BitmapImage _preview = message.ImageUrl == null ? null : Load(message.ImageUrl, 240);

            if (_preview != null)
            {
                _body.Children.Add(new Image { Source = _preview, MaxHeight = 100, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });
            }

            _row.Children.Add(_body);
            return _row;
        }

        private static Ellipse Avatar(string userId, string hash, double size)
        {
            ulong _id;
            ulong.TryParse(userId, out _id);

            string _url = hash == null
                ? "https://cdn.discordapp.com/embed/avatars/" + ((_id >> 22) % 6) + ".png"
                : "https://cdn.discordapp.com/avatars/" + userId + "/" + hash + ".png?size=64";

            BitmapImage _image = Load(_url, 64);
            Brush _fill = _image == null ? (Brush)Brushes.Gray : new ImageBrush(_image);

            return new Ellipse { Width = size, Height = size, Fill = _fill };
        }

        // Discordの配信元の画像だけを読み込み、件数に上限を設けて再利用する
        private static BitmapImage Load(string url, int width)
        {
            BitmapImage _image;

            if (_images.TryGetValue(url, out _image)) return _image;

            Uri _uri;

            if (!Uri.TryCreate(url, UriKind.Absolute, out _uri) || _uri.Scheme != "https" ||
                (_uri.Host != "cdn.discordapp.com" && _uri.Host != "media.discordapp.net"))
            {
                return null;
            }

            _image = new BitmapImage();
            _image.BeginInit();
            _image.UriSource = _uri;
            _image.DecodePixelWidth = width;
            _image.CacheOption = BitmapCacheOption.OnLoad;
            _image.EndInit();
            _image.DownloadFailed += (s, e) => _images.Remove(url);

            _images[url] = _image;
            _imageOrder.Enqueue(url);

            while (_imageOrder.Count > CACHE_LIMIT)
            {
                _images.Remove(_imageOrder.Dequeue());
            }

            return _image;
        }

        private void OpenMenu(UIElement target)
        {
            ContextMenu _menu = new ContextMenu { PlacementTarget = target };

            _menu.Items.Add(Item("接続設定…", ShowSetup));
            _menu.Items.Add(Item("再接続", _service.Restart));
            _menu.Items.Add(Item("ログアウト（保存した認証を削除）", () => _service.SetClientId(null)));
            _menu.IsOpen = true;
        }

        private void OpenChannelMenu()
        {
            ContextMenu _menu = new ContextMenu { PlacementTarget = _chatTitle, MaxHeight = 400 };

            foreach (KeyValuePair<string, string> _channel in _service.TextChannels)
            {
                string _id = _channel.Key;
                MenuItem _item = Item("#" + _channel.Value.Replace("_", "__"), async () => await _service.SelectChat(_id));
                _item.IsChecked = _id == _service.ChatId;
                _menu.Items.Add(_item);
            }

            _menu.IsOpen = true;
        }

        private static MenuItem Item(string header, Action action)
        {
            MenuItem _item = new MenuItem { Header = header };
            _item.Click += (s, e) => action();
            return _item;
        }

        private void ShowSetup()
        {
            TextBox _input = new TextBox { Text = _service.Config.ClientId ?? "", Margin = new Thickness(0, 8, 0, 8) };
            Button _ok = new Button { Content = "保存して接続", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 4, 12, 4) };
            StackPanel _content = new StackPanel { Margin = new Thickness(16) };

            _content.Children.Add(new TextBlock { Text = "DiscordのApplication ID" });
            _content.Children.Add(_input);
            _content.Children.Add(_ok);

            Window _window = new Window
            {
                Title = "Discord接続設定",
                Content = _content,
                Width = 320,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true
            };

            _ok.Click += (s, e) =>
            {
                string _id = _input.Text.Trim();

                if (_id.Length < 15 || !_id.All(char.IsDigit))
                {
                    MessageBox.Show(_window, "Application IDは数字だけの長い番号です。");
                    return;
                }

                _window.Close();
                _service.SetClientId(_id);
            };

            _window.ShowDialog();
        }

        private static Brush Frozen(Color color)
        {
            SolidColorBrush _brush = new SolidColorBrush(color);
            _brush.Freeze();
            return _brush;
        }
    }
}
