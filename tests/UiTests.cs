using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    public static partial class Tests
    {
        const int MW = 1800, MH = 1000; static string result; static BitmapSource resultImg; static RECT resultRect;

        static BitmapSource Desk()
        {
            DrawingVisual v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(60, 110, 160), Color.FromRgb(150, 190, 210), 45), null, new Rect(0, 0, MW, MH));
                dc.DrawRectangle(Brushes.White, null, new Rect(300, 150, 900, 560));
                for (int i = 0; i < 12; i++) dc.DrawText(Mark.Format("第 " + (i + 1) + " 行：測試文字 Sample text 0123456789", 24, Brushes.Black), new Point(330, 180 + i * 42));
            }
            RenderTargetBitmap r = new RenderTargetBitmap(MW, MH, 96, 96, PixelFormats.Pbgra32); r.Render(v);
            BitmapSource b = new WriteableBitmap(new FormatConvertedBitmap(r, PixelFormats.Bgr32, null, 0)); b.Freeze(); return b;
        }
        static Overlay Open(BitmapSource d, Mode m)
        {
            RECT mon = new RECT { Left = -30000, Top = -30000, Right = -30000 + MW, Bottom = -30000 + MH };
            List<RECT> w = new List<RECT> { new RECT { Left = mon.Left + 300, Top = mon.Top + 150, Right = mon.Left + 1200, Bottom = mon.Top + 710 } };
            Overlay o = new Overlay(d, mon, 1.5, w, m); result = null;
            o.Done = delegate(string s, BitmapSource b, RECT r) { result = s; resultImg = b; resultRect = r; };
            o.Show(); Spin(150); return o;
        }
        static void Drag(Overlay o, double x1, double y1, double x2, double y2)
        {
            o.Down(new Point(x1, y1), 1); for (int i = 1; i <= 6; i++) o.MoveTo(new Point(x1 + (x2 - x1) * i / 6, y1 + (y2 - y1) * i / 6)); o.Up(new Point(x2, y2));
        }
        static Button Named(DependencyObject root, string name)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(root, i); Button b = c as Button;
                if (b == null || System.Windows.Automation.AutomationProperties.GetName(b) != name) b = Named(c, name);
                if (b != null) return b;
            }
            return null;
        }
        static void Press(DependencyObject root, string name) { Named(root, name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        static double MidX(Overlay o, string name) { Button b = Named(o.Root, name); return b.TranslatePoint(new Point(b.ActualWidth / 2, 0), o.Root).X; }
        static void Click(Overlay o, double x, double y) { o.MoveTo(new Point(x, y)); o.Down(new Point(x, y), 1); o.Up(new Point(x, y)); }
        static void Snapshot(FrameworkElement e, double w, double h, string name)
        {
            Spin(120); RenderTargetBitmap r = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
            DrawingVisual v = new DrawingVisual(); using (DrawingContext dc = v.RenderOpen()) { dc.DrawRectangle(Ui.Panel, null, new Rect(0, 0, w, h)); dc.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h)); }
            r.Render(v); SavePng(r, name);
        }
        static byte[] Px(BitmapSource b, int x, int y, int w, int h) { byte[] p = new byte[w * h * 4]; b.CopyPixels(new Int32Rect(x, y, w, h), p, w * 4, 0); for (int i = 3; i < p.Length; i += 4) p[i] = 0; return p; }

        static partial void RunUi(string name)
        {
            Glass.Install(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown });
            BitmapSource d = Desk(); double sw = MW / 1.5, sh = MH / 1.5;
            if (name == "ui")
            {
                Overlay o = Open(d, Mode.Snap); o.MoveTo(new Point(700, 400)); Snapshot(o.Root, sw, sh, "1-hover.png");
                Click(o, 700, 400); Check(o.Selection == new Rect(300, 150, 900, 560), "點一下選取整個視窗");
                o.Select(new Rect(0, 0, 10, 10)); Drag(o, 1500, 900, 1600, 950); // outside: new selection
                Drag(o, 1000, 800, 400, 200); Check(o.Selection.TopLeft == new Point(400, 200) && o.Selection.Width == 600, "反方向拖曳框選 " + o.Selection);
                Drag(o, 1000, 800, 1050, 780); Check(o.Selection == new Rect(400, 200, 650, 580), "拖曳右下角調整大小");
                Drag(o, 400, 400, 380, 400); Check(o.Selection == new Rect(380, 200, 670, 580), "拖曳左邊調整大小");
                Drag(o, 700, 500, 720, 510); Check(o.Selection == new Rect(400, 210, 670, 580), "拖曳中間移動");
                Drag(o, 700, 500, 5000, 5000); Check(o.Selection == new Rect(MW - 670, MH - 580, 670, 580), "移動不會超出螢幕");
                o.Select(new Rect(400, 200, 600, 400)); o.Nudge(-1, 0, false); o.Nudge(0, 1, true); Check(o.Selection == new Rect(399, 200, 600, 401), "方向鍵微調位置與大小");
                o.Select(new Rect(400, 200, 600, 400)); o.Wheel(1); Rect big = o.Selection; Check(big.Width == 630 && Math.Abs(big.X + big.Width / 2 - 700) <= 1, "滾輪縮放選取框 " + big);
                o.Select(new Rect(400, 200, 600, 400)); o.Finish("copy"); Check(result == "copy" && Px(resultImg, 0, 0, 600, 400).SequenceEqual(Px(d, 400, 200, 600, 400)), "無標註截圖與原畫面完全相同");
                Check(resultRect.Left == -30000 + 400 && resultRect.W == 600, "回傳正確的螢幕座標");
                o = Open(d, Mode.Ocr); Drag(o, 320, 170, 900, 260); Check(result == "ocr" && resultImg.PixelWidth == 581, "文字辨識模式放開滑鼠就執行 " + resultImg.PixelWidth);
            }
            else if (name == "marks")
            {
                Overlay o = Open(d, Mode.Snap); o.Select(new Rect(300, 150, 1000, 560));
                Snapshot(o.Root, sw, sh, "2-toolbar.png");
                o.SetTool(Tool.Box); Drag(o, 325, 220, 700, 262); o.SetTool(Tool.Arrow); Drag(o, 1000, 500, 720, 250); o.SetTool(Tool.Ellipse); Drag(o, 330, 300, 560, 350);
                o.SetTool(Tool.Pen); o.Down(new Point(900, 600), 1); for (int i = 0; i < 40; i++) o.MoveTo(new Point(900 + i * 6, 600 + 25 * Math.Sin(i / 3.0))); o.Up(new Point(1140, 600));
                o.SetTool(Tool.Mosaic); Drag(o, 330, 392, 800, 430); o.SetTool(Tool.Number); Click(o, 850, 330); Click(o, 920, 330);
                o.SetTool(Tool.Text); Click(o, 1000, 440); o.TypeText("重點在這裡");
                Check(o.MarkCount == 8, "八個標註都有加入 " + o.MarkCount); o.Undo(); Check(o.MarkCount == 7, "復原"); o.Redo(); Check(o.MarkCount == 8, "重做");
                o.SetTool(Tool.Box); Snapshot(o.Root, sw, sh, "3-marks.png");
                BitmapSource r = o.Render(); SavePng(r, "4-result.png");
                Check(!Px(r, 40, 250, 400, 25).SequenceEqual(Px(d, 340, 400, 400, 25)), "馬賽克已覆蓋原文字");
                Check(Px(r, 700, 20, 200, 60).SequenceEqual(Px(d, 1000, 170, 200, 60)), "沒標註的地方維持原樣");
                o.SetTool(Tool.None); o.Select(new Rect(0, 0, MW, MH)); Spin(100); Rect b = o.BarBounds; Check(new Rect(0, 0, MW, MH).Contains(b), "全螢幕選取時工具列仍在畫面內 " + b);
                o.Select(new Rect(5, 940, 80, 50)); Spin(100); b = o.BarBounds; Check(new Rect(0, 0, MW, MH).Contains(b) && !b.IntersectsWith(o.Selection), "靠角落時工具列不擋住選取範圍 " + b);
                o.Select(new Rect(300, 150, 900, 560)); ContextMenu menu = null; EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(delegate(object x, RoutedEventArgs e) { menu = (ContextMenu)x; }));
                Press(o.Root, "選擇形狀"); Spin(200); Check(menu != null && menu.Items.Count == 3, "形狀選單可以打開"); Snapshot(menu, 200, 110, "9-shapes.png");
                ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.IsOpen = false; int had = o.MarkCount; Drag(o, 600, 520, 700, 590); Check(o.MarkCount == had + 1, "從選單選圓圈後可以直接畫"); Snapshot(o.Root, sw, sh, "9-ellipse.png");
                menu = null; Press(o.Root, "選擇翻譯語言"); Spin(200); Check(menu != null && menu.Items.Count == Translator.Languages.Length && ((MenuItem)menu.Items[0]).IsChecked, "翻譯語言選單可以打開"); Snapshot(menu, 330, 330, "9-lang.png"); menu.IsOpen = false;
                o.Finish("cancel"); o = Open(d, Mode.Record); o.Select(new Rect(300, 150, 900, 560)); Snapshot(o.Root, sw, sh, "5-record.png"); o.Finish("record"); Check(result == "record" && resultImg == null, "開始錄影");
            }
            else if (name == "edit")
            {
                Overlay o = Open(d, Mode.Snap); o.Select(new Rect(300, 150, 1000, 560)); BitmapSource clean = o.Render();
                o.SetTool(Tool.Box); Drag(o, 400, 300, 600, 400); Spin(50); Rect bar = o.BarBounds; Click(o, 500, 300); Check(o.Picked != null && o.MarkCount == 1, "畫完後點一下方框就能選取"); Spin(50); Check(o.BarBounds == bar && Math.Abs(bar.Right - o.Selection.Right) < 1, "選取標註時工具列不會跳動");
                Drag(o, 450, 300, 500, 340); Check(o.Picked.Bounds == new Rect(450, 340, 200, 100), "拖曳移動方框 " + o.Picked.Bounds);
                Drag(o, 650, 440, 700, 500); Check(o.Picked.Bounds == new Rect(450, 340, 250, 160), "拉把手改變大小 " + o.Picked.Bounds);
                Snapshot(o.Root, sw, sh, "e1-box.png"); o.Undo(); o.Undo(); o.SetTool(Tool.None); Click(o, 500, 350); Check(o.Picked != null && o.Picked.Bounds == new Rect(400, 300, 200, 100), "每次修改都能復原，點框內也能選取");
                Rect at = o.Selection; Drag(o, 450, 300, 470, 300); Check(o.Selection == at && o.Picked.A.X == 420, "拖曳標註時截圖範圍不動");
                Press(o.Root, "刪除這個標註 (Delete)"); Check(o.MarkCount == 0, "刪除標註"); o.Undo(); Check(o.MarkCount == 1, "復原刪除"); o.Undo(); o.Undo(); Check(o.MarkCount == 0 && Px(o.Render(), 0, 0, 1000, 560).SequenceEqual(Px(clean, 0, 0, 1000, 560)), "全部復原後與原圖相同");
                o.SetTool(Tool.Arrow); Drag(o, 400, 600, 600, 600); Click(o, 500, 600); Drag(o, 600, 600, 700, 500); Check(o.Picked.B == new Point(700, 500) && o.Picked.A == new Point(400, 600), "拖曳箭頭端點");
                o.SetStyle(Tool.Arrow, 1); Check(o.Picked.Style == (int)ArrowStyle.Double && o.MarkCount == 1, "修改已畫好的箭頭造型"); double was = o.Picked.Size; o.Wheel(1); o.Wheel(1); Check(o.Picked.Size > was, "滾輪改粗細"); o.Undo(); o.SetTool(Tool.None); Click(o, 550, 550); Check(o.Picked.Size == was, "連續滾動算一步復原");
                o.SetTool(Tool.Text); Click(o, 800, 300); o.TypeText("原本"); Click(o, 810, 310); o.TypeText("改過的文字"); Check(o.MarkCount == 2, "點文字可以重新編輯，不會多一個"); o.SetTool(Tool.None); Drag(o, 810, 310, 860, 360); Check(o.Picked.Text == "改過的文字" && o.Picked.A == new Point(850, 350), "拖曳文字 " + o.Picked.A);
                Snapshot(o.Root, sw, sh, "e2-text.png"); o.Down(new Point(860, 360), 2); o.TypeText(""); Check(o.MarkCount == 1, "清空文字就移除");
                foreach (ArrowStyle a in Enum.GetValues(typeof(ArrowStyle))) { o.SetTool(Tool.None); o.SetStyle(Tool.Arrow, (int)a); Drag(o, 420, 200 + 45 * (int)a, 700, 200 + 45 * (int)a); }
                Check(o.MarkCount == 7, "六種箭頭都能畫"); ContextMenu menu = null; EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(delegate(object x, RoutedEventArgs e) { menu = (ContextMenu)x; }));
                Press(o.Root, "選擇箭頭造型"); Spin(200); Check(menu != null && menu.Items.Count == 6 && menu.Opacity == 1, "箭頭選單可以打開"); Snapshot(menu, 220, 230, "e3-menu.png"); menu.IsOpen = false; o.SetStyle(Tool.Arrow, 0);
                for (int k = 0; k < 3; k++) { o.SetStyle(Tool.Pen, k); double y = 470 + 60 * k; o.Down(new Point(330, y), 1); for (int i = 0; i < 60; i++) o.MoveTo(new Point(330 + i * 8, y + 14 * Math.Sin(i / 5.0))); o.Up(new Point(810, y)); }
                Check(o.MarkCount == 10, "三種畫筆都能畫"); o.SetTool(Tool.None); Click(o, 330 + 15 * 8, 590 + 14 * Math.Sin(3)); Check(o.Picked != null && o.Picked.Style == (int)PenStyle.Highlighter, "可以選取螢光筆"); o.SetStyle(Tool.Pen, 1); Check(o.Picked.Style == 1 && o.MarkCount == 10, "修改已畫好的畫筆"); o.Undo();
                o.SetStyle(Tool.Number, 0); Click(o, 900, 250); o.SetStyle(Tool.Number, 1); Click(o, 1000, 250); Check(o.MarkCount == 12, "兩種編號都能畫"); byte[] mid = Px(o.Render(), 1000 - 300 - 14, 250 - 150, 1, 1); Check(mid[0] == 255 && mid[1] == 255 && mid[2] == 255, "只有邊框的編號中間是透明的");
                Check(string.Join(" ", new[] { 1, 9, 10, 11, 20, 21, 99, 100 }.Select(n => Mark.Chinese(n))) == "一 九 十 十一 二十 二十一 九十九 100", "中文數字"); o.SetStyle(Tool.Number, 2); Click(o, 1100, 250);
                for (int f = 0; f < 3; f++) { o.SetStyle(Tool.Text, f); Click(o, 880, 330 + f * 60); o.TypeText("重點文字 Abc"); }
                o.SetTool(Tool.None); Click(o, 900, 465); Check(o.Picked != null && o.Picked.Style == 2 && Math.Abs(Mark.FontSize(o.Picked.Size) - 30) < 0.1, "選取文字"); menu = null; Press(o.Root, "字體大小"); Spin(200); Check(menu != null && ((MenuItem)menu.Items[4]).IsChecked, "字體大小選單標出目前大小"); Snapshot(menu, 120, 400, "e7-size.png");
                ((MenuItem)menu.Items[7]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.IsOpen = false; Check(Math.Abs(Mark.FontSize(o.Picked.Size) - 48) < 0.1, "修改已寫好的字體大小"); o.SetStyle(Tool.Text, 1); Check(o.Picked.Style == 1, "修改已寫好的字型"); o.Undo(); o.Undo();
                o.Down(new Point(900, 465), 2); o.SetStyle(Tool.Text, 0); o.TypeText("邊打邊換字型"); Spin(50); o.Undo(); Check(o.MarkCount == 16, "編輯中換字型不會多出文字"); menu = null; Press(o.Root, "選擇字型"); Spin(200); Check(menu != null && menu.Items.Count == 3, "字型選單可以打開"); Snapshot(menu, 190, 120, "e8-fonts.png"); menu.IsOpen = false; o.SetTool(Tool.Text); Snapshot(o.Root, sw, sh, "e9-text.png"); o.SetTool(Tool.None);
                Button cp = Named(o.Root, "複製"); double mid2 = cp.TranslatePoint(new Point(0, cp.ActualHeight / 2), o.Root).Y, up = Named(o.Root, "釘選").TranslatePoint(new Point(), o.Root).Y, down = Named(o.Root, "儲存").TranslatePoint(new Point(0, cp.ActualHeight), o.Root).Y; Check(Math.Abs(mid2 - (up + down) / 2) < 2, "複製在兩排中間");
                foreach (string[] c in new[] { new[] { "文字辨識", "復原" }, new[] { "翻譯", "重做" }, new[] { "錄影", "取消" }, new[] { "釘選", "儲存" } }) Check(Math.Abs(MidX(o, c[0]) - MidX(o, c[1])) < 0.6, c[1] + "對齊" + c[0]);
                menu = null; Press(o.Root, "選擇畫筆"); Spin(200); Check(menu != null && menu.Items.Count == 3, "畫筆選單可以打開"); Snapshot(menu, 170, 120, "e5-pens.png"); menu.IsOpen = false; menu = null; Press(o.Root, "選擇編號樣式"); Spin(200); Check(menu != null && menu.Items.Count == 3, "編號選單可以打開"); Snapshot(menu, 190, 120, "e6-numbers.png"); menu.IsOpen = false;
                Snapshot(o.Root, sw, sh, "e4-arrows.png"); o.Finish("cancel");
            }
            else if (name == "windows")
            {
                PinWindow p = new PinWindow(d, new RECT { Left = -30000, Top = -30000 }); p.Show(); p.Zoom(0.5); Check(p.PixelSize == new Size(900, 500), "釘選視窗縮放"); p.Close();
                List<TextLine> l = Await(Ocr.Recognize(TextImage(new[] { "今天天氣很好我們一起去公園散步順便買一杯咖啡", "然後回家整理照片。" }, 20, 500)));
                TextWindow t = new TextWindow(l) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 }; t.Show(); Snapshot((FrameworkElement)t.Content, 540, 360, "6-text.png"); t.Close();
                SettingsWindow s = new SettingsWindow(delegate { }) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 }; s.Show(); Snapshot((FrameworkElement)s.Content, 424, 420, "7-settings.png"); s.Close();
                uint m, v; Check(Hotkey.Parse("Ctrl+Shift+A", out m, out v) && m == 0x4006 && v == 65, "快捷鍵解析"); Check(Hotkey.Format(ModifierKeys.None, Key.A) == null, "拒絕會影響打字的快捷鍵");
                foreach (string k in new[] { "Alt+1", "Alt+2", "Alt+3", "Alt+4", "Alt+5" }) { Hotkey.Parse(k, out m, out v); bool ok = Native.RegisterHotKey(IntPtr.Zero, 77, m, v); Native.UnregisterHotKey(IntPtr.Zero, 77); Check(ok, "預設快捷鍵沒有被佔用 " + k); }
                // The frame and bar must not be visible to screen capture.
                RECT mon = Native.MonitorAt(new POINT()).Bounds, r = new RECT { Left = mon.Left + 200, Top = mon.Top + 200, Right = mon.Left + 700, Bottom = mon.Top + 500 };
                Window back = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.Teal, Width = 10, Height = 10 }; back.Show(); Native.Place(back, r.Left - 60, r.Top - 60, 700, 560); Spin(300);
                string path = Path.Combine(outDir, "bar.mp4"); Recorder done = null; bool ended = false; RecordBar bar = new RecordBar(r, new Recorder(r, path, 30, false, false)); bar.Ended = delegate(Recorder x) { done = x; ended = true; };
                bar.Begin(); Spin(500); Snapshot((FrameworkElement)bar.Content, 210, 60, "8-bar.png");
                byte[] q = Px(Native.CaptureScreen(new RECT { Left = r.Left - 50, Top = r.Top - 50, Right = r.Left + 600, Bottom = r.Bottom + 120 }), 0, 0, 650, 470); int odd = 0; for (int i = 0; i < q.Length; i += 4) if (Math.Abs(q[i] - 128) > 3 || Math.Abs(q[i + 1] - 128) > 3 || q[i + 2] > 3) odd++;
                Check(odd == 0, "紅框和控制列不會被錄進影片（異常像素 " + odd + "）");
                Spin(4000); bar.Stop(); for (int i = 0; i < 50 && !ended; i++) Spin(100); back.Close();
                Check(done != null && done.Error == null && done.Frames > 30 && new FileInfo(path).Length > 1000, "倒數、錄影、停止流程完整");
            }
        }
    }
}
