using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace QuickSnap
{
    public static partial class Tests
    {
        static int fails, fpsWanted = 30;
        static string outDir;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

        [STAThread]
        public static int Main(string[] a)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            outDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "out"); Directory.CreateDirectory(outDir);
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                if (a[0] == "trans") TranslateTest(); else if (a[0] == "live") LiveTest(); else if (a[0] == "look" || a[0] == "lookzh") LookTest(a[0] == "lookzh"); else if (a[0] == "ocr") OcrTest();
                else if (a[0] == "rec") RecTest(false);
                else if (a[0] == "broken") BrokenTest();
                else if (a[0] == "full60") { fpsWanted = 60; try { RecTest(true); } finally { File.Delete(Path.Combine(outDir, "full.mp4")); } }
                else if (a[0] == "full") { try { RecTest(true); } finally { File.Delete(Path.Combine(outDir, "full.mp4")); } }
                else RunUi(a[0]);
            }
            catch (Exception ex) { Console.WriteLine("FAIL  " + ex); fails++; }
            return fails;
        }
        static partial void RunUi(string name);

        static T Await<T>(Task<T> t)
        {
            DispatcherFrame f = new DispatcherFrame();
            t.ContinueWith(delegate { f.Continue = false; });
            Dispatcher.PushFrame(f); return t.Result;
        }
        static void Spin(int ms)
        {
            DispatcherFrame f = new DispatcherFrame();
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
        }
        static void SavePng(BitmapSource b, string name)
        {
            PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
            using (FileStream f = File.Create(Path.Combine(outDir, name))) e.Save(f);
        }

        static BitmapSource TextImage(string[] lines, double size, int w)
        {
            DrawingVisual v = new DrawingVisual(); double y = 12;
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, 24 + lines.Length * size * 1.6));
                foreach (string l in lines)
                {
                    dc.DrawText(new FormattedText(l, CultureInfo.GetCultureInfo("zh-TW"), FlowDirection.LeftToRight, new Typeface("Microsoft JhengHei"), size, Brushes.Black, 1.0), new Point(12, y));
                    y += size * 1.6;
                }
            }
            RenderTargetBitmap r = new RenderTargetBitmap(w, (int)(24 + lines.Length * size * 1.6), 96, 96, PixelFormats.Pbgra32);
            r.Render(v); r.Freeze(); return r;
        }

        static void OcrTest()
        {
            string[] zh = { "今天天氣很好我們一起去公園散步順便買一杯咖啡", "然後回家整理照片並且把重要的文件存到電腦裡面", "最後記得關燈。", "", "第二段從這裡開始，內容比較短。" };
            List<TextLine> l = Await(Ocr.Recognize(TextImage(zh, 20, 500)));
            string m = Ocr.Merge(l); Console.WriteLine(m);
            string[] p = m.Split(new[] { "\r\n" }, StringSplitOptions.None);
            Check(p.Length == 2, "中文：三行換行合併成一段，空行分成兩段");
            Check(m.Contains("買一杯咖啡然後回家"), "中文：接續處沒有多餘空格");

            string[] en = { "The quick brown fox jumps over the lazy dog and", "then it runs back into the forest before the sun", "goes down.", "", "Total price: 1280 USD" };
            m = Ocr.Merge(Await(Ocr.Recognize(TextImage(en, 18, 460)))); Console.WriteLine(m);
            Check(m.Contains("dog and then it runs"), "英文：合併時補上空格");
            Check(m.Contains("\r\nTotal price: 1280 USD"), "英文：新段落保留換行");

            Check(Ocr.Tidy("PIease CIick AI In I") == "Please Click AI In I", "修正英文常見錯字"); Check(Ocr.MostlyLatin("Click 按 the button below to go") && !Ocr.MostlyLatin("這個 API 很慢"), "判斷英文內容");
            string[] list = { "1. 蘋果", "2. 香蕉", "3. 橘子" };
            m = Ocr.Merge(Await(Ocr.Recognize(TextImage(list, 20, 200)))); Console.WriteLine(m);
            Check(m.Split('\n').Length == 3, "清單：每一項維持獨立一行");
        }

        static void RecTest(bool full)
        {
            MonitorInfo mon = Native.MonitorAt(new POINT());
            Window win = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Width = 300, Height = 200, Left = 0, Top = 0 };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            Color[] cs = { Color.FromRgb(220, 30, 30), Color.FromRgb(30, 200, 30), Color.FromRgb(30, 30, 220), Color.FromRgb(240, 240, 240) };
            for (int i = 0; i < 4; i++) { Border b = new Border { Background = new SolidColorBrush(cs[i]) }; Grid.SetColumn(b, i % 2); Grid.SetRow(b, i / 2); g.Children.Add(b); }
            win.Content = g; win.Show();
            RECT r = new RECT { Left = mon.Bounds.Left + 40, Top = mon.Bounds.Top + 40, Right = mon.Bounds.Left + 681, Bottom = mon.Bounds.Top + 401 };
            Native.Place(win, r.Left, r.Top, r.W, r.H);
            if (full) r = mon.Bounds;
            Spin(500);

            string path = Path.Combine(outDir, full ? "full.mp4" : "rec.mp4");
            System.Media.SoundPlayer tone = null;
            if (!full) { tone = new System.Media.SoundPlayer(Tone()); tone.Play(); }
            Recorder rec = new Recorder(r, path, fpsWanted, !full, false);
            TimeSpan cpu0 = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime; rec.Start(); Spin(2000);
            if (!full) { rec.TogglePause(); Spin(1500); rec.TogglePause(); }
            Spin(2000);
            rec.Stop(); rec.Wait(); win.Close();
            if (rec.Error != null) throw rec.Error;
            double sec = rec.Elapsed.TotalSeconds;
            Console.WriteLine("cpu cores used {0:F2} of {1}", (System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu0).TotalSeconds / sec, Environment.ProcessorCount);
            Console.WriteLine("size {0}x{1} hw={2} gpu={8} frames={3} sec={4:F2} fps={5:F1} file={6} KB warn={7}", rec.OutW, rec.OutH, rec.Hardware, rec.Frames, sec, rec.Frames / sec, new FileInfo(path).Length / 1024, rec.Warning, rec.UsedGpu);
            Check(rec.Frames / sec > fpsWanted * 0.9, "錄影維持約 " + fpsWanted + " fps");

            MediaClip clip = Await(Task.Run(async delegate { return await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(path).Go()).Go(); }));
            PlayerColors(path, full ? 40 : 0, (double)rec.OutW / (r.Right - r.Left), rec.OutW, rec.OutH);
            VideoEncodingProperties vp = clip.GetVideoEncodingProperties();
            Check(vp.Width == rec.OutW && vp.Height == rec.OutH, "影片尺寸 " + vp.Width + "x" + vp.Height);
            Check(Math.Abs(clip.OriginalDuration.TotalSeconds - sec) < 0.3, "影片長度 " + clip.OriginalDuration.TotalSeconds.ToString("F2") + " 秒（暫停時間不計入）");

            BitmapSource shot = Await(Task.Run(async delegate
            {
                MediaComposition comp = new MediaComposition(); comp.Clips.Add(clip);
                using (Windows.Graphics.Imaging.ImageStream s = await comp.GetThumbnailAsync(TimeSpan.FromSeconds(1), rec.OutW, rec.OutH, VideoFramePrecision.NearestFrame).Go())
                { Windows.Storage.Streams.DataReader dr = new Windows.Storage.Streams.DataReader(s.GetInputStreamAt(0)); { Windows.Foundation.IAsyncOperation<uint> lo = dr.LoadAsync((uint)s.Size); await lo.Go(); } byte[] raw = new byte[s.Size]; dr.ReadBytes(raw);
                  BitmapFrame f = BitmapFrame.Create(new MemoryStream(raw), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); WriteableBitmap wb = new WriteableBitmap(new FormatConvertedBitmap(f, PixelFormats.Bgr32, null, 0)); wb.Freeze(); return (BitmapSource)wb; }
            }));
            double kk = (double)rec.OutW / (r.Right - r.Left); int o0 = full ? 40 : 0;
            // the full-screen frame shows the desktop, so it is never written to disk
            {
                if (!full) SavePng(shot, "rec-frame.png");
                int[,] at = { { 100, 60 }, { 500, 60 }, { 100, 300 }, { 500, 300 } }; bool ok = true;
                for (int i = 0; i < 4; i++)
                {
                    byte[] px = new byte[4];
                    new FormatConvertedBitmap(shot, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect((int)((at[i, 0] + o0) * kk), (int)((at[i, 1] + o0) * kk), 1, 1), px, 4, 0);
                    Console.WriteLine("  color {0} -> {1},{2},{3}", cs[i], px[2], px[1], px[0]);
                    if (Math.Abs(px[2] - cs[i].R) > 14 || Math.Abs(px[1] - cs[i].G) > 14 || Math.Abs(px[0] - cs[i].B) > 14) ok = false;
                }
                if (!full) Check(ok, "畫面方向與顏色正確");
                if (!full) Check(Peak(path) > 200, "系統聲音有錄進影片");
            }
        }

        /// Decodes through the normal Windows player instead of the thumbnail service.
        static void PlayerColors(string f, int off, double k, int w, int h)
        {
            MediaPlayer m = new MediaPlayer(); m.ScrubbingEnabled = true; m.IsMuted = true; m.Open(new Uri(f)); m.Position = TimeSpan.FromSeconds(1); m.Pause(); Spin(1500);
            DrawingVisual v = new DrawingVisual(); using (DrawingContext dc = v.RenderOpen()) dc.DrawVideo(m, new Rect(0, 0, w, h));
            RenderTargetBitmap rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rt.Render(v); byte[] px = new byte[4];
            foreach (int[] a in new[] { new[] { 100, 60 }, new[] { 500, 60 }, new[] { 100, 300 } }) { rt.CopyPixels(new Int32Rect((int)((a[0] + off) * k), (int)((a[1] + off) * k), 1, 1), px, 4, 0); int[] c = { px[2], px[1], px[0] }; Array.Sort(c); Check(c[1] - c[0] <= 8 && c[2] - c[1] > 120, "播放器顏色沒有偏色 " + px[2] + "," + px[1] + "," + px[0]); }
            m.Close();
        }

        /// Breaks the encoder half way, as a full disk would, and expects a playable file with the first part.
        static void BrokenTest()
        {
            RECT mon = Native.MonitorAt(new POINT()).Bounds; string path = Path.Combine(outDir, "broken.mp4");
            Recorder rec = new Recorder(new RECT { Left = mon.Left, Top = mon.Top, Right = mon.Left + 200, Bottom = mon.Top + 200 }, path, 30, true, false);
            try
            {
                rec.Start(); Spin(2000);
                typeof(Recorder).GetField("vi", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(rec, 99); rec.Wait();
                Check(rec.Error != null && rec.Saved, "錄影中途出錯時仍有存檔");
                MediaClip clip = Await(Task.Run(async delegate { return await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(path).Go()).Go(); }));
                Check(clip.OriginalDuration.TotalSeconds > 1, "保留下來的影片可以播放 " + clip.OriginalDuration.TotalSeconds.ToString("F1") + " 秒");
            }
            finally { File.Delete(path); }
        }

        static Stream Tone()
        {
            int n = 48000 * 6; MemoryStream m = new MemoryStream(); BinaryWriter w = new BinaryWriter(m);
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)(1200 * Math.Sin(i * 2 * Math.PI * 440 / 48000)));
            m.Position = 0; return m;
        }

        static int Peak(string mp4)
        {
            string wav = Path.Combine(outDir, "rec.wav"); File.WriteAllBytes(wav, new byte[0]);
            Await(Task.Run(async delegate
            {
                StorageFile i = await StorageFile.GetFileFromPathAsync(mp4).Go(), o = await StorageFile.GetFileFromPathAsync(wav).Go();
                PrepareTranscodeResult p = await new MediaTranscoder().PrepareFileTranscodeAsync(i, o, MediaEncodingProfile.CreateWav(AudioEncodingQuality.High)).Go();
                if (!p.CanTranscode) throw new Exception("transcode " + p.FailureReason);
                Windows.Foundation.IAsyncActionWithProgress<double> job = p.TranscodeAsync(); while (job.Status == Windows.Foundation.AsyncStatus.Started) await Task.Delay(20); job.GetResults(); return 0;
            }));
            byte[] b = File.ReadAllBytes(wav); int peak = 0;
            for (int k = 200; k + 1 < b.Length; k += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(b, k)));
            Console.WriteLine("  audio peak " + peak); return peak;
        }
    }
}
