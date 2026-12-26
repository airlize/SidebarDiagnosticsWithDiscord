using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SidebarDiagnostics.Discord
{
    /// <summary>サイドバーに表示するDiscordセクション。変化した部分だけを更新する。</summary>
    public sealed class DiscordPanel : StackPanel
    {
        private const int CACHE_LIMIT = 100;

        private static readonly Brush LINK = new SolidColorBrush(Color.FromRgb(0x4E, 0xA8, 0xFF));
        private static readonly Color SPEAKING_COLOR = Color.FromRgb(0x3B, 0xD1, 0x6F);
        private static readonly Dictionary<string, BitmapImage> _images = new Dictionary<string, BitmapImage>();
        private static readonly Queue<string> _imageOrder = new Queue<string>();

        private readonly DiscordService _service = DiscordService.Instance;
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _title = new TextBlock { Text = "DISCORD", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, Cursor = System.Windows.Input.Cursors.Hand };
        private readonly TextBlock _voiceTitle = new TextBlock { TextWrapping = TextWrapping.Wrap, Cursor = System.Windows.Input.Cursors.Hand };
        private readonly TextBlock _voiceInfo = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly WrapPanel _members = new WrapPanel();
        private readonly StackPanel _voiceSection = new StackPanel();
        private readonly StackPanel _chatSection = new StackPanel();
        private readonly TextBlock _chatArrow = new TextBlock { Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 4, 0) };
        private readonly TextBlock _chatHint = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
        private readonly TextBlock _chatTitle = new TextBlock { TextWrapping = TextWrapping.Wrap, Cursor = System.Windows.Input.Cursors.Hand };
        private readonly DockPanel _chatHeader = new DockPanel();
        private readonly StackPanel _chat = new StackPanel();
        private readonly ScrollViewer _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly Dictionary<string, Border> _rings = new Dictionary<string, Border>();
        private readonly Dictionary<string, DockPanel> _rows = new Dictionary<string, DockPanel>();
        private readonly StackPanel _toasts = new StackPanel();
        private string _shownVoiceId;
        private bool? _voiceOpen, _chatOpen;

        public DiscordPanel()
        {
            _chatHeader.Children.Add(_chatArrow);
            _chatHeader.Children.Add(_chatTitle);

            _scroll.Content = _chat;

            foreach (UIElement _child in new UIElement[] { _voiceTitle, _voiceInfo, _members })
            {
                _voiceSection.Children.Add(_child);
            }

            foreach (UIElement _child in new UIElement[] { _chatHeader, _chatHint, _scroll })
            {
                _chatSection.Children.Add(_child);
            }

            foreach (UIElement _child in new UIElement[] { _title, _status, _toasts, _voiceSection, _chatSection })
            {
                Children.Add(_child);
            }

            // タイトルを非表示にしてもメニューを開けるように、右クリックにも対応する
            Background = Brushes.Transparent;
            MouseRightButtonUp += (s, e) => { OpenMenu(this); e.Handled = true; };
            _title.ToolTip = "クリックでメニュー";
            _title.MouseLeftButtonUp += (s, e) => OpenMenu(_title);
            _chatTitle.MouseLeftButtonUp += (s, e) => OpenChannelMenu();
            _voiceTitle.MouseLeftButtonUp += (s, e) => { Config.VoiceCollapsed = !Config.VoiceCollapsed; _service.ApplySettings(); };
            _chatArrow.MouseLeftButtonUp += (s, e) => { Config.ChatCollapsed = !Config.ChatCollapsed; _service.ApplySettings(); };

            // 通話部分をクリックするとDiscordを開く（見出しのクリックは折りたたみのまま）
            _members.Background = Brushes.Transparent;

            foreach (FrameworkElement _area in new FrameworkElement[] { _voiceInfo, _members })
            {
                _area.Cursor = System.Windows.Input.Cursors.Hand;
                _area.ToolTip = "クリックでDiscordを開く";
                _area.MouseLeftButtonUp += (s, e) => OpenDiscord();
            }

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private DiscordConfig Config { get { return _service.Config; } }

        private static Visibility Show(bool value)
        {
            return value ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenDiscord()
        {
            string _url = "discord://-/channels/@me";

            // 通話中は、そのボイスチャンネルを開く（DM通話はサーバーIDがないので @me）
            if (_service.VoiceId != null) _url = "discord://-/channels/" + (_service.GuildId ?? "@me") + "/" + _service.VoiceId;

            DiscordLinks.Launch(_url);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            OnUnloaded(sender, e);

            _service.StatusChanged += RenderStatus;
            _service.ConfigChanged += RenderAll;
            _service.MemberJoined += OnJoined;
            _service.MemberLeft += OnLeft;
            _service.MessageArrived += OnArrived;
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
            _service.ConfigChanged -= RenderAll;
            _service.MemberJoined -= OnJoined;
            _service.MemberLeft -= OnLeft;
            _service.MessageArrived -= OnArrived;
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

            ApplyLayout();
            RenderStatus();
            RenderVoice();
            RenderChat();
        }

        private void ApplyLayout()
        {
            Visibility = Show(Config.Enabled && Config.ShowSection);
            Margin = new Thickness(0, Config.Spacing, 0, Config.Spacing);
            _title.Visibility = Show(Config.ShowTitle);
            _title.FontSize = DiscordConfig.FontSize(Config.TitleSize);
            _scroll.MaxHeight = Config.ChatHeight;
            _members.Orientation = Config.HorizontalMembers ? Orientation.Horizontal : Orientation.Vertical;

            // セクションの並び順
            UIElement _first = Config.ChatFirst ? _chatSection : _voiceSection;

            if (Children.IndexOf(_first) != 3)
            {
                Children.Remove(_first);
                Children.Insert(3, _first);
            }

            // ハードウェア表示の上か下かを入れ替える
            FrameworkElement _host = Parent as FrameworkElement;
            Panel _stack = _host?.Parent as Panel;
            ItemsControl _monitors = _stack?.Children.OfType<ItemsControl>().FirstOrDefault();

            if (_monitors != null && (_stack.Children.IndexOf(_host) < _stack.Children.IndexOf(_monitors)) != Config.AboveMonitors)
            {
                _stack.Children.Remove(_host);
                _stack.Children.Insert(_stack.Children.IndexOf(_monitors) + (Config.AboveMonitors ? 0 : 1), _host);
            }
        }

        private void RenderStatus()
        {
            _status.Text = _service.Status;
            _status.Visibility = string.IsNullOrEmpty(_service.Status) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RenderVoice()
        {
            bool _joined = _service.VoiceId != null;
            // 見出しを消すと開閉ボタンもなくなるので、その間は常に展開する
            bool _open = !Config.VoiceTitle || !Config.VoiceCollapsed;

            _voiceSection.Visibility = Show(Config.ShowVoice);
            _voiceTitle.Visibility = Show(Config.VoiceTitle);
            _voiceTitle.FontSize = DiscordConfig.FontSize(Config.VoiceTitleSize);
            _voiceTitle.Text = (_open ? "▾" : "▸") + " VOICE CHANNEL";

            List<string> _lines = new List<string>();

            if (_joined)
            {
                if (Config.VoiceServer && _service.GuildName != null) _lines.Add(_service.GuildName);

                string _channel = Config.VoiceChannel ? "🔊 " + _service.VoiceName : "";

                if (Config.VoiceCount) _channel += " (" + _service.Members.Count + "人)";

                if (_channel.Length > 0) _lines.Add(_channel.Trim());
            }
            else
            {
                _lines.Add("通話に参加していません");
            }

            _voiceInfo.Text = string.Join("\n", _lines);

            if (_voiceOpen != _open)
            {
                bool _first = _voiceOpen == null;
                _voiceOpen = _open;
                _members.Tag = _open ? "open" : null;

                if (_first) _members.Visibility = Show(_open);
                else DiscordAnimator.Expand(_members, _open);
            }

            _voiceInfo.Visibility = Show(_open && _lines.Count > 0);
            UpdateMembers();
            RenderChatTitle();
        }

        // 行を使い回し、入室した行だけをフェードイン、退出した行だけをフェードアウトする
        private void UpdateMembers()
        {
            bool _sameChannel = _shownVoiceId == _service.VoiceId && _service.VoiceId != null;
            _shownVoiceId = _service.VoiceId;

            if (!_sameChannel)
            {
                _members.Children.Clear();
                _rows.Clear();
                _rings.Clear();
            }

            foreach (string _id in _rows.Keys.Where(k => !_service.Members.ContainsKey(k)).ToList())
            {
                DockPanel _gone = _rows[_id];
                _rows.Remove(_id);
                _rings.Remove(_id);
                DiscordAnimator.Disappear(_gone, Config.AnimLeave, () => _members.Children.Remove(_gone));
            }

            int _index = 0;

            foreach (Member _member in _service.Members.Values.OrderBy(m => m.Name))
            {
                DockPanel _row;
                bool _isNew = !_rows.TryGetValue(_member.Id, out _row);

                if (_isNew)
                {
                    _rows[_member.Id] = _row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    _members.Children.Insert(Math.Min(_index, _members.Children.Count), _row);
                }

                FillMember(_row, _member);

                if (_isNew && _sameChannel) DiscordAnimator.Appear(_row, Config.AnimJoin);

                _index++;
            }
        }

        private void FillMember(DockPanel row, Member member)
        {
            row.Children.Clear();
            row.ToolTip = Config.VoiceName ? member.Name : null;
            _rings.Remove(member.Id);

            bool _muted = Config.VoiceMute && member.Muted;
            bool _deafened = Config.VoiceDeaf && member.Deafened;

            // 画像を表示している間は画像に重ね、非表示のときだけ名前の横に記号を出す
            string _marks = Config.VoiceAvatar ? "" : (_muted ? " 🔇" : "") + (_deafened ? " 🎧×" : "");

            if (Config.VoiceAvatar || Config.VoiceSpeaking)
            {
                Border _ring = new Border
                {
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius((Config.IconSize + 4) / 2.0),
                    Child = Config.VoiceAvatar
                        ? (UIElement)DiscordStatusIcons.Apply(Avatar(member.Id, member.Avatar, Config.IconSize), Config.IconSize, _muted, _deafened, Math.Max(0.5, Math.Min(2, Config.IconShadow)))
                        : new Ellipse { Width = 8, Height = 8, Fill = Brushes.Gray },
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                };

                _rings[member.Id] = _ring;
                row.Children.Add(_ring);
                RenderSpeaking(member);
            }

            row.Children.Add(new TextBlock { Text = (Config.VoiceName ? member.Name : "") + _marks, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

            // 縦並びは行の幅いっぱいに広げる
            if (Config.HorizontalMembers) row.ClearValue(WidthProperty);
            else row.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = this });
        }

        private void RenderSpeaking(Member member)
        {
            Border _ring;

            if (_rings.TryGetValue(member.Id, out _ring))
            {
                _ring.BorderBrush = Config.VoiceSpeaking && member.Speaking ? DiscordAnimator.Speaking(SPEAKING_COLOR) : Brushes.Transparent;
            }
        }

        private void OnJoined(Member member)
        {
            if (Config.NotifyJoin) Notify("入室", member.Name + " さんが参加しました", _service.VoiceName);
        }

        private void OnLeft(Member member)
        {
            if (Config.NotifyLeave) Notify("退出", member.Name + " さんが退出しました", _service.VoiceName);
        }

        private void OnArrived(ChatMessage message)
        {
            if (!Config.NotifyMessage) return;

            string _preview = Config.ChatBody ? (message.Text ?? "").Replace('\n', ' ') : null;

            if (_preview == "" && message.Images.Count > 0) _preview = "[画像]";

            Notify("新着メッセージ", message.Author + " さん", _preview);
        }

        private void Notify(string title, string text, string detail)
        {
            if (!Config.Notifications || !IsVisible) return;

            StackPanel _content = new StackPanel();

            if (Config.NotifyTitle) _content.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold });

            _content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

            if (!string.IsNullOrEmpty(detail))
            {
                _content.Children.Add(new TextBlock { Text = detail, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
            }

            Border _toast = new Border
            {
                Child = _content,
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0x58, 0x65, 0xF2)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 4, 0, 0)
            };

            _toasts.Children.Add(_toast);

            while (_toasts.Children.Count > 3) _toasts.Children.RemoveAt(0);

            DiscordAnimator.Appear(_toast, Config.AnimToastIn, 60);

            System.Windows.Threading.DispatcherTimer _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(Config.NotifySeconds) };
            _timer.Tick += (s, e) =>
            {
                _timer.Stop();
                DiscordAnimator.Disappear(_toast, Config.AnimToastOut, () => _toasts.Children.Remove(_toast));
            };
            _timer.Start();
        }

        private void RenderChatTitle()
        {
            bool _open = !Config.ChatTitle || !Config.ChatCollapsed;
            List<string> _parts = new List<string>();

            if (Config.ChatServer && _service.GuildName != null) _parts.Add(_service.GuildName);

            if (_service.ChatName == null) _parts.Add("（チャンネルを選択）");
            else if (Config.ChatChannelName) _parts.Add("#" + _service.ChatName);

            _chatSection.Visibility = Show(Config.ShowChat && _service.GuildId != null);

            _chatTitle.Inlines.Clear();

            if (Config.ChatTitle)
            {
                _chatTitle.Inlines.Add(new Run("SERVER CHAT  ") { FontSize = DiscordConfig.FontSize(Config.ChatTitleSize) });
            }

            _chatTitle.Inlines.Add(new Run(string.Join("  ", _parts)));

            _chatArrow.Text = _open ? "▾" : "▸";
            _chatArrow.FontSize = DiscordConfig.FontSize(Config.ChatTitle ? Config.ChatTitleSize : 0);
            _chatArrow.Visibility = Show(Config.ChatTitle);

            bool _header = Config.ChatTitle || _parts.Count > 0;
            _chatHeader.Visibility = Show(_header);
            _chatHeader.Margin = new Thickness(0, 8, 0, 4);
            _chatSection.Margin = new Thickness(0, _header ? 0 : 4, 0, 0);

            if (_chatOpen != _open)
            {
                bool _first = _chatOpen == null;
                _chatOpen = _open;
                _scroll.Tag = _open ? "open" : null;

                if (_first) _scroll.Visibility = Show(_open);
                else DiscordAnimator.Expand(_scroll, _open);
            }

            _chatHint.Text = "メッセージはまだありません";
            _chatHint.Visibility = Show(_open && _service.ChatName != null && _service.Messages.Count == 0);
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
            _chatHint.Visibility = Visibility.Collapsed;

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
                FrameworkElement _row = Row(message);
                _chat.Children.Insert(Math.Min(_service.Messages.IndexOf(message), _chat.Children.Count), _row);
                DiscordAnimator.Appear(_row, Config.AnimMessage);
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

            if (Config.ChatAvatar)
            {
                Ellipse _avatar = Avatar(message.AuthorId, message.Avatar, Math.Max(16, Config.IconSize - 4));
                _avatar.VerticalAlignment = VerticalAlignment.Top;
                _avatar.Margin = new Thickness(0, 2, 6, 0);
                _row.Children.Add(_avatar);
            }

            StackPanel _body = new StackPanel();
            DateTime _local = message.Time.LocalDateTime;
            List<string> _head = new List<string>();

            if (Config.ChatName) _head.Add(message.Author);
            if (Config.ChatTime) _head.Add(_local.ToString(_local.Date == DateTime.Today ? "H:mm" : "M/d H:mm"));

            if (_head.Count > 0)
            {
                TextBlock _header = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

                if (Config.ChatName) _header.Inlines.Add(new Run(message.Author + "  ") { FontSize = DiscordConfig.FontSize(Config.NameSize) });
                if (Config.ChatTime) _header.Inlines.Add(new Run(_head[_head.Count - 1]) { FontSize = DiscordConfig.FontSize(Config.TimeSize) });

                _body.Children.Add(_header);
            }

            if (Config.ChatBody && !string.IsNullOrEmpty(message.Text))
            {
                TextBlock _text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = DiscordConfig.FontSize(Config.BodySize) };
                DiscordLinks.Fill(_text, message.Text, LINK);
                _body.Children.Add(_text);
            }

            if (!Config.ChatImage && message.Images.Count > 0)
            {
                _body.Children.Add(new TextBlock { Text = "[画像]", Opacity = 0.7 });
            }

            if (Config.ChatImage)
            {
                foreach (DiscordImage _image in message.Images)
                {
                    _body.Children.Add(Thumbnail(_image));
                }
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

        // 高さを固定して、読み込みの前後や失敗時にレイアウトがずれないようにする
        private FrameworkElement Thumbnail(DiscordImage source)
        {
            TextBlock _note = new TextBlock { Text = "読み込み中…", Opacity = 0.7, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Image _picture = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            Grid _box = new Grid { Height = 100, Margin = new Thickness(0, 4, 0, 0), Background = new SolidColorBrush(Color.FromArgb(0x20, 0x80, 0x80, 0x80)), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "クリックで拡大" };

            _box.Children.Add(_note);
            _box.Children.Add(_picture);
            _box.MouseLeftButtonUp += (s, e) =>
            {
                DiscordImageViewer.Open(Window.GetWindow(this), source);
                e.Handled = true;
            };

            Action _failed = () =>
            {
                _picture.Source = null;
                _note.Text = "画像を読み込めませんでした";
                _note.Visibility = Visibility.Visible;
            };

            BitmapImage _bitmap = null;

            try
            {
                _bitmap = Load(source.Url, 320);
            }
            catch (Exception)
            {
                // 下でエラー表示にする
            }

            if (_bitmap == null)
            {
                _failed();
                return _box;
            }

            _picture.Source = _bitmap;

            if (!_bitmap.IsDownloading)
            {
                _note.Visibility = Visibility.Collapsed;
                return _box;
            }

            // キャッシュした画像に行が参照され続けないよう、完了したら購読を解除する
            EventHandler _done = null;
            EventHandler<ExceptionEventArgs> _error = null;

            Action _detach = () =>
            {
                _bitmap.DownloadCompleted -= _done;
                _bitmap.DownloadFailed -= _error;
                _bitmap.DecodeFailed -= _error;
            };

            _done = (s, e) =>
            {
                _detach();
                _note.Visibility = Visibility.Collapsed;
            };
            _error = (s, e) =>
            {
                _detach();
                _failed();
            };

            _bitmap.DownloadCompleted += _done;
            _bitmap.DownloadFailed += _error;
            _bitmap.DecodeFailed += _error;

            return _box;
        }

        // Discordの配信元の画像だけを読み込み、件数に上限を設けて再利用する
        private static BitmapImage Load(string url, int width)
        {
            BitmapImage _image;

            if (_images.TryGetValue(url, out _image)) return _image;

            Uri _uri;

            if (!Uri.TryCreate(url, UriKind.Absolute, out _uri) || _uri.Scheme != "https" ||
                (_uri.Host != "cdn.discordapp.com" && _uri.Host != "media.discordapp.net" &&
                 _uri.Host != "images-ext-1.discordapp.net" && _uri.Host != "images-ext-2.discordapp.net"))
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
            _image.DecodeFailed += (s, e) => _images.Remove(url);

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

            if (_service.TextChannels.Count > 0)
            {
                MenuItem _channels = new MenuItem { Header = "表示するチャンネル" };
                AddChannels(_channels);
                _menu.Items.Add(_channels);
            }

            _menu.Items.Add(Item("接続設定…", ShowSetup));
            _menu.Items.Add(Item("再接続", _service.Restart));
            _menu.Items.Add(Item("ログアウト（保存した認証を削除）", () => _service.SetClientId(null)));
            _menu.IsOpen = true;
        }

        internal void OpenSetup()
        {
            ShowSetup();
        }

        private void OpenChannelMenu()
        {
            ContextMenu _menu = new ContextMenu { PlacementTarget = _chatTitle, MaxHeight = 400 };

            AddChannels(_menu);
            _menu.IsOpen = true;
        }

        private void AddChannels(ItemsControl target)
        {
            foreach (KeyValuePair<string, string> _channel in _service.TextChannels)
            {
                string _id = _channel.Key;
                MenuItem _item = Item("#" + _channel.Value.Replace("_", "__"), async () => await _service.SelectChat(_id));
                _item.IsChecked = _id == _service.ChatId;
                target.Items.Add(_item);
            }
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
    }
}
