using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SidebarDiagnostics.Discord
{
    /// <summary>本文中のURLの検出と、安全な開き方。</summary>
    internal static class DiscordLinks
    {
        // URLに使える半角文字だけを対象にし、直後の日本語を巻き込まない
        private static readonly Regex PATTERN = new Regex(@"https?://[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>本文を順番どおりに分割する。Value が null の部分は通常の文章。</summary>
        public static List<KeyValuePair<string, Uri>> Split(string text)
        {
            List<KeyValuePair<string, Uri>> _parts = new List<KeyValuePair<string, Uri>>();
            int _done = 0;

            foreach (Match _match in PATTERN.Matches(text))
            {
                string _url = Trim(_match.Value);
                Uri _uri;

                if (!Uri.TryCreate(_url, UriKind.Absolute, out _uri) || !IsSafe(_uri)) continue;

                if (_match.Index > _done) _parts.Add(new KeyValuePair<string, Uri>(text.Substring(_done, _match.Index - _done), null));

                _parts.Add(new KeyValuePair<string, Uri>(_url, _uri));
                _done = _match.Index + _url.Length;
            }

            if (_done < text.Length) _parts.Add(new KeyValuePair<string, Uri>(text.Substring(_done), null));

            return _parts;
        }

        // 文末の句読点や、文章側の閉じかっこはURLに含めない
        private static string Trim(string url)
        {
            while (url.Length > 0)
            {
                char _last = url[url.Length - 1];

                if (".,;:!?'".IndexOf(_last) >= 0 ||
                    (_last == ')' && Count(url, ')') > Count(url, '(')) ||
                    (_last == ']' && Count(url, ']') > Count(url, '[')))
                {
                    url = url.Substring(0, url.Length - 1);
                }
                else
                {
                    break;
                }
            }

            return url;
        }

        private static int Count(string text, char value)
        {
            return text.Split(value).Length - 1;
        }

        // http/httpsのみ。「公式サイト@偽サイト」のような紛らわしい形式は除く
        private static bool IsSafe(Uri uri)
        {
            return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0 && uri.UserInfo.Length == 0;
        }

        public static void Fill(TextBlock block, string text, Brush linkColor)
        {
            foreach (KeyValuePair<string, Uri> _part in Split(text))
            {
                if (_part.Value == null)
                {
                    block.Inlines.Add(new Run(_part.Key));
                    continue;
                }

                Uri _uri = _part.Value;
                Hyperlink _link = new Hyperlink(new Run(_part.Key)) { Foreground = linkColor, ToolTip = _uri.AbsoluteUri };
                _link.Click += (s, e) => Launch(_uri.AbsoluteUri);
                block.Inlines.Add(_link);
            }
        }

        // このアプリは管理者権限で動くため、直接起動するとブラウザまで管理者権限になる。
        // ショートカットを作ってエクスプローラーに開かせ、通常の権限で起動する。
        public static void Launch(string url)
        {
            try
            {
                string _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SidebarDiagnostics");
                string _file = Path.Combine(_folder, "link.url");

                Directory.CreateDirectory(_folder);
                File.WriteAllText(_file, "[InternetShortcut]\r\nURL=" + url + "\r\n");

                Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + _file + "\"");
            }
            catch (Exception e)
            {
                MessageBox.Show("開けませんでした: " + e.Message, "Discord");
            }
        }
    }
}
