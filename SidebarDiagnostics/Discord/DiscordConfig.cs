using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace SidebarDiagnostics.Discord
{
    /// <summary>Discord機能の設定。本体の settings.json とは別ファイルに保存する。</summary>
    internal sealed class DiscordConfig
    {
        // 配布版にあらかじめ入れておくApplication ID（秘密の情報ではない）
        private const string DEFAULT_CLIENT_ID = "1586190993923899466";

        private string _clientId;

        public string ClientId
        {
            get { return string.IsNullOrEmpty(_clientId) ? DEFAULT_CLIENT_ID : _clientId; }
            set { _clientId = value; }
        }

        // ログアウトした後は、「接続設定」で保存するまで接続しない
        public bool LoggedOut { get; set; }
        public int ChatCount { get; set; } = 30;
        public Dictionary<string, string> ChatChannels { get; set; } = new Dictionary<string, string>();

        // 基本設定
        public bool Enabled { get; set; } = true;
        public bool ShowSection { get; set; } = true;
        public bool ShowVoice { get; set; } = true;
        public bool ShowChat { get; set; } = true;
        public bool ShowTitle { get; set; } = true;

        // 通話
        public bool VoiceTitle { get; set; } = true;
        public bool VoiceServer { get; set; } = true;
        public bool VoiceChannel { get; set; } = true;
        public bool VoiceCount { get; set; } = true;
        public bool VoiceAvatar { get; set; } = true;
        public bool VoiceName { get; set; } = true;
        public bool VoiceSpeaking { get; set; } = true;
        public bool VoiceMute { get; set; } = true;
        public bool VoiceDeaf { get; set; } = true;

        // SERVER CHAT
        public bool ChatTitle { get; set; } = true;
        public bool ChatServer { get; set; } = false;
        public bool ChatChannelName { get; set; } = true;
        public bool ChatAvatar { get; set; } = true;
        public bool ChatName { get; set; } = true;
        public bool ChatBody { get; set; } = true;
        public bool ChatTime { get; set; } = true;
        public bool ChatImage { get; set; } = true;

        // レイアウト
        public bool AboveMonitors { get; set; } = false;
        public bool ChatFirst { get; set; } = false;
        public bool HorizontalMembers { get; set; } = false;
        public int IconSize { get; set; } = 24;
        public double IconShadow { get; set; } = 1; // ミュートアイコンの影の大きさ(px)
        public int ChatHeight { get; set; } = 320;
        public int Spacing { get; set; } = 8;
        public bool VoiceCollapsed { get; set; }
        public bool ChatCollapsed { get; set; }

        // 通知
        public bool Notifications { get; set; } = true;
        public bool NotifyJoin { get; set; } = true;
        public bool NotifyLeave { get; set; } = true;
        public bool NotifyMessage { get; set; } = true;
        public bool NotifyTitle { get; set; } = true;
        public int NotifySeconds { get; set; } = 5;

        // アニメーション
        public bool Animations { get; set; } = true;
        public int AnimationSpeed { get; set; } = 1;
        public int AnimationMs { get; set; } = 250;
        public bool SimpleStyle { get; set; }
        public bool SpeakingPulse { get; set; } = true;

        // アニメーションの個別設定（Animations が false ならすべて停止）
        public bool AnimJoin { get; set; } = true;
        public bool AnimLeave { get; set; } = true;
        public bool AnimMessage { get; set; } = true;
        public bool AnimToastIn { get; set; } = true;
        public bool AnimToastOut { get; set; } = true;
        public bool AnimExpand { get; set; } = true;

        // 文字サイズ（0 は本体の文字サイズに合わせる）
        public int TitleSize { get; set; }
        public int VoiceTitleSize { get; set; }
        public int ChatTitleSize { get; set; }
        public int BodySize { get; set; }
        public int NameSize { get; set; }
        public int TimeSize { get; set; }

        /// <summary>実際に使う文字サイズ。10～24の偶数にそろえる。</summary>
        public static int FontSize(int value)
        {
            if (value <= 0) value = Framework.Settings.Instance.FontSetting.FontSize;

            return Math.Max(10, Math.Min(24, value / 2 * 2));
        }

        /// <summary>表示の設定だけを初期値に戻す。接続情報と選んだチャンネルは残す。</summary>
        public DiscordConfig Defaults()
        {
            return new DiscordConfig { ClientId = ClientId, LoggedOut = LoggedOut, ChatChannels = ChatChannels };
        }

        private static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SidebarDiagnostics"); }
        }

        private static string ConfigFile { get { return Path.Combine(Folder, "discord.json"); } }
        private static string TokenFile { get { return Path.Combine(Folder, "discord.token"); } }

        public static DiscordConfig Load()
        {
            try
            {
                return JsonConvert.DeserializeObject<DiscordConfig>(File.ReadAllText(ConfigFile)) ?? new DiscordConfig();
            }
            catch (Exception)
            {
                return new DiscordConfig();
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ConfigFile, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        // トークンはWindowsのDPAPIで暗号化し、このユーザーだけが復号できるようにする
        public static string LoadToken()
        {
            try
            {
                byte[] _plain = ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(_plain);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void SaveToken(string token)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
        }

        public static void DeleteToken()
        {
            File.Delete(TokenFile);
        }
    }
}
