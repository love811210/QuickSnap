using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("QuickSnap")]
[assembly: AssemblyProduct("QuickSnap")]
[assembly: AssemblyDescription("截圖、標註、文字辨識、翻譯與螢幕錄影")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace QuickSnap
{
    public static class Hotkey
    {
        /// <summary>"Alt+1" style text, or null when the combination cannot be a global hotkey.</summary>
        public static string Format(ModifierKeys m, Key k)
        {
            if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin || k == Key.None || k == Key.ImeProcessed || k == Key.DeadCharProcessed) return null;
            bool alone = (k >= Key.F1 && k <= Key.F24) || k == Key.PrintScreen;
            if (!alone && (m & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return null; // would block normal typing
            string n = k >= Key.D0 && k <= Key.D9 ? k.ToString().Substring(1) : k.ToString();
            return ((m & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((m & ModifierKeys.Alt) != 0 ? "Alt+" : "") + ((m & ModifierKeys.Shift) != 0 ? "Shift+" : "") + n;
        }
        public static bool Parse(string s, out uint mod, out uint vk)
        {
            mod = 0x4000; vk = 0; // no auto-repeat
            foreach (string p in (s ?? "").Split('+'))
            {
                if (p == "Ctrl") mod |= 2; else if (p == "Alt") mod |= 1; else if (p == "Shift") mod |= 4;
                else { Key k; if (!Enum.TryParse(p.Length == 1 && char.IsDigit(p[0]) ? "D" + p : p, out k)) return false; vk = (uint)KeyInterop.VirtualKeyFromKey(k); }
            }
            return vk != 0;
        }
    }

    public class Settings
    {
        public string KeySnap = "Alt+1", KeyOcr = "Alt+2", KeyRec = "Alt+3", KeyLast = "Alt+4", KeyTrans = "Alt+5", Target = "auto"; public int Fps = 30; public bool Merge = true, SystemSound = true, Mic = false; public string Folder = "";
        static string file;
        static string FilePath()
        {
            if (file != null) return file;
            string here = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
            try { using (new FileStream(here, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite)) { } return file = here; }
            catch (Exception) { return file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickSnap", "settings.ini"); }
        }
        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                foreach (string l in File.ReadAllLines(FilePath()))
                {
                    int i = l.IndexOf('='); if (i < 1) continue; FieldInfo f = typeof(Settings).GetField(l.Substring(0, i)); if (f == null) continue;
                    try { f.SetValue(s, Convert.ChangeType(l.Substring(i + 1), f.FieldType)); } catch (Exception) { }
                }
            }
            catch (IOException) { }
            if (s.Fps != 60) s.Fps = 30;
            return s;
        }
        public void Save()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath())); File.WriteAllLines(FilePath(), typeof(Settings).GetFields().Where(f => !f.IsStatic).Select(f => f.Name + "=" + f.GetValue(this))); }
            catch (Exception) { }
        }
    }

    public static class App
    {
        public static Settings Cfg = new Settings();
        static WF.NotifyIcon tray; static HwndSource msg; static ContextMenu menu; static Overlay open; static RecordBar recording; static SettingsWindow settings; static RECT last; static Application app;

        [STAThread]
        public static void Main()
        {
            bool first; Mutex one = new Mutex(true, "QuickSnap.Running", out first);
            EventWaitHandle ping = new EventWaitHandle(false, EventResetMode.AutoReset, "QuickSnap.Snap");
            if (!first) { Native.AllowSetForegroundWindow(-1); ping.Set(); return; } // already running: take a screenshot instead
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Glass.Install(app);
            app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { e.Handled = true; Error("發生錯誤：" + e.Exception.Message); };
            app.SessionEnding += delegate { if (recording != null) recording.StopNow(); };
            try { File.Delete(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QuickSnap.old.exe")); } catch (Exception) { } // left by an update
            Cfg = Settings.Load();
            ThreadPool.RegisterWaitForSingleObject(ping, delegate { app.Dispatcher.BeginInvoke(new Action(delegate { Snap(Mode.Snap); })); }, null, -1, false);

            Listen(); BuildTray(); string bad = Bind();
            Tip(bad != null ? "這些快捷鍵已被其他程式使用，請到設定更換：" + bad : Cfg.KeySnap + " 截圖　" + Cfg.KeyOcr + " 文字辨識　" + Cfg.KeyTrans + " 翻譯　" + Cfg.KeyRec + " 錄影");
            Later(300, WarmUp);
            app.Run();
            tray.Visible = false; GC.KeepAlive(one);
        }

        // A hidden window that receives the hotkeys and stands in front while the tray menu is open.
        static void Listen()
        {
            msg = new HwndSource(new HwndSourceParameters("QuickSnapHotkeys") { WindowStyle = 0, ExtendedWindowStyle = 0x80 });
            msg.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
            {
                if (m == 0x312) { handled = true; OnHotkey(w.ToInt32()); }
                else if (m == 0x1C && w == IntPtr.Zero && menu != null) menu.IsOpen = false; // the user went to another program
                return IntPtr.Zero;
            });
        }

        // Opens a tiny capture window far off screen once, so that the first real screenshot is not slow.
        static void WarmUp()
        {
            if (open != null) return;
            RECT r = new RECT { Left = -32000, Top = -32000, Right = -31800, Bottom = -31800 }; byte[] px = new byte[200 * 200 * 4];
            Overlay o = new Overlay(BitmapSource.Create(200, 200, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, px, 800), r, 1, new List<RECT>(), Mode.Snap) { Warmup = true, ShowActivated = false, Title = "" };
            o.Show(); o.Select(new Rect(20, 20, 100, 100)); Native.VisibleWindows();
            Later(400, delegate { o.Finish("cancel"); });
        }

        static string Bind()
        {
            string bad = null; string[] ks = { Cfg.KeySnap, Cfg.KeyOcr, Cfg.KeyRec, Cfg.KeyLast, Cfg.KeyTrans };
            for (int i = 0; i < ks.Length; i++)
            {
                Native.UnregisterHotKey(msg.Handle, i + 1); uint m, v;
                if (!Hotkey.Parse(ks[i], out m, out v) || !Native.RegisterHotKey(msg.Handle, i + 1, m, v)) bad = (bad == null ? "" : bad + "、") + ks[i];
            }
            return bad;
        }

        static void OnHotkey(int id)
        {
            if (id == 1) Snap(Mode.Snap); else if (id == 2) Snap(Mode.Ocr); else if (id == 4) SnapLast(); else if (id == 5) Snap(Mode.Translate);
            else if (recording != null) recording.Stop(); else Snap(Mode.Record);
        }

        static void BuildTray()
        {
            ContextMenu m = menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            Ui.Choice(m, "截圖", false, delegate { Later(250, delegate { Snap(Mode.Snap); }); });
            Ui.Choice(m, "3 秒後截圖（可先打開選單）", false, delegate { Later(3000, delegate { Snap(Mode.Snap); }); });
            Ui.Choice(m, "重複上次範圍", false, delegate { Later(250, SnapLast); });
            Ui.Choice(m, "文字辨識", false, delegate { Later(250, delegate { Snap(Mode.Ocr); }); });
            Ui.Choice(m, "翻譯", false, delegate { Later(250, delegate { Snap(Mode.Translate); }); });
            Ui.Choice(m, "錄影", false, delegate { if (recording != null) recording.Stop(); else Later(250, delegate { Snap(Mode.Record); }); });
            m.Items.Add(new Separator());
            Ui.Choice(m, "開啟錄影資料夾", false, delegate { Directory.CreateDirectory(VideoFolder); System.Diagnostics.Process.Start("explorer.exe", "\"" + VideoFolder + "\""); });
            Ui.Choice(m, "設定…", false, delegate { ShowSettings(); });
            m.Items.Add(new Separator());
            Ui.Choice(m, "結束", false, delegate { if (recording != null) recording.StopNow(); app.Shutdown(); });
            tray = new WF.NotifyIcon { Text = "QuickSnap", Visible = true, Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location) };
            tray.MouseClick += delegate(object o, WF.MouseEventArgs e) { if (e.Button == WF.MouseButtons.Left) Later(100, delegate { Snap(Mode.Snap); }); else if (e.Button == WF.MouseButtons.Right) { Native.SetForegroundWindow(msg.Handle); m.IsOpen = true; } };
        }

        static void Later(int ms, Action a) { DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); a(); }; t.Start(); }
        static void Tip(string s) { if (tray != null) tray.ShowBalloonTip(4000, "QuickSnap", s, WF.ToolTipIcon.None); }
        static void Error(string s) { MessageBox.Show(s, "QuickSnap", MessageBoxButton.OK, MessageBoxImage.Warning); }

        static void ShowSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            for (int i = 1; i <= 5; i++) Native.UnregisterHotKey(msg.Handle, i); // so the current combinations can be typed
            settings = new SettingsWindow(delegate { settings = null; string bad = Bind(); if (bad != null) Tip("這些快捷鍵無法使用，可能已被其他程式佔用：" + bad); });
            settings.Show(); settings.Activate();
        }

        static void Snap(Mode mode) { ShowOverlay(mode, Native.MonitorAtCursor(), false); }
        static void SnapLast() { if (last.W < 1) { Snap(Mode.Snap); return; } ShowOverlay(Mode.Snap, Native.MonitorAt(new POINT { X = last.Left, Y = last.Top }), true); }

        static void ShowOverlay(Mode mode, MonitorInfo m, bool useLast)
        {
            if (open != null) return;
            if (mode == Mode.Record && recording != null) return;
            List<RECT> wins = Native.VisibleWindows();
            Overlay o = new Overlay(Native.CaptureScreen(m.Bounds), m.Bounds, m.Scale, wins, mode);
            // Full-screen pictures are large, so give the memory back once the window is gone.
            o.Closed += delegate { open = null; Later(800, delegate { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }); };
            o.Done = delegate(string what, BitmapSource img, RECT r)
            {
                if (what == "cancel") return;
                last = r;
                if (what == "copy") SetImage(img); else if (what == "save") Save(img); else if (what == "pin") new PinWindow(img, r).Show(); else if (what == "ocr") RunOcr(img); else if (what == "translate") RunTranslate(img);
                else if (what == "record") Record(r);
            };
            if (useLast) o.Select(new Rect(last.Left - m.Bounds.Left, last.Top - m.Bounds.Top, last.W, last.H));
            o.Show(); open = o; // only once shown: a failure must not block later captures
        }

        static string VideoFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "QuickSnap"); } }

        static void Record(RECT r)
        {
            if (recording != null) { Tip("已經在錄影中"); return; }
            if (r.W < 64 || r.H < 64) { Error("錄影範圍太小，寬和高至少要 64 像素。"); return; }
            Cfg.Save();
            string path = Path.Combine(VideoFolder, "錄影_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4");
            recording = new RecordBar(r, new Recorder(r, path, Cfg.Fps, Cfg.SystemSound, Cfg.Mic));
            recording.Ended = delegate(Recorder rec)
            {
                recording = null; if (rec == null) return;
                if (rec.Error != null) Error((rec.Saved ? "錄影中途停止，已保留先前錄好的部分：" : "錄影失敗：") + rec.Error.Message);
                else if (!rec.Saved) Tip("錄影時間太短，沒有儲存。");
                if (!rec.Saved) { try { File.Delete(rec.FilePath); } catch (IOException) { } return; }
                new DoneWindow(rec).Show();
            };
            recording.Begin();
        }

        // The clipboard can be held briefly by another program, so try a few times.
        static void Clip(DataObject d)
        {
            for (int i = 0; ; i++)
                try { Clipboard.SetDataObject(d, true); return; }
                catch (COMException) { if (i == 9) { Error("無法寫入剪貼簿，可能正被其他程式使用，請再試一次。"); return; } Thread.Sleep(40); }
        }
        public static void SetText(string s) { if (string.IsNullOrEmpty(s)) return; DataObject d = new DataObject(); d.SetText(s); Clip(d); }
        public static void SetImage(BitmapSource b) { DataObject d = new DataObject(); d.SetImage(b); Clip(d); }

        public static void Save(BitmapSource b)
        {
            string dir = Directory.Exists(Cfg.Folder) ? Cfg.Folder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            SaveFileDialog d = new SaveFileDialog { InitialDirectory = dir, FileName = "截圖_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), Filter = "PNG 圖片（最清晰）|*.png|JPG 圖片（檔案較小）|*.jpg", DefaultExt = ".png" };
            if (d.ShowDialog() != true) return;
            try { Write(b, d.FileName); Cfg.Folder = Path.GetDirectoryName(d.FileName); Cfg.Save(); }
            catch (Exception ex) { Error("無法儲存：" + ex.Message); }
        }
        public static void Write(BitmapSource b, string path)
        {
            string x = Path.GetExtension(path).ToLowerInvariant();
            BitmapEncoder e = x == ".jpg" || x == ".jpeg" ? (BitmapEncoder)new JpegBitmapEncoder { QualityLevel = 93 } : new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(path)) e.Save(f);
        }

        static async void ReadText(BitmapSource b, bool split, Func<List<TextLine>, Window> show)
        {
            try
            {
                List<TextLine> l = await Ocr.Recognize(b, split);
                if (l.Count == 0) { Tip("這個範圍沒有找到文字。"); return; }
                Window w = show(l); w.Show(); w.Activate();
            }
            catch (Exception ex) { Error("文字辨識失敗：" + ex.Message); }
        }
        public static void RunOcr(BitmapSource b) { ReadText(b, false, l => { TextWindow w = new TextWindow(l); SetText(w.Result); return w; }); }
        public static void RunTranslate(BitmapSource b) { ReadText(b, true, l => new TranslateWindow(Ocr.Merge(l))); } // whole paragraphs translate better

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool AutoStart
        {
            get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("QuickSnap") != null; }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("QuickSnap", "\"" + Assembly.GetExecutingAssembly().Location + "\""); else k.DeleteValue("QuickSnap", false);
            }
        }
    }
}
