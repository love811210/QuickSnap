using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace QuickSnap
{
    /// <summary>Small building blocks shared by all windows.</summary>
    public static class Ui
    {
        public static readonly Brush Panel = B("#24262B"), Text = B("#F2F3F5"), Soft = B("#C3C8D1"), Hover = B("#2EFFFFFF"), Active = B("#1F6FBF"), Edge = B("#40FFFFFF"), Clear = B("#D9202227");
        static Brush B(string c) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

        static ControlTemplate flat;
        static ControlTemplate Flat()
        {
            if (flat != null) return flat;
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6)); bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            flat = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger t = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; t.Setters.Add(new Setter(UIElement.OpacityProperty, 0.75, "bd")); flat.Triggers.Add(t);
            return flat;
        }

        public static TextBlock Icon(string g, double size)
        {
            return new TextBlock { Text = g, FontSize = size, FontFamily = new FontFamily(g[0] >= 0xE000 ? "Segoe MDL2 Assets" : "Segoe UI Symbol"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        public static Button Tool(string icon, string label, string tip, Action act, Color? c = null)
        {
            Brush fg = c.HasValue ? new SolidColorBrush(c.Value) : Text;
            StackPanel p = new StackPanel(); bool sym = icon[0] < 0xE000; TextBlock i = Icon(icon, sym ? 21 : 17); i.Height = 22; if (sym) { i.LineHeight = 22; i.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; } i.Foreground = fg; p.Children.Add(i);
            p.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) });
            Button b = new Button { Content = p, Template = Flat(), Background = Brushes.Transparent, Padding = new Thickness(7, 5, 7, 4), MinWidth = 46, Focusable = false, FontFamily = new FontFamily("Microsoft JhengHei UI"), ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            b.Click += delegate { act(); }; return b;
        }
        /// <summary>A narrow arrow button that opens a menu below itself.</summary>
        public static Button Drop(string tip, Action<ContextMenu> fill)
        {
            Button b = new Button { Content = Icon("\uE70D", 9), Template = Flat(), Foreground = Text, Background = Brushes.Transparent, Padding = new Thickness(3, 0, 3, 0), MinWidth = 18, Focusable = false, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += delegate { OpenMenu(b, fill); }; return b;
        }
        public static void OpenMenu(Button b, Action<ContextMenu> fill)
        {
            ContextMenu m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, VerticalOffset = 4 }; fill(m); m.IsOpen = true;
        }
        public static MenuItem Choice(ContextMenu m, string label, bool on, Action act) { MenuItem i = new MenuItem { Header = label, IsChecked = on }; i.Click += delegate { act(); }; m.Items.Add(i); return i; }
        public static void Mark(Button b, bool on) { b.Background = on ? Active : Brushes.Transparent; }
        public static Button Toggle(string icon, string label, string tip, bool on, Action<bool> act)
        {
            Button b = null; b = Tool(icon, label, tip, delegate { on = !on; Mark(b, on); act(on); }); Mark(b, on); return b;
        }
        public static FrameworkElement Sep() { return new Border { Width = 1, Background = Hover, Margin = new Thickness(6, 5, 6, 5) }; }
        public static Button Dot(double d, Color c, bool on, string tip, Action act)
        {
            Border e = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = new SolidColorBrush(c), BorderBrush = Soft, BorderThickness = new Thickness(c == Color.FromRgb(0x11, 0x11, 0x11) ? 1 : 0) };
            Button b = new Button { Content = e, Template = Flat(), Width = 25, Height = 28, Background = on ? Hover : Brushes.Transparent, Focusable = false, ToolTip = tip };
            b.Click += delegate { act(); }; return b;
        }
        public static Button Small(string icon, string tip, Action act)
        {
            Button b = new Button { Content = Icon(icon, 14), Template = Flat(), Foreground = Text, Background = Brushes.Transparent, Width = 28, Height = 28, Focusable = false, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip); b.Click += delegate { act(); }; return b;
        }
        public static Button Push(string label, bool primary, Action act)
        {
            Button b = new Button { Content = label, Template = Flat(), Background = primary ? Active : Hover, Foreground = Text, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), FontSize = 13 };
            if (act != null) b.Click += delegate { act(); }; return b;
        }
        public static TextBox TextArea(string text)
        {
            return new TextBox
            {
                Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 15, Padding = new Thickness(10), BorderThickness = new Thickness(0),
                Background = B("#59000000"), Foreground = Text, CaretBrush = Text
            };
        }
        public static CheckBox Check(string label, bool on, Action<bool> act)
        {
            CheckBox c = new CheckBox { Content = label, IsChecked = on, Foreground = Text, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13 };
            c.Click += delegate { act(c.IsChecked == true); }; return c;
        }
        public static void Dress(Window w, string title)
        {
            w.Title = title; w.Background = Panel; w.Foreground = Text; w.FontFamily = new FontFamily("Microsoft JhengHei UI"); w.UseLayoutRounding = true; w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.SourceInitialized += delegate { Native.Frost(w); };
        }
    }

    /// <summary>A picture that floats above other windows. Drag to move, wheel to zoom.</summary>
    public class PinWindow : Window
    {
        readonly BitmapSource img; double zoom = 1; RECT at;
        public PinWindow(BitmapSource img, RECT at)
        {
            this.img = img; this.at = at; Title = "釘選的截圖"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; AllowsTransparency = true; Background = Brushes.Transparent;
            Image i = new Image { Source = img, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x9B, 0xFF)), BorderThickness = new Thickness(1), Child = i };
            ToolTip = "拖曳移動 · 滾輪縮放 · Ctrl+滾輪調透明度 · 按兩下關閉";
            ToolTipService.SetInitialShowDelay(this, 1200);
            SourceInitialized += delegate { Apply(); }; Loaded += delegate { Apply(); };
            MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2) { Close(); return; }
                DragMove(); Point p = PointToScreen(new Point(0, 0)); this.at.Left = (int)Math.Round(p.X); this.at.Top = (int)Math.Round(p.Y);
            };
            MouseWheel += delegate(object o, MouseWheelEventArgs e) { if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Opacity = Math.Max(0.2, Math.Min(1, Opacity + (e.Delta > 0 ? 0.1 : -0.1))); else Zoom(e.Delta > 0 ? 1.1 : 1 / 1.1); };
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            ContextMenu m = new ContextMenu();
            Ui.Choice(m, "複製", false, delegate { App.SetImage(img); }); Ui.Choice(m, "儲存…", false, delegate { App.Save(img); }); Ui.Choice(m, "文字辨識", false, delegate { App.RunOcr(img); }); Ui.Choice(m, "翻譯", false, delegate { App.RunTranslate(img); });
            Ui.Choice(m, "原始大小", false, delegate { zoom = 1; Apply(); }); m.Items.Add(new Separator()); Ui.Choice(m, "關閉", false, Close); ContextMenu = m;
        }
        public void Zoom(double k) { zoom = Math.Max(0.1, Math.Min(8, zoom * k)); Apply(); }
        public Size PixelSize { get { return new Size(Math.Max(12, Math.Round(img.PixelWidth * zoom)), Math.Max(12, Math.Round(img.PixelHeight * zoom))); } }
        void Apply() { Size s = PixelSize; Native.Place(this, at.Left, at.Top, (int)s.Width, (int)s.Height); }
    }

    /// <summary>Shows recognised text, ready to edit and copy.</summary>
    public class TextWindow : Window
    {
        readonly TextBox box;
        public TextWindow(List<TextLine> lines)
        {
            box = Ui.TextArea(Make(lines));
            Ui.Dress(this, "文字辨識"); Width = 560; Height = 400; MinWidth = 380; MinHeight = 220;
            DockPanel d = new DockPanel { Margin = new Thickness(14) };
            DockPanel foot = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(foot, Dock.Bottom);
            CheckBox c = Ui.Check("自動合併段落", App.Cfg.Merge, delegate(bool v) { App.Cfg.Merge = v; App.Cfg.Save(); box.Text = Make(lines); App.SetText(box.Text); }); c.VerticalAlignment = VerticalAlignment.Center;
            Button copy = null; copy = Ui.Push("複製", true, delegate { App.SetText(box.Text); copy.Content = "已複製"; }); DockPanel.SetDock(copy, Dock.Right);
            foot.Children.Add(copy); foot.Children.Add(c); d.Children.Add(foot);
            box.TextChanged += delegate { copy.Content = "複製"; };
            d.Children.Add(box); Content = d;
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
        }
        static string Make(List<TextLine> l) { return App.Cfg.Merge ? Ocr.Merge(l) : Ocr.Plain(l); }
        public string Result { get { return box.Text; } }
    }

    /// <summary>Red outline around the recorded area. It never appears in the video.</summary>
    class RecordFrame : Window
    {
        public RecordFrame(RECT r)
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = null; ShowInTaskbar = false; Topmost = true; ShowActivated = false; IsHitTestVisible = false;
            Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), BorderThickness = new Thickness(2) };
            SourceInitialized += delegate { Native.MakeClickThrough(this); Native.HideFromCapture(this); Place(r); }; Loaded += delegate { Place(r); };
        }
        void Place(RECT r) { Native.Place(this, r.Left - 4, r.Top - 4, r.W + 8, r.H + 8); }
    }

    /// <summary>Countdown, then the small control bar shown while recording.</summary>
    class RecordBar : Window
    {
        readonly Recorder rec; readonly RECT area; readonly RecordFrame frame; readonly TextBlock time = new TextBlock(); readonly Button pause;
        readonly DispatcherTimer timer = new DispatcherTimer(); int count = 3; bool started, stopping; public Action<Recorder> Ended;

        public RecordBar(RECT area, Recorder rec)
        {
            this.area = area; this.rec = rec; frame = new RecordFrame(area);
            Title = "錄影"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight;
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal };
            time.Text = "3"; time.FontSize = 18; time.Foreground = Ui.Text; time.MinWidth = 84; time.TextAlignment = TextAlignment.Center; time.VerticalAlignment = VerticalAlignment.Center; time.FontFamily = new FontFamily("Segoe UI");
            pause = Ui.Tool("\uE769", "暫停", null, Pause); pause.IsEnabled = false;
            p.Children.Add(time); p.Children.Add(pause); p.Children.Add(Ui.Tool("\uE71A", "停止", "停止並儲存", Stop, Color.FromRgb(0xFF, 0x5A, 0x50)));
            Content = new Border { Background = Ui.Clear, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(5), Child = p, Cursor = Cursors.SizeAll };
            MouseLeftButtonDown += delegate { DragMove(); };
            SourceInitialized += delegate { Native.HideFromCapture(this); }; ContentRendered += delegate { PlaceSelf(); };
            timer.Interval = TimeSpan.FromSeconds(1); timer.Tick += Tick;
            rec.Finished += delegate { Dispatcher.BeginInvoke(new Action(delegate { timer.Stop(); frame.Close(); Close(); if (Ended != null) Ended(rec); })); };
        }
        public void Begin() { frame.Show(); Show(); timer.Start(); }
        void PlaceSelf()
        {
            MonitorInfo m = Native.MonitorAt(new POINT { X = area.Left, Y = area.Top });
            int w = (int)(ActualWidth * m.Scale), h = (int)(ActualHeight * m.Scale), gap = (int)(12 * m.Scale), y = area.Bottom + gap;
            if (y + h > m.Bounds.Bottom) y = area.Top - h - gap; if (y < m.Bounds.Top) y = area.Bottom - h - gap * 5;
            int x = Math.Max(m.Bounds.Left + gap, Math.Min(m.Bounds.Right - w - gap, area.Left + (area.W - w) / 2));
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, new IntPtr(-1), x, y, 0, 0, 0x0011);
        }
        void Tick(object o, EventArgs e)
        {
            if (!started)
            {
                if (--count > 0) { time.Text = count.ToString(); return; }
                started = true; pause.IsEnabled = true; timer.Interval = TimeSpan.FromMilliseconds(200); rec.Start();
            }
            if (!stopping) time.Text = (rec.Paused ? "❚❚ " : "● ") + rec.Elapsed.ToString(rec.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
            time.Foreground = rec.Paused ? Ui.Soft : Ui.Text;
        }
        void Pause() { if (!started) return; rec.TogglePause(); ((TextBlock)((StackPanel)pause.Content).Children[0]).Text = rec.Paused ? "\uE768" : "\uE769"; ((TextBlock)((StackPanel)pause.Content).Children[1]).Text = rec.Paused ? "繼續" : "暫停"; }
        public void Stop()
        {
            if (stopping) return; stopping = true;
            if (!started) { timer.Stop(); frame.Close(); Close(); if (Ended != null) Ended(null); return; }
            time.Text = "儲存中…"; rec.Stop();
        }
        /// <summary>Used when the program is closing: waits until the file is complete.</summary>
        public void StopNow() { if (started) { rec.Stop(); rec.Wait(); } }
    }

    class DoneWindow : Window
    {
        public DoneWindow(Recorder r)
        {
            Ui.Dress(this, "錄影完成"); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; Topmost = true;
            StackPanel p = new StackPanel { Margin = new Thickness(20) };
            p.Children.Add(new TextBlock { Text = Path.GetFileName(r.FilePath), FontSize = 15 });
            p.Children.Add(new TextBlock { Text = string.Format("{0}　·　{1} × {2}　·　{3:F1} MB", r.Elapsed.ToString(@"hh\:mm\:ss"), r.OutW, r.OutH, new FileInfo(r.FilePath).Length / 1048576.0), Foreground = Ui.Soft, FontSize = 12, Margin = new Thickness(0, 5, 0, 0) });
            if (r.Warning != null) p.Children.Add(new TextBlock { Text = "⚠ " + r.Warning, Foreground = Brushes.Orange, FontSize = 13, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
            StackPanel b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            b.Children.Add(Ui.Push("開啟資料夾", false, delegate { Process.Start("explorer.exe", "/select,\"" + r.FilePath + "\""); Close(); }));
            b.Children.Add(Ui.Push("播放", true, delegate { try { Process.Start(r.FilePath); } catch (Exception) { Process.Start("explorer.exe", "/select,\"" + r.FilePath + "\""); } Close(); }));
            p.Children.Add(b); Content = p;
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
        }
    }

    class SettingsWindow : Window
    {
        public SettingsWindow(Action changed)
        {
            Ui.Dress(this, "QuickSnap 設定"); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
            Settings c = App.Cfg; StackPanel p = new StackPanel { Margin = new Thickness(22), Width = 380 };
            p.Children.Add(new TextBlock { Text = "快捷鍵（點一下欄位，再按新的組合鍵）", Foreground = Ui.Soft, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
            Key(p, "截圖", c.KeySnap, delegate(string v) { c.KeySnap = v; }); Key(p, "文字辨識", c.KeyOcr, delegate(string v) { c.KeyOcr = v; }); Key(p, "翻譯", c.KeyTrans, delegate(string v) { c.KeyTrans = v; });
            Key(p, "錄影／停止錄影", c.KeyRec, delegate(string v) { c.KeyRec = v; }); Key(p, "重複上次範圍", c.KeyLast, delegate(string v) { c.KeyLast = v; });
            p.Children.Add(new TextBlock { Text = "錄影", Foreground = Ui.Soft, FontSize = 12, Margin = new Thickness(0, 14, 0, 8) });
            StackPanel f = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            foreach (int n in new[] { 30, 60 }) { int v = n; RadioButton rb = new RadioButton { Content = n + " fps" + (n == 60 ? "（較流暢，檔案較大）" : ""), IsChecked = c.Fps == n, Foreground = Ui.Text, Margin = new Thickness(0, 0, 18, 0), FontSize = 13 }; rb.Checked += delegate { c.Fps = v; }; f.Children.Add(rb); }
            p.Children.Add(f);
            CheckBox a = Ui.Check("開機時自動啟動", App.AutoStart, delegate(bool v) { App.AutoStart = v; }); a.Margin = new Thickness(0, 16, 0, 0); p.Children.Add(a);
            StackPanel b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            b.Children.Add(Ui.Push("完成", true, Close)); p.Children.Add(b); Content = p;
            Closed += delegate { c.Save(); changed(); };
        }
        static void Key(Panel p, string label, string val, Action<string> set)
        {
            DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            TextBox t = new TextBox { Text = val, IsReadOnly = true, Width = 170, Padding = new Thickness(8, 5, 8, 5), Background = Ui.Hover, Foreground = Ui.Text, BorderThickness = new Thickness(0), TextAlignment = TextAlignment.Center, FontSize = 13 }; DockPanel.SetDock(t, Dock.Right);
            t.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                Key k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key; e.Handled = true;
                string h = Hotkey.Format(Keyboard.Modifiers, k); if (h != null) { t.Text = h; set(h); }
            };
            d.Children.Add(t); d.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 }); p.Children.Add(d);
        }
    }
}
