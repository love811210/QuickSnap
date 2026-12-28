using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    public static partial class Tests
    {
        /// Uses a stand-in server on this computer, so Google's limit is not used up by testing.
        static void TranslateTest()
        {
            Glass.Install(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown });
            int hits = 0, code = 200; string query = null, form = null, reply = "[[[\"第一句。\",\"One.\",null],[\"\\n第二句「引號」\",\"Two\",null],[null,null,\"pinyin\"]],null,\"en\"]";
            HttpListener srv = new HttpListener(); srv.Prefixes.Add("http://localhost:48917/"); srv.Start();
            Thread th = new Thread(delegate()
            {
                try
                {
                    while (true)
                    {
                        HttpListenerContext c = srv.GetContext(); hits++; query = c.Request.Url.Query; form = new StreamReader(c.Request.InputStream).ReadToEnd();
                        byte[] b = Encoding.UTF8.GetBytes(reply); c.Response.StatusCode = code; c.Response.ContentType = "application/json; charset=utf-8"; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
                    }
                }
                catch (Exception) { }
            }); th.IsBackground = true; th.Start();
            string real = Translator.Endpoint; Translator.Endpoint = "http://localhost:48917/t";

            Check(Await(Translator.Run("One.\r\nTwo", "auto")) == "第一句。\r\n第二句「引號」", "多句譯文正確接回並保留換行");
            Check(query.Contains("tl=zh-TW") && !query.Contains("One") && form.StartsWith("q=One."), "文字放在加密內容，不放在網址");
            Await(Translator.Run("One.\nTwo", "auto")); Check(hits == 1, "相同文字不重複送出");
            Check(Translator.Resolve("auto", "這個 API 的 timeout 要設定") == "en" && Translator.Resolve("auto", "今日は天気がいい") == "zh-TW" && Translator.Resolve("auto", "안녕하세요") == "zh-TW" && Translator.Resolve("ja", "你好") == "ja", "自動判斷翻譯方向");
            Check(Fail("limit").Length == 0, "正常時沒有錯誤");
            code = 429; string m = Fail("a"); Check(m.Contains("限制") && hits == 3, "被限制時清楚說明，且不自動重送：" + m);
            code = 500; Check(Fail("b").Contains("500"), "服務故障有說明"); code = 200; reply = "<html>oops</html>"; Check(Fail("c").Contains("改版"), "回應格式改變有說明");
            Check(Fail(new string('x', 5001)).Contains("太長"), "過長文字有說明");
            Check(Translator.WebAddress("A & B?\n中", "auto").EndsWith("text=A%20%26%20B%3F%0A%E4%B8%AD"), "網頁翻譯連結正確編碼");

            reply = "[[[\"歡迎使用這個程式。請先閱讀說明，再按下開始。\",\"x\"]],null,\"en\"]";
            TranslateWindow w = new TranslateWindow("Welcome to this program. Please read the instructions first, then press start.") { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
            w.Show(); Spin(600); Check(w.Result.StartsWith("歡迎") && w.Status == "由 Google 翻譯", "翻譯視窗顯示結果"); Snapshot((FrameworkElement)w.Content, 590, 490, "t1.png"); w.Close();
            code = 429; w = new TranslateWindow("Another text") { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false }; w.Show(); Spin(600); Check(w.Result == "" && w.Status.Contains("限制"), "翻譯視窗顯示限制訊息"); Snapshot((FrameworkElement)w.Content, 590, 490, "t2.png"); w.Close();
            // Translation inside the screenshot.
            code = 200; BitmapSource desk = Page(); Overlay o = Open(desk, Mode.Translate);
            int n = Ocr.Paragraphs(Await(Ocr.Recognize(new CroppedBitmap(desk, new Int32Rect(300, 150, 900, 560)), true))).Count; Check(n == 5, "段落數正確 " + n);
            string[] zh = { "系統更新", "安裝更新之前，請先儲存所有檔案並關閉其他程式。更新期間電腦可能會重新啟動數次，請勿關閉電源。", "剩餘時間：12 分鐘", "取消", "立即安裝" };
            reply = "[[[\"" + string.Join("\\n", zh) + "\",\"x\"]],null,\"en\"]"; Drag(o, 300, 150, 1200, 710); Spin(1500);
            Check(result == null && o.Translated && o.Note.Contains("繁體中文"), "Alt+5：放開滑鼠後直接在圖上換成譯文 " + o.Note); Snapshot(o.Root, MW / 1.5, MH / 1.5, "t3.png");
            int sent = hits; byte[] a1 = Px(o.Render(), 0, 0, 900, 560), orig = Px(desk, 300, 150, 900, 560); o.Translate(false); Check(!o.Translated && System.Linq.Enumerable.SequenceEqual(Px(o.Render(), 0, 0, 900, 560), orig), "再按一次還原成原圖");
            o.Translate(false); Check(o.Translated && hits == sent && !System.Linq.Enumerable.SequenceEqual(a1, orig) && System.Linq.Enumerable.SequenceEqual(Px(o.Render(), 0, 0, 900, 560), a1), "再切回譯文不重新送出，複製的圖含譯文");
            o.Finish("copy"); Check(result == "copy", "翻譯後可直接複製");
            o = Open(desk, Mode.Snap); o.Select(new Rect(300, 150, 900, 560)); reply = "[[[\"只有一段\",\"x\"]],null,\"en\"]"; App.Cfg.Target = "ja"; o.Translate(true); Spin(1500); Check(!o.Translated && o.Note.Contains("段落"), "段落對不上時不亂蓋圖");
            code = 429; App.Cfg.Target = "ko"; o.Translate(true); Spin(1500); Check(!o.Translated && o.Note.Contains("限制"), "被限制時在工具列說明"); Snapshot(o.Root, MW / 1.5, MH / 1.5, "t4.png");
            App.Cfg.Target = "auto"; o.Finish("translate"); Check(result == "translate", "可改開文字視窗");
            // Nothing outside the button, box or tag may change, even when the reader's box sticks out.
            foreach (string kind in new[] { "tag", "border", "gradient" })
            {
                DrawingVisual v = new DrawingVisual(); Rect tag = new Rect(100, 60, 120, 28);
                using (DrawingContext dc = v.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 400, 150));
                    if (kind == "border") dc.DrawRectangle(Brushes.White, new Pen(Brushes.Black, 1), new Rect(100.5, 60.5, 119, 27)); else dc.DrawRectangle(kind == "tag" ? (Brush)Brushes.SeaGreen : new LinearGradientBrush(Colors.Navy, Colors.Purple, 0), null, tag);
                    dc.DrawText(new FormattedText("Download", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 22, kind == "border" ? Brushes.Black : Brushes.White, 1.0), new Point(110, 58));
                }
                RenderTargetBitmap rt = new RenderTargetBitmap(400, 150, 96, 96, PixelFormats.Pbgra32); rt.Render(v); BitmapSource src = new FormatConvertedBitmap(rt, PixelFormats.Bgr32, null, 0);
                double stick = kind == "tag" ? 4 : 0; TextLine line = new TextLine { Text = "Download", L = 110 - stick * 3.5, R = 211 + stick * 3.5, T = 65 - stick * 2, B = 83 + stick * 2, LineH = 18 }; line.Lines = new List<TextLine> { line };
                Drawing cover = Cover.Build(src, new Rect(0, 0, 400, 150), new List<TextLine> { line }, "下載");
                v = new DrawingVisual(); using (DrawingContext dc = v.RenderOpen()) { dc.DrawImage(src, new Rect(0, 0, 400, 150)); dc.DrawDrawing(cover); } rt = new RenderTargetBitmap(400, 150, 96, 96, PixelFormats.Pbgra32); rt.Render(v);
                byte[] was = Px(src, 0, 0, 400, 150), now = Px(new FormatConvertedBitmap(rt, PixelFormats.Bgr32, null, 0), 0, 0, 400, 150); int spill = 0; Rect inner = kind == "border" ? new Rect(101, 61, 118, 26) : tag;
                for (int y = 0; y < 150; y++) for (int x = 0; x < 400; x++) { int q = (y * 400 + x) * 4; bool same = was[q] == now[q] && was[q + 1] == now[q + 1] && was[q + 2] == now[q + 2]; if (!same && !(x >= inner.Left && x < inner.Right && y >= inner.Top && y < inner.Bottom)) spill++; }
                SavePng(rt, "spill-" + kind + ".png"); Check(spill == 0, "填色不超出原本範圍：" + kind + " " + spill);
            }
            srv.Stop(); Check(Fail("d").Contains("網路"), "斷線有說明"); Translator.Endpoint = real;

            uint mod, vk; Hotkey.Parse(new Settings().KeyTrans, out mod, out vk); bool free = Native.RegisterHotKey(IntPtr.Zero, 78, mod, vk); Native.UnregisterHotKey(IntPtr.Zero, 78); Check(free, "Alt+5 沒有被佔用");
        }
        static BitmapSource Page()
        {
            DrawingVisual v = new DrawingVisual(); Func<string, double, Brush, FormattedText> f = (t, s, b) => new FormattedText(t, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), s, b, 1.0);
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(Brushes.SlateGray, null, new Rect(0, 0, MW, MH)); dc.DrawRectangle(Brushes.White, null, new Rect(300, 150, 900, 560));
                dc.DrawText(f("System Update", 40, Brushes.Navy), new Point(340, 180));
                FormattedText p = f("Please save all files and close other programs before installing the update. Your computer may restart several times during the update. Do not turn off the power.", 26, Brushes.Black); p.MaxTextWidth = 800; dc.DrawText(p, new Point(340, 280));
                dc.DrawText(f("Time left: 12 minutes", 26, Brushes.DarkRed), new Point(340, 480));
                dc.DrawRectangle(Brushes.Gainsboro, null, new Rect(720, 600, 180, 60)); dc.DrawText(f("Cancel", 26, Brushes.Black), new Point(770, 612));
                dc.DrawRectangle(Brushes.RoyalBlue, null, new Rect(940, 600, 220, 60)); dc.DrawText(f("Install now", 26, Brushes.White), new Point(985, 612));
            }
            RenderTargetBitmap r = new RenderTargetBitmap(MW, MH, 96, 96, PixelFormats.Pbgra32); r.Render(v);
            BitmapSource o = new WriteableBitmap(new FormatConvertedBitmap(r, PixelFormats.Bgr32, null, 0)); o.Freeze(); return o;
        }
        /// A page with the layouts that are hard to replace. Chinese or English, translated by the real service.
        static void LookTest(bool zh)
        {
            Glass.Install(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }); DrawingVisual v = new DrawingVisual(); Random rnd = new Random(1);
            Action<DrawingContext, string, double, double, double, Brush, bool, double, bool> put = (dc, s, x, y, z, b, bold, max, mid) => { FormattedText f = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(zh ? "Microsoft JhengHei UI" : "Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), z, b, 1.0); if (max > 0) f.MaxTextWidth = max; if (mid) f.TextAlignment = TextAlignment.Center; dc.DrawText(f, new Point(x, y)); };
            Func<string, string, string> t = (e, c) => zh ? c : e;
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, MW, MH)); dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, MW, 44));
                string[] menu = zh ? new[] { "檔案", "編輯", "檢視", "說明" } : new[] { "File", "Edit", "View", "Help" }; for (int i = 0; i < 4; i++) put(dc, menu[i], 24 + i * 90, 9, 20, Brushes.Black, false, 0, false);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(90, 40, 160), Color.FromRgb(240, 120, 90), 0), null, new Rect(0, 44, MW, 180));
                put(dc, t("Welcome to the new version", "歡迎使用全新版本"), 0, 76, 48, Brushes.White, true, MW, true); put(dc, t("Everything you need to work faster, in one place.", "把工作需要的功能，全部集中在同一個地方。"), 0, 150, 24, Brushes.White, false, MW, true);
                put(dc, t("Privacy", "隱私權"), 40, 250, 30, Brushes.Black, true, 0, false); put(dc, t("Your files stay on this computer. We never upload pictures, and you can delete the history at any time in the settings.", "你的檔案只會留在這台電腦上。我們不會上傳任何圖片，而且你可以隨時在設定裡刪除所有的歷史紀錄。"), 40, 300, 20, Brushes.DimGray, false, 480, false);
                put(dc, t("Performance", "效能"), 620, 250, 30, Brushes.Black, true, 0, false); put(dc, t("Recording uses the graphics card, so your games and videos keep running smoothly while you capture the screen.", "錄影時會使用顯示卡處理，因此在你擷取畫面的同時，遊戲和影片仍然可以順暢地執行。"), 620, 300, 20, Brushes.DimGray, false, 480, false);
                dc.DrawRoundedRectangle(Brushes.RoyalBlue, null, new Rect(40, 450, 240, 56), 8, 8); put(dc, t("Get started", "立即開始"), 40, 463, 22, Brushes.White, true, 240, true);
                dc.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.Gray, 2), new Rect(310, 450, 200, 56), 8, 8); put(dc, t("Learn more", "了解更多"), 310, 463, 22, Brushes.Black, false, 200, true);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 32, 38)), null, new Rect(1180, 224, 620, 776)); string[] dark = zh ? new[] { "通知設定", "接收新訊息時播放音效", "電池電量不足時提醒我", "每週寄送使用報告", "上次更新：昨天" } : new[] { "Notifications", "Play a sound for new messages", "Remind me when the battery is low", "Send a weekly usage report", "Last updated: yesterday" };
                for (int i = 0; i < 5; i++) { put(dc, dark[i], 1260, 260 + i * 60, i == 0 ? 26 : 18, i == 4 ? Brushes.Gray : Brushes.White, i == 0, 0, false); if (i > 0 && i < 4) dc.DrawEllipse(Brushes.MediumSeaGreen, null, new Point(1226, 273 + i * 60), 11, 11); }
                string[,] tb = zh ? new[,] { { "名稱", "狀態", "大小" }, { "年度報告", "已完成", "12 MB" }, { "會議錄影", "上傳中", "340 MB" } } : new[,] { { "Name", "Status", "Size" }, { "Annual report", "Finished", "12 MB" }, { "Meeting recording", "Uploading", "340 MB" } };
                for (int r = 0; r < 3; r++) { for (int c = 0; c < 3; c++) put(dc, tb[r, c], 50 + c * 250, 550 + r * 46, 20, Brushes.Black, r == 0, 0, false); dc.DrawLine(new Pen(Brushes.Silver, 1), new Point(40, 588.5 + r * 46), new Point(760, 588.5 + r * 46)); }
                for (int i = 0; i < 60; i++) dc.DrawEllipse(new SolidColorBrush(Color.FromRgb((byte)rnd.Next(20, 80), (byte)rnd.Next(60, 120), (byte)rnd.Next(60, 130))), null, new Point(40 + rnd.Next(1080), 730 + rnd.Next(240)), 90, 60);
                put(dc, t("Travel further this summer", "今年夏天，走得更遠"), 90, 790, 42, Brushes.White, true, 0, false); put(dc, t("Book before June and save on every trip.", "六月前預訂，每趟旅程都有優惠。"), 90, 860, 24, Brushes.White, false, 0, false);
            }
            RenderTargetBitmap rt = new RenderTargetBitmap(MW, MH, 96, 96, PixelFormats.Pbgra32); rt.Render(v); BitmapSource page = new WriteableBitmap(new FormatConvertedBitmap(rt, PixelFormats.Bgr32, null, 0)); page.Freeze();
            Overlay o = Open(page, Mode.Snap); o.Select(new Rect(0, 0, MW, MH)); System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew(); o.Translate(true); while (o.Note == "翻譯中…" && sw.ElapsedMilliseconds < 20000) Spin(50);
            Console.WriteLine(o.Note + " " + sw.ElapsedMilliseconds + " ms"); SavePng(page, zh ? "look-zh0.png" : "look-en0.png"); if (o.Translated) SavePng(o.Render(), zh ? "look-zh.png" : "look-en.png"); Check(o.Translated, "各種版面"); o.Finish("cancel");
        }
        static string Fail(string text) { try { Await(Translator.Run(text, "auto")); return ""; } catch (AggregateException e) { return e.InnerException is TranslateException ? e.InnerException.Message : "UNEXPECTED " + e.InnerException; } }

        /// One real request: picture -> text -> Google.
        static void LiveTest()
        {
            Glass.Install(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown });
            Overlay o = Open(Page(), Mode.Translate); Drag(o, 300, 150, 1200, 710); for (int i = 0; i < 60 && o.Note == "翻譯中…"; i++) Spin(250);
            Console.WriteLine(o.Note); Snapshot(o.Root, MW / 1.5, MH / 1.5, "live.png"); Check(o.Translated, "用真的 Google 在圖上翻譯"); o.Finish("cancel");
        }
    }
}
