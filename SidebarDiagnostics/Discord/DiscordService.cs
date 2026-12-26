using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace SidebarDiagnostics.Discord
{
    internal sealed class Member
    {
        public string Id, Name, Avatar;
        public bool Muted, Deafened, Speaking;
    }

    internal sealed class ChatMessage
    {
        public string Id, AuthorId, Author, Avatar, Text;
        public List<DiscordImage> Images = new List<DiscordImage>();
        public DateTimeOffset Time;
    }

    internal sealed class DiscordImage
    {
        public string Url;
        public int Width;
    }

    /// <summary>接続、認証、購読と表示状態の管理。サイドバーを作り直しても接続は維持する。</summary>
    internal sealed class DiscordService
    {
        private static readonly string[] VOICE_EVENTS = { "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE", "SPEAKING_START", "SPEAKING_STOP" };
        private static readonly string[] CHAT_EVENTS = { "MESSAGE_CREATE", "MESSAGE_UPDATE", "MESSAGE_DELETE" };

        public static readonly DiscordService Instance = new DiscordService();

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private readonly SemaphoreSlim _switchLock = new SemaphoreSlim(1, 1);
        private DiscordRpc _rpc;
        private CancellationTokenSource _cancel;

        public DiscordConfig Config { get; private set; } = DiscordConfig.Load();
        public string Status { get; private set; } = "";
        public string GuildId { get; private set; }
        public string GuildName { get; private set; }
        public string VoiceId { get; private set; }
        public string VoiceName { get; private set; }
        public string ChatId { get; private set; }
        public string ChatName { get; private set; }
        public Dictionary<string, Member> Members { get; } = new Dictionary<string, Member>();
        public List<ChatMessage> Messages { get; } = new List<ChatMessage>();
        public List<KeyValuePair<string, string>> TextChannels { get; } = new List<KeyValuePair<string, string>>();

        public event Action VoiceChanged;
        public event Action<Member> SpeakingChanged;
        public event Action ChatReset;
        public event Action<ChatMessage> MessageChanged;
        public event Action<string> MessageRemoved;
        public event Action StatusChanged;
        public event Action ConfigChanged;
        public event Action<Member> MemberJoined;
        public event Action<Member> MemberLeft;
        public event Action<ChatMessage> MessageArrived;

        private string _selfId;

        private bool _chatUsed, _speakingUsed, _connected;

        private bool ChatWanted { get { return Config.ShowSection && (Config.ShowChat || (Config.Notifications && Config.NotifyMessage)); } }
        private bool SpeakingWanted { get { return Config.ShowSection && Config.ShowVoice && Config.VoiceSpeaking; } }

        /// <summary>設定を保存して画面にすぐ反映する。接続し直すのは連携自体のON/OFFだけ。</summary>
        public async void ApplySettings()
        {
            Config.Save();

            while (Messages.Count > Math.Max(1, Config.ChatCount)) Messages.RemoveAt(0);

            if (!Config.Enabled)
            {
                if (_cancel != null) Restart();
            }
            else if (_cancel == null)
            {
                Start();
            }

            ConfigChanged?.Invoke();

            await UpdateSubscriptions();
        }

        // 表示のON/OFFに合わせて、今の接続のまま購読を増減する
        private async Task UpdateSubscriptions()
        {
            await _switchLock.WaitAsync();

            try
            {
                bool _speaking = SpeakingWanted;
                bool _chat = ChatWanted;

                if (_speaking != _speakingUsed)
                {
                    _speakingUsed = _speaking;

                    if (_connected && VoiceId != null)
                    {
                        await Subscribe(_speaking ? "SUBSCRIBE" : "UNSUBSCRIBE", VoiceId, VOICE_EVENTS.Skip(3).ToArray());
                    }

                    foreach (Member _member in Members.Values) _member.Speaking = false;

                    VoiceChanged?.Invoke();
                }

                if (_chat != _chatUsed)
                {
                    _chatUsed = _chat;

                    if (_connected && GuildId != null)
                    {
                        string _saved;

                        if (!_chat) await LeaveChat();
                        else if (Config.ChatChannels.TryGetValue(GuildId, out _saved)) await JoinChat(_saved);
                    }
                }
            }
            catch (Exception e)
            {
                SetStatus(e.Message);
            }
            finally
            {
                _switchLock.Release();
            }
        }

        public void ResetSettings()
        {
            Config = Config.Defaults();
            ApplySettings();
        }

        public void Start()
        {
            if (_cancel != null || !Config.Enabled)
            {
                return;
            }

            if (Config.LoggedOut)
            {
                SetStatus("「DISCORD」をクリックして接続設定をしてください");
                return;
            }

            _chatUsed = ChatWanted;
            _speakingUsed = SpeakingWanted;
            _cancel = new CancellationTokenSource();
            Task _running = Run(_cancel.Token);
        }

        public void Restart()
        {
            _connected = false;
            _cancel?.Cancel();
            _cancel = null;
            _rpc?.Dispose();
            _rpc = null;
            Clear();
            Start();
        }

        public void SetClientId(string clientId)
        {
            // null はログアウト
            Config.LoggedOut = clientId == null;
            Config.ClientId = clientId;
            Config.Save();
            DiscordConfig.DeleteToken();
            Restart();
        }

        private async Task Run(CancellationToken cancel)
        {
            int _delay = 1;

            while (!cancel.IsCancellationRequested)
            {
                DiscordRpc _connection = new DiscordRpc();

                try
                {
                    _rpc = _connection;
                    SetStatus("Discordに接続中…");

                    if (await _connection.ConnectAsync(Config.ClientId))
                    {
                        if (cancel.IsCancellationRequested)
                        {
                            _connection.Dispose();
                            break;
                        }

                        await Authenticate(_connection);
                        _connected = true;

                        _connection.EventReceived += OnEvent;
                        await _connection.Request("SUBSCRIBE", null, "VOICE_CHANNEL_SELECT");
                        await SwitchVoice();

                        SetStatus("");
                        _delay = 1;

                        await _connection.Closed;
                    }
                    else
                    {
                        SetStatus("Discordの起動を待っています");
                    }
                }
                catch (DiscordException e)
                {
                    // 認証の拒否などは繰り返さず、利用者の「再接続」を待つ
                    if (!cancel.IsCancellationRequested) SetStatus("エラー: " + e.Message);
                    _connection.Dispose();
                    return;
                }
                catch (Exception e)
                {
                    if (!cancel.IsCancellationRequested) SetStatus(e.Message);
                }

                _connection.Dispose();

                if (cancel.IsCancellationRequested) break;

                _connected = false;
                Clear();

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_delay), cancel);
                }
                catch (TaskCanceledException)
                {
                    break;
                }

                _delay = Math.Min(_delay * 2, 60);
            }
        }

        private async Task Authenticate(DiscordRpc rpc)
        {
            string _saved = DiscordConfig.LoadToken();

            if (_saved != null)
            {
                JObject _token = DiscordRpc.Parse(_saved);

                try
                {
                    await Login(rpc, _token);
                    return;
                }
                catch (DiscordException)
                {
                    // 期限切れなら更新を試す
                }

                JObject _refreshed = await RequestToken(new Dictionary<string, string>
                {
                    { "grant_type", "refresh_token" },
                    { "refresh_token", (string)_token["refresh_token"] ?? "" }
                });

                if (_refreshed != null)
                {
                    await Login(rpc, _refreshed);
                    return;
                }
            }

            byte[] _random = new byte[32];

            using (RandomNumberGenerator _generator = RandomNumberGenerator.Create())
            {
                _generator.GetBytes(_random);
            }

            string _verifier = Base64Url(_random);
            string _challenge;

            using (SHA256 _sha = SHA256.Create())
            {
                _challenge = Base64Url(_sha.ComputeHash(Encoding.ASCII.GetBytes(_verifier)));
            }

            SetStatus("Discordの画面で「認証」を押してください");

            JObject _auth = await rpc.Request("AUTHORIZE", new JObject
            {
                ["client_id"] = Config.ClientId,
                ["scopes"] = new JArray("identify", "rpc", "rpc.voice.read", "messages.read"),
                ["code_challenge"] = _challenge,
                ["code_challenge_method"] = "S256"
            }, null, 120000);

            JObject _new = await RequestToken(new Dictionary<string, string>
            {
                { "grant_type", "authorization_code" },
                { "code", (string)_auth["code"] },
                { "code_verifier", _verifier },
                { "redirect_uri", "http://localhost" }
            });

            if (_new == null)
            {
                throw new DiscordException("認証に失敗しました。Public ClientとRedirectsの設定を確認してください");
            }

            await Login(rpc, _new);
        }

        private async Task Login(DiscordRpc rpc, JObject token)
        {
            JObject _data = await rpc.Request("AUTHENTICATE", new JObject { ["access_token"] = token["access_token"] });

            // 自分の入退室と投稿は通知しないために、自分のIDを覚える
            _selfId = (string)_data?.SelectToken("user.id");
        }

        private async Task<JObject> RequestToken(Dictionary<string, string> form)
        {
            form["client_id"] = Config.ClientId;

            using (HttpResponseMessage _response = await _http.PostAsync("https://discord.com/api/oauth2/token", new FormUrlEncodedContent(form)))
            {
                if (!_response.IsSuccessStatusCode)
                {
                    return null;
                }

                string _json = await _response.Content.ReadAsStringAsync();
                DiscordConfig.SaveToken(_json);
                return DiscordRpc.Parse(_json);
            }
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private async void OnEvent(string name, JObject data)
        {
            if (data == null) return;

            try
            {
                switch (name)
                {
                    case "VOICE_CHANNEL_SELECT":
                        await SwitchVoice();
                        break;

                    case "VOICE_STATE_CREATE":
                    case "VOICE_STATE_UPDATE":
                        string _userId = (string)data.SelectToken("user.id") ?? "";
                        bool _joined = name == "VOICE_STATE_CREATE" && !Members.ContainsKey(_userId);

                        AddMember(data);
                        VoiceChanged?.Invoke();

                        Member _added;

                        if (_joined && _userId != _selfId && Members.TryGetValue(_userId, out _added)) MemberJoined?.Invoke(_added);
                        break;

                    case "VOICE_STATE_DELETE":
                        string _leftId = (string)data.SelectToken("user.id") ?? "";
                        Member _left;

                        if (Members.TryGetValue(_leftId, out _left))
                        {
                            Members.Remove(_leftId);
                            VoiceChanged?.Invoke();

                            if (_leftId != _selfId) MemberLeft?.Invoke(_left);
                        }
                        break;

                    case "SPEAKING_START":
                    case "SPEAKING_STOP":
                        Member _member;

                        if (Members.TryGetValue((string)data["user_id"] ?? "", out _member))
                        {
                            _member.Speaking = name == "SPEAKING_START";
                            SpeakingChanged?.Invoke(_member);
                        }
                        break;

                    case "MESSAGE_CREATE":
                    case "MESSAGE_UPDATE":
                        if ((string)data["channel_id"] == ChatId)
                        {
                            string _messageId = (string)data.SelectToken("message.id");
                            bool _fresh = name == "MESSAGE_CREATE" && !Messages.Any(m => m.Id == _messageId);

                            UpsertMessage(data["message"] as JObject, true);

                            ChatMessage _arrived = _fresh ? Messages.FirstOrDefault(m => m.Id == _messageId) : null;

                            if (_arrived != null && _arrived.AuthorId != _selfId) MessageArrived?.Invoke(_arrived);
                        }
                        break;

                    case "MESSAGE_DELETE":
                        string _id = (string)data.SelectToken("message.id");

                        if (Messages.RemoveAll(m => m.Id == _id) > 0) MessageRemoved?.Invoke(_id);
                        break;
                }
            }
            catch (Exception e)
            {
                SetStatus(e.Message);
            }
        }

        private async Task SwitchVoice()
        {
            await _switchLock.WaitAsync();

            try
            {
                JObject _channel = await _rpc.Request("GET_SELECTED_VOICE_CHANNEL", null);
                string _newId = (string)_channel?["id"];

                if (VoiceId != null && VoiceId != _newId)
                {
                    await Subscribe("UNSUBSCRIBE", VoiceId, VoiceEvents());
                }

                bool _subscribe = _newId != null && _newId != VoiceId;

                VoiceId = _newId;
                VoiceName = (string)_channel?["name"];
                Members.Clear();

                foreach (JObject _state in (_channel?["voice_states"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    AddMember(_state);
                }

                if (_subscribe)
                {
                    await Subscribe("SUBSCRIBE", _newId, VoiceEvents());
                }

                await SwitchGuild((string)_channel?["guild_id"]);
                VoiceChanged?.Invoke();
            }
            finally
            {
                _switchLock.Release();
            }
        }

        // 発話表示がOFFなら、発話イベントは受け取らない
        private string[] VoiceEvents()
        {
            return _speakingUsed ? VOICE_EVENTS : VOICE_EVENTS.Take(3).ToArray();
        }

        private async Task SwitchGuild(string guildId)
        {
            if (guildId == GuildId) return;

            await LeaveChat();

            GuildId = guildId;
            GuildName = null;
            TextChannels.Clear();

            if (guildId == null) return;

            JObject _guild = await _rpc.Request("GET_GUILD", new JObject { ["guild_id"] = guildId });
            GuildName = (string)_guild["name"];

            JObject _channels = await _rpc.Request("GET_CHANNELS", new JObject { ["guild_id"] = guildId });

            foreach (JToken _item in (JArray)_channels["channels"])
            {
                if ((int)_item["type"] == 0)
                {
                    TextChannels.Add(new KeyValuePair<string, string>((string)_item["id"], (string)_item["name"]));
                }
            }

            string _saved;

            if (Config.ChatChannels.TryGetValue(guildId, out _saved))
            {
                await JoinChat(_saved);
            }
        }

        public async Task SelectChat(string channelId)
        {
            if (_rpc == null || GuildId == null || channelId == ChatId) return;

            await _switchLock.WaitAsync();

            try
            {
                Config.ChatChannels[GuildId] = channelId;
                Config.Save();
                await LeaveChat();
                await JoinChat(channelId);
            }
            catch (Exception e)
            {
                SetStatus(e.Message);
            }
            finally
            {
                _switchLock.Release();
            }
        }

        private async Task LeaveChat()
        {
            string _old = ChatId;

            ChatId = ChatName = null;
            Messages.Clear();
            ChatReset?.Invoke();

            if (_old != null)
            {
                await Subscribe("UNSUBSCRIBE", _old, CHAT_EVENTS);
            }
        }

        private async Task JoinChat(string channelId)
        {
            if (!ChatWanted || !TextChannels.Any(c => c.Key == channelId)) return;

            ChatId = channelId;
            ChatName = TextChannels.First(c => c.Key == channelId).Value;

            try
            {
                await Subscribe("SUBSCRIBE", channelId, CHAT_EVENTS);

                JObject _channel = await _rpc.Request("GET_CHANNEL", new JObject { ["channel_id"] = channelId });

                foreach (JObject _message in (_channel["messages"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    UpsertMessage(_message, false);
                }
            }
            catch (DiscordException e)
            {
                SetStatus("チャットを取得できません: " + e.Message);
            }

            ChatReset?.Invoke();
        }

        private async Task Subscribe(string command, string channelId, string[] events)
        {
            foreach (string _event in events)
            {
                await _rpc.Request(command, new JObject { ["channel_id"] = channelId }, _event);
            }
        }

        private void AddMember(JObject state)
        {
            JObject _user = state["user"] as JObject;
            string _id = (string)_user?["id"];

            if (_id == null) return;

            Member _member;

            if (!Members.TryGetValue(_id, out _member))
            {
                Members[_id] = _member = new Member { Id = _id };
            }

            _member.Name = Text(state["nick"]) ?? Text(_user["global_name"]) ?? Text(_user["username"]);
            _member.Avatar = Text(_user["avatar"]);

            JToken _voice = state["voice_state"];
            _member.Muted = Flag(_voice, "mute") || Flag(_voice, "self_mute");
            _member.Deafened = Flag(_voice, "deaf") || Flag(_voice, "self_deaf");
        }

        private static string Text(JToken token)
        {
            string _value = token == null || token.Type == JTokenType.Null ? null : (string)token;
            return string.IsNullOrEmpty(_value) ? null : _value;
        }

        private static bool Flag(JToken parent, string name)
        {
            return parent?[name]?.Type == JTokenType.Boolean && (bool)parent[name];
        }

        private void UpsertMessage(JObject data, bool notify)
        {
            string _id = (string)data?["id"];

            if (_id == null) return;

            ChatMessage _message = Messages.FirstOrDefault(m => m.Id == _id);
            bool _isNew = _message == null;

            if (_isNew)
            {
                // 更新通知は一部の項目だけのことがあるため、投稿者がないものは追加しない
                if (!(data["author"] is JObject)) return;

                _message = new ChatMessage { Id = _id };
            }

            JObject _author = data["author"] as JObject;

            if (_author != null)
            {
                _message.AuthorId = (string)_author["id"];
                _message.Avatar = Text(_author["avatar"]);
                _message.Author = Text(data["nick"]) ?? Text(_author["global_name"]) ?? Text(_author["username"]);
            }

            DateTimeOffset _time;

            if (DateTimeOffset.TryParse(Text(data["timestamp"]), out _time))
            {
                _message.Time = _time;
            }

            if (data["content"] != null || _isNew)
            {
                _message.Text = Describe(data, _message.Images);
            }

            if (_isNew)
            {
                Messages.Add(_message);
                Messages.Sort((a, b) => a.Id.Length != b.Id.Length ? a.Id.Length - b.Id.Length : string.CompareOrdinal(a.Id, b.Id));

                while (Messages.Count > Math.Max(1, Config.ChatCount))
                {
                    string _oldest = Messages[0].Id;
                    Messages.RemoveAt(0);

                    if (notify) MessageRemoved?.Invoke(_oldest);

                    if (_oldest == _id) return;
                }
            }

            if (notify) MessageChanged?.Invoke(_message);
        }

        private static string Describe(JObject data, List<DiscordImage> images)
        {
            images.Clear();
            List<string> _parts = new List<string>();

            if (Text(data["content"]) != null) _parts.Add((string)data["content"]);

            foreach (JObject _file in (data["attachments"] as JArray ?? new JArray()).OfType<JObject>())
            {
                if (!IsImage(_file) || !AddImage(images, _file))
                {
                    _parts.Add("[添付: " + Text(_file["filename"]) + "]");
                }
            }

            // 画像のURLだけを投稿した場合の埋め込み
            foreach (JObject _embed in (data["embeds"] as JArray ?? new JArray()).OfType<JObject>())
            {
                if (Text(_embed["type"]) == "image") AddImage(images, (_embed["image"] ?? _embed["thumbnail"]) as JObject);
            }

            foreach (JObject _sticker in (data["sticker_items"] as JArray ?? new JArray()).OfType<JObject>())
            {
                _parts.Add("[スタンプ: " + Text(_sticker["name"]) + "]");
            }

            if ((data["embeds"] as JArray)?.Count > 0 && _parts.Count == 0 && images.Count == 0) _parts.Add("[埋め込み]");

            if (_parts.Count == 0 && images.Count == 0)
            {
                int _type = data["type"]?.Type == JTokenType.Integer ? (int)data["type"] : 0;
                _parts.Add(_type == 0 || _type == 19 ? "(本文なし)" : "[システムメッセージ]");
            }

            return string.Join("\n", _parts);
        }

        private static bool IsImage(JObject file)
        {
            string _type = Text(file["content_type"]);

            if (_type != null) return _type == "image/png" || _type == "image/jpeg" || _type == "image/gif" || _type == "image/webp";

            string _name = (Text(file["filename"]) ?? "").ToLowerInvariant();

            return _name.EndsWith(".png") || _name.EndsWith(".jpg") || _name.EndsWith(".jpeg") || _name.EndsWith(".gif") || _name.EndsWith(".webp");
        }

        private static bool AddImage(List<DiscordImage> images, JObject source)
        {
            string _url = Text(source?["proxy_url"]) ?? Text(source?["proxyURL"]);

            if (_url == null || images.Count >= 4) return false;

            // WebPはWindows標準の表示機能で開けない場合があるため、PNGに変換して受け取る
            string _path = _url.Split('?')[0].ToLowerInvariant();

            if (_path.EndsWith(".webp") || Text(source["content_type"]) == "image/webp")
            {
                _url += (_url.Contains("?") ? "&" : "?") + "format=png";
            }

            int _width = source["width"]?.Type == JTokenType.Integer ? (int)source["width"] : 0;
            images.Add(new DiscordImage { Url = _url, Width = _width });
            return true;
        }

        private void Clear()
        {
            VoiceId = VoiceName = GuildId = GuildName = ChatId = ChatName = null;
            Members.Clear();
            Messages.Clear();
            TextChannels.Clear();
            VoiceChanged?.Invoke();
            ChatReset?.Invoke();
        }

        private void SetStatus(string status)
        {
            Status = status;
            StatusChanged?.Invoke();
        }
    }
}
