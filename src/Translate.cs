using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickSnap
{
    /// <summary>A failure with a message that can be shown to the user as it is.</summary>
    public class TranslateException : Exception { public TranslateException(string m) : base(m) { } }

    /// <summary>
    /// Google's free, unofficial endpoint. It limits how often it can be used, so every translation is a
    /// single request, repeated text is answered from memory, and failures are never retried automatically.
    /// </summary>
    public static class Translator
    {
        public const int MaxLength = 5000;
        public static string Endpoint = "https://translate.googleapis.com/translate_a/single";
        public static readonly string[][] Languages =
        {
            new[] { "auto", "自動（外文→中文，中文→英文）" }, new[] { "zh-TW", "繁體中文" }, new[] { "en", "英文" }, new[] { "ja", "日文" }, new[] { "ko", "韓文" },
            new[] { "zh-CN", "簡體中文" }, new[] { "vi", "越南文" }, new[] { "th", "泰文" }, new[] { "id", "印尼文" }, new[] { "fr", "法文" }, new[] { "de", "德文" }, new[] { "es", "西班牙文" }
        };
        static readonly HttpClient http = Client();
        static readonly Dictionary<string, string> cache = new Dictionary<string, string>();

        static HttpClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            return new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        }

        public static string Resolve(string target, string text)
        {
            if (target != "auto") return target;
            int han = 0, other = 0, latin = 0;
            foreach (char c in text)
            {
                if (c >= 0x4E00 && c <= 0x9FFF) han++;
                else if ((c >= 0x3040 && c <= 0x30FF) || (c >= 0xAC00 && c <= 0xD7AF)) other++; // kana, hangul
                else if (char.IsLetter(c)) latin++;
            }
            // One Chinese character carries about as much as a short word, so mixed text counts as Chinese early.
            return other == 0 && han * 3 > latin ? "en" : "zh-TW";
        }

        public static async Task<string> Run(string text, string target)
        {
            text = text.Replace("\r\n", "\n").Trim();
            if (text.Length == 0) return "";
            if (text.Length > MaxLength) throw new TranslateException("文字太長（" + text.Length + " 字），一次最多翻譯 " + MaxLength + " 字，請分段處理。");
            string to = Resolve(target, text), key = to + "\n" + text, hit;
            if (cache.TryGetValue(key, out hit)) return hit;

            string body;
            try
            {
                // The text travels in the encrypted request body, not in the address.
                FormUrlEncodedContent form = new FormUrlEncodedContent(new Dictionary<string, string> { { "q", text } });
                using (HttpResponseMessage r = await http.PostAsync(Endpoint + "?client=gtx&sl=auto&dt=t&tl=" + to, form))
                {
                    if ((int)r.StatusCode == 429) throw new TranslateException("Google 暫時限制了免費翻譯的次數，請稍後再試，或到文字視窗按「用網頁翻譯」。");
                    if (!r.IsSuccessStatusCode) throw new TranslateException("翻譯服務目前無法使用（代碼 " + (int)r.StatusCode + "），可以到文字視窗按「用網頁翻譯」。");
                    body = await r.Content.ReadAsStringAsync();
                }
            }
            catch (HttpRequestException) { throw new TranslateException("無法連上翻譯服務，請檢查網路連線。"); }
            catch (TaskCanceledException) { throw new TranslateException("翻譯服務沒有回應，請稍後再試。"); }

            string result = Parse(body).Replace("\n", "\r\n");
            if (cache.Count > 200) cache.Clear();
            cache[key] = result;
            return result;
        }

        /// <summary>The reply is [[["translated","original",...],...],...]: one entry per sentence.</summary>
        static string Parse(string json)
        {
            try
            {
                IList root = (IList)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
                StringBuilder sb = new StringBuilder();
                foreach (object part in (IList)root[0]) { IList p = part as IList; if (p != null && p.Count > 0 && p[0] != null) sb.Append((string)p[0]); }
                if (sb.Length > 0) return sb.ToString();
            }
            catch (Exception) { }
            throw new TranslateException("看不懂翻譯服務的回應，它可能已經改版。可以到文字視窗按「用網頁翻譯」。");
        }

        public static string Name(string code) { return Languages.First(l => l[0] == code)[1]; }

        public static string WebAddress(string text, string target)
        {
            text = text.Trim(); if (text.Length > 1500) text = text.Substring(0, 1500); // browsers limit the address length
            return "https://translate.google.com/?sl=auto&tl=" + Resolve(target, text) + "&op=translate&text=" + Uri.EscapeDataString(text);
        }
    }

    public class TranslateWindow : Window
    {
        readonly TextBox source, result = Ui.TextArea(""); readonly TextBlock status = new TextBlock();
        readonly Button copy; int request;

        public TranslateWindow(string text)
        {
            Ui.Dress(this, "翻譯"); Width = 600; Height = 520; MinWidth = 520; MinHeight = 320;
            Grid g = new Grid { Margin = new Thickness(14) };
            foreach (GridLength h in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1.2, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });

            source = Ui.TextArea(text); result.IsReadOnly = true; Grid.SetRow(result, 2);
            DockPanel mid = new DockPanel { Margin = new Thickness(0, 10, 0, 10) }; Grid.SetRow(mid, 1);
            Button lang = null; lang = Ui.Push(Current[1] + "　▾", false, delegate
            {
                Ui.OpenMenu(lang, m => { foreach (string[] l in Translator.Languages) { string[] x = l; Ui.Choice(m, l[1], l == Current, delegate { App.Cfg.Target = x[0]; App.Cfg.Save(); lang.Content = x[1] + "　▾"; Go(); }); } });
            });
            Button again = Ui.Push("重新翻譯", false, Go); DockPanel.SetDock(again, Dock.Right);
            TextBlock to = new TextBlock { Text = "翻譯成", VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
            mid.Children.Add(again); mid.Children.Add(to); mid.Children.Add(lang); lang.HorizontalAlignment = HorizontalAlignment.Left;

            DockPanel foot = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; Grid.SetRow(foot, 3);
            copy = Ui.Push("複製譯文", true, delegate { App.SetText(result.Text); copy.Content = "已複製"; }); DockPanel.SetDock(copy, Dock.Right);
            Button web = Ui.Push("用網頁翻譯", false, delegate { Process.Start(Translator.WebAddress(source.Text, Target)); }); DockPanel.SetDock(web, Dock.Right);
            status.VerticalAlignment = VerticalAlignment.Center; status.TextWrapping = TextWrapping.Wrap; status.FontSize = 12;
            foot.Children.Add(copy); foot.Children.Add(web); foot.Children.Add(status);

            foreach (UIElement e in new UIElement[] { source, mid, result, foot }) g.Children.Add(e);
            Content = g;
            PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { e.Handled = true; Go(); }
            };
            Go();
        }

        static string[] Current { get { return Translator.Languages[Math.Max(0, Array.FindIndex(Translator.Languages, l => l[0] == App.Cfg.Target))]; } }
        static string Target { get { return Current[0]; } }
        public string Result { get { return result.Text; } }
        public string Status { get { return status.Text; } }

        async void Go()
        {
            int mine = ++request; result.Text = ""; copy.IsEnabled = false; copy.Content = "複製譯文"; status.Foreground = Ui.Soft; status.Text = "翻譯中…";
            string text, note; bool ok = false;
            try { text = await Translator.Run(source.Text, Target); note = "由 Google 翻譯"; ok = true; }
            catch (TranslateException ex) { text = ""; note = ex.Message; }
            catch (Exception ex) { text = ""; note = "翻譯失敗：" + ex.Message; }
            if (mine != request) return; // a newer request has replaced this one
            result.Text = text; copy.IsEnabled = text.Length > 0; status.Text = note; status.Foreground = ok ? Ui.Soft : Brushes.Orange;
        }
    }
}
