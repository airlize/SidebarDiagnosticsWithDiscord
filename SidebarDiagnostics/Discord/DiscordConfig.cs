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
        public string ClientId { get; set; }
        public int ChatCount { get; set; } = 30;
        public Dictionary<string, string> ChatChannels { get; set; } = new Dictionary<string, string>();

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
