using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    public enum Mode { Snap, Ocr, Record, Translate }

    /// <summary>
    /// Full-screen window showing a frozen picture of one monitor, on which the user picks an area.
    /// Everything inside is laid out in physical pixels, whatever the display scaling.
    /// </summary>
    public class Overlay : Window
    {
        /// <summary>Called once with "copy", "save", "pin", "ocr", "translate", "record" or "cancel".</summary>
        public Action<string, BitmapSource, RECT> Done;
        public bool Warmup;

        readonly BitmapSource shot; readonly RECT mon; readonly double s; readonly List<Rect> windows; Mode mode;
        readonly int W, H;
        readonly Canvas root = new Canvas(), textHost = new Canvas();
        readonly Layer markLayer = new Layer(), chrome = new Layer();
        readonly Border bar = new Border(); readonly StackPanel barRows = new StackPanel();
        readonly Dictionary<Tool, Button> toolButtons = new Dictionary<Tool, Button>();
        StackPanel styleRow, noteRow; Button translateButton;
        Tool shape = Tool.Box;
        Drawing patch; Rect patchAt; bool patchOn, busy, noteBad; int request; string note; // translation painted over the selection

        Rect sel = Rect.Empty, startSel, hover = Rect.Empty; Point start, mouse; int drag = -1; bool finished;
        const int NewSel = 9, Drawing = 10, Move = 8;
        Tool tool; Color color = Color.FromRgb(0xFF, 0x3B, 0x30); double size = 4;
        readonly List<Mark> marks = new List<Mark>(), undone = new List<Mark>(); Mark cur; TextBox box;
        static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x2E, 0x9B, 0xFF)));

        static Brush Freeze(Brush b) { b.Freeze(); return b; }

        public Overlay(BitmapSource shot, RECT mon, double scale, List<RECT> wins, Mode mode)
        {
            this.shot = shot; this.mon = mon; s = scale; this.mode = mode; W = mon.W; H = mon.H;
            Rect all = new Rect(0, 0, W, H);
            windows = wins.Select(r => Rect.Intersect(all, new Rect(r.Left - mon.Left, r.Top - mon.Top, r.W, r.H))).Where(r => !r.IsEmpty && r.Width > 20 && r.Height > 20).ToList();

            Title = "QuickSnap"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Background = Brushes.Black; UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.Manual;
            Left = mon.Left / s; Top = mon.Top / s; Width = W / s; Height = H / s;

            root.Width = W; root.Height = H; root.LayoutTransform = new ScaleTransform(1 / s, 1 / s);
            root.HorizontalAlignment = HorizontalAlignment.Left; root.VerticalAlignment = VerticalAlignment.Top;
            Image img = new Image { Source = shot, Width = W, Height = H };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            foreach (FrameworkElement e in new FrameworkElement[] { markLayer, chrome }) { e.Width = W; e.Height = H; }
            RenderOptions.SetBitmapScalingMode(chrome, BitmapScalingMode.NearestNeighbor); // crisp magnifier
            markLayer.Paint = PaintMarks; chrome.Paint = PaintChrome;
            root.Children.Add(img); root.Children.Add(markLayer); root.Children.Add(chrome); root.Children.Add(textHost); root.Children.Add(bar);
            BuildBar(); Content = root;

            img.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                img.CaptureMouse(); Down(e.GetPosition(root), e.ClickCount); e.Handled = true;
            };
            img.MouseMove += delegate(object o, MouseEventArgs e) { MoveTo(e.GetPosition(root)); };
            img.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { img.ReleaseMouseCapture(); Up(e.GetPosition(root)); };
            img.MouseRightButtonUp += delegate { Back(); };
            img.MouseWheel += delegate(object o, MouseWheelEventArgs e) { Wheel(e.Delta > 0 ? 1 : -1); };
            PreviewKeyDown += OnKey;
            ContentRendered += delegate { if (!Warmup && !IsActive && !finished) Native.TakeKeyboard(this); };
            SourceInitialized += delegate { Native.Place(this, mon.Left, mon.Top, W, H); };
            Loaded += delegate
            {
                Native.Place(this, mon.Left, mon.Top, W, H); if (Warmup) return;
                Native.TakeKeyboard(this);
                POINT p; Native.GetCursorPos(out p); MoveTo(new Point(p.X - mon.Left, p.Y - mon.Top));
            };
        }

        public Rect Selection { get { return sel; } }
        public int MarkCount { get { return marks.Count; } }
        public void Select(Rect r) { sel = Clamp(r); Refresh(); }

        // ---------- mouse ----------
        public void Down(Point p, int clicks)
        {
            CommitText(); start = p; startSel = sel;
            if (clicks == 2 && tool == Tool.None && !sel.IsEmpty && sel.Contains(p)) { if (mode == Mode.Snap) Finish("copy"); return; }
            int h = Hit(p);
            if (h >= 0 && h < 8) drag = h;
            else if (h == Move && tool == Tool.None) drag = Move;
            else if (h == Move) BeginMark(p);
            else if (tool == Tool.None) { drag = NewSel; DropTranslation(); }
        }

        public void MoveTo(Point p)
        {
            mouse = new Point(Math.Max(0, Math.Min(W - 1, p.X)), Math.Max(0, Math.Min(H - 1, p.Y)));
            Vector d = mouse - start;
            if (drag == NewSel) { if (d.Length >= 4) sel = Clamp(new Rect(start, new Point(mouse.X + (d.X >= 0 ? 1 : 0), mouse.Y + (d.Y >= 0 ? 1 : 0)))); }
            else if (drag == Move) sel = new Rect(Math.Max(0, Math.Min(W - startSel.Width, Math.Round(startSel.X + d.X))), Math.Max(0, Math.Min(H - startSel.Height, Math.Round(startSel.Y + d.Y))), startSel.Width, startSel.Height);
            else if (drag >= 0 && drag < 8) sel = Resize(startSel, drag, d);
            else if (drag == Drawing)
            {
                Point q = new Point(Math.Max(sel.Left, Math.Min(sel.Right, mouse.X)), Math.Max(sel.Top, Math.Min(sel.Bottom, mouse.Y)));
                if (cur.Kind == Tool.Pen) cur.Points.Add(q);
                else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) q = Constrain(cur, q);
                cur.B = q;
            }
            else hover = sel.IsEmpty ? windows.FirstOrDefault(r => r.Contains(mouse)) : Rect.Empty;
            if (hover.Width == 0) hover = Rect.Empty;
            if (drag < 0) Cursor = CursorFor(Hit(mouse));
            Refresh();
        }

        public void Up(Point p)
        {
            int was = drag; if (drag < 0) return;
            MoveTo(p); drag = -1;
            if (was == Drawing) { if (!cur.IsEmpty) { marks.Add(cur); undone.Clear(); } cur = null; }
            if (was == NewSel && (p - start).Length < 4) sel = startSel.IsEmpty ? (hover.IsEmpty ? sel : hover) : Rect.Empty;
            hover = Rect.Empty;
            if (was == NewSel && !sel.IsEmpty && mode == Mode.Ocr) { Finish("ocr"); return; }
            if (was == NewSel && !sel.IsEmpty && mode == Mode.Translate) { mode = Mode.Snap; Translate(false); }
            Refresh();
        }

        public void Wheel(int dir)
        {
            if (sel.IsEmpty) return;
            if (tool != Tool.None) { size = Math.Max(1, Math.Min(20, size + dir)); UpdateStyle(); return; }
            double k = dir > 0 ? 1.05 : 1 / 1.05, w = Math.Min(W, sel.Width * k), h = Math.Min(H, sel.Height * k);
            if (w < 16 || h < 16) return;
            sel = Clamp(new Rect(sel.X + (sel.Width - w) / 2, sel.Y + (sel.Height - h) / 2, w, h)); Refresh();
        }

        void Back()
        {
            if (box != null) { CancelText(); return; }
            if (tool != Tool.None) { SetTool(Tool.None); return; }
            if (!sel.IsEmpty && marks.Count == 0) { sel = Rect.Empty; Refresh(); return; }
            Finish("cancel");
        }

        static Point Constrain(Mark m, Point q)
        {
            Vector d = q - m.A;
            if (m.Kind == Tool.Arrow)
            {
                double a = Math.Round(Math.Atan2(d.Y, d.X) / (Math.PI / 4)) * Math.PI / 4;
                return m.A + new Vector(Math.Cos(a), Math.Sin(a)) * d.Length;
            }
            double n = Math.Min(Math.Abs(d.X), Math.Abs(d.Y));
            return new Point(m.A.X + n * Math.Sign(d.X), m.A.Y + n * Math.Sign(d.Y));
        }

        Rect Clamp(Rect r)
        {
            double l = Math.Max(0, Math.Round(r.Left)), t = Math.Max(0, Math.Round(r.Top));
            double rr = Math.Min(W, Math.Round(r.Right)), b = Math.Min(H, Math.Round(r.Bottom));
            return new Rect(l, t, Math.Max(1, rr - l), Math.Max(1, b - t));
        }

        Rect Resize(Rect r, int h, Vector d)
        {
            double l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
            if (h == 0 || h == 6 || h == 7) l += d.X; if (h == 2 || h == 3 || h == 4) rr += d.X;
            if (h <= 2) t += d.Y; if (h >= 4 && h <= 6) b += d.Y;
            return Clamp(new Rect(new Point(l, t), new Point(rr, b)));
        }

        // Handles run clockwise from the top-left corner.
        static Point[] Handles(Rect r)
        {
            double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            return new[] { r.TopLeft, new Point(cx, r.Top), r.TopRight, new Point(r.Right, cy), r.BottomRight, new Point(cx, r.Bottom), r.BottomLeft, new Point(r.Left, cy) };
        }

        int Hit(Point p)
        {
            if (sel.IsEmpty) return -1;
            Point[] hs = Handles(sel); double reach = 9 * s;
            for (int i = 0; i < 8; i += 2) if (Math.Abs(p.X - hs[i].X) <= reach && Math.Abs(p.Y - hs[i].Y) <= reach) return i;
            double edge = 5 * s; bool inX = p.X > sel.Left && p.X < sel.Right, inY = p.Y > sel.Top && p.Y < sel.Bottom;
            if (inX && Math.Abs(p.Y - sel.Top) <= edge) return 1;
            if (inX && Math.Abs(p.Y - sel.Bottom) <= edge) return 5;
            if (inY && Math.Abs(p.X - sel.Right) <= edge) return 3;
            if (inY && Math.Abs(p.X - sel.Left) <= edge) return 7;
            return sel.Contains(p) ? Move : -1;
        }

        Cursor CursorFor(int h)
        {
            switch (h)
            {
                case 0: case 4: return Cursors.SizeNWSE;
                case 2: case 6: return Cursors.SizeNESW;
                case 1: case 5: return Cursors.SizeNS;
                case 3: case 7: return Cursors.SizeWE;
                case Move: return tool == Tool.None ? Cursors.SizeAll : tool == Tool.Text ? Cursors.IBeam : Cursors.Cross;
            }
            return tool == Tool.None ? Cursors.Cross : Cursors.Arrow;
        }

        // ---------- marks ----------
        void BeginMark(Point p)
        {
            Mark m = new Mark { Kind = tool, A = p, B = p, Color = color, Size = size * s };
            if (tool == Tool.Text) { StartText(p); return; }
            if (tool == Tool.Number) { m.Number = marks.Count(x => x.Kind == Tool.Number) + 1; marks.Add(m); undone.Clear(); Refresh(); return; }
            if (tool == Tool.Pen) m.Points = new List<Point> { p };
            cur = m; drag = Drawing;
        }

        void StartText(Point p)
        {
            double fs = Mark.FontSize(size * s);
            box = new TextBox
            {
                FontFamily = new FontFamily("Microsoft JhengHei UI"), FontWeight = FontWeights.Bold, FontSize = fs, Foreground = new SolidColorBrush(color), CaretBrush = new SolidColorBrush(color),
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), BorderBrush = Accent, BorderThickness = new Thickness(1), Padding = new Thickness(0),
                AcceptsReturn = true, MinWidth = fs * 3, Tag = p
            };
            Canvas.SetLeft(box, p.X - 3); Canvas.SetTop(box, p.Y - 1);
            textHost.Children.Add(box); TextBox b = box;
            Dispatcher.BeginInvoke(new Action(delegate { b.Focus(); Keyboard.Focus(b); }), System.Windows.Threading.DispatcherPriority.Input);
        }
        void CancelText() { if (box == null) return; textHost.Children.Remove(box); box = null; Focus(); }
        void CommitText()
        {
            if (box == null) return;
            Mark m = new Mark { Kind = Tool.Text, A = (Point)box.Tag, Text = box.Text.TrimEnd(), Color = ((SolidColorBrush)box.Foreground).Color, Size = (box.FontSize - 12) / 3.2 };
            CancelText(); if (!m.IsEmpty) { marks.Add(m); undone.Clear(); }
            Refresh();
        }
        public void TypeText(string t) { box.Text = t; CommitText(); }

        public void Undo() { if (box != null) { CancelText(); return; } if (marks.Count > 0) { undone.Add(marks[marks.Count - 1]); marks.RemoveAt(marks.Count - 1); Refresh(); } }
        public void Redo() { if (undone.Count > 0) { marks.Add(undone[undone.Count - 1]); undone.RemoveAt(undone.Count - 1); Refresh(); } }

        // ---------- translation ----------
        public bool Translated { get { return patchOn; } }
        public string Note { get { return note; } }
        void DropTranslation() { request++; patch = null; patchOn = busy = false; SetNote(null, false); }
        void SetNote(string text, bool bad) { note = text; noteBad = bad; UpdateNote(); Refresh(); }

        /// <summary>Replaces the text in the selection with its translation; pressing again switches between the two.</summary>
        public async void Translate(bool again)
        {
            CommitText();
            if (!again && patchAt == sel && busy) return;
            if (!again && patchAt == sel && patch != null) { patchOn = !patchOn; SetNote(patchOn ? "已顯示譯文，再按一次「翻譯」看原文" : "已顯示原文，再按一次「翻譯」看譯文", false); return; }
            int mine = ++request; Rect at = sel; patchAt = at; patch = null; patchOn = false; busy = true; SetNote("翻譯中…", false);
            string text, target = App.Cfg.Target; Drawing d = null;
            try
            {
                List<TextLine> l = await Ocr.Recognize(new CroppedBitmap(shot, new Int32Rect((int)at.X, (int)at.Y, (int)at.Width, (int)at.Height)), true);
                if (l.Count == 0) text = "這個範圍沒有找到文字。";
                else
                {
                    string words = Ocr.Merge(l), result = mine == request ? await Translator.Run(words, target) : "";
                    if (mine != request || finished) return;
                    d = Cover.Build(shot, at, Ocr.Paragraphs(l), result); text = "已翻譯成" + Translator.Name(Translator.Resolve(target, words)) + "，再按一次「翻譯」看原文";
                }
            }
            catch (TranslateException ex) { text = ex.Message; }
            catch (Exception ex) { text = "翻譯失敗：" + ex.Message; }
            if (mine != request || finished) return;
            busy = false; patch = d; patchOn = d != null; SetNote(text, d == null);
        }

        void UpdateNote()
        {
            if (noteRow == null) return;
            Ui.Mark(translateButton, patchOn);
            noteRow.Children.Clear(); noteRow.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible; if (note == null) return;
            noteRow.Children.Add(new TextBlock { Text = note, Foreground = noteBad ? Brushes.Orange : Ui.Soft, FontSize = 12, MaxWidth = 380, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            if (!busy) noteRow.Children.Add(Ui.Push("文字視窗", false, delegate { Finish("translate"); }));
        }

        // ---------- keyboard ----------
        void OnKey(object o, KeyEventArgs e)
        {
            Key k = e.Key == Key.System ? e.SystemKey : e.Key; bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (box != null)
            {
                if (k == Key.Escape) { CancelText(); e.Handled = true; }
                else if (k == Key.Enter && ctrl) { CommitText(); e.Handled = true; }
                return;
            }
            e.Handled = true;
            if (k == Key.Escape) { if (tool != Tool.None) SetTool(Tool.None); else Finish("cancel"); }
            else if (k == Key.C && sel.IsEmpty) { App.SetText(HexAt(mouse)); Finish("cancel"); }
            else if (sel.IsEmpty) e.Handled = false;
            else if (k == Key.Enter) Finish(mode == Mode.Record ? "record" : "copy");
            else if (ctrl && k == Key.C) Finish("copy");
            else if (ctrl && k == Key.S) Finish("save");
            else if (ctrl && k == Key.Z) Undo();
            else if (ctrl && k == Key.Y) Redo();
            else if (ctrl && k == Key.A) Select(new Rect(0, 0, W, H));
            else if (k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down)
            {
                double n = ctrl ? 10 : 1, x = k == Key.Left ? -n : k == Key.Right ? n : 0, y = k == Key.Up ? -n : k == Key.Down ? n : 0;
                Nudge(x, y, shift);
            }
            else e.Handled = false;
        }

        public void Nudge(double x, double y, bool resize)
        {
            if (resize) sel = Clamp(new Rect(sel.X, sel.Y, Math.Max(1, sel.Width + x), Math.Max(1, sel.Height + y)));
            else sel = new Rect(Math.Max(0, Math.Min(W - sel.Width, sel.X + x)), Math.Max(0, Math.Min(H - sel.Height, sel.Y + y)), sel.Width, sel.Height);
            Refresh();
        }

        // ---------- result ----------
        public BitmapSource Render()
        {
            CommitText();
            Int32Rect r = new Int32Rect((int)sel.X, (int)sel.Y, (int)sel.Width, (int)sel.Height);
            CroppedBitmap crop = new CroppedBitmap(shot, r);
            BitmapSource result = crop;
            if (marks.Count > 0 || patchOn)
            {
                DrawingVisual v = new DrawingVisual();
                using (DrawingContext dc = v.RenderOpen())
                {
                    dc.DrawImage(crop, new Rect(0, 0, r.Width, r.Height));
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, r.Width, r.Height)));
                    dc.PushTransform(new TranslateTransform(-r.X, -r.Y));
                    if (patchOn) dc.DrawDrawing(patch);
                    foreach (Mark m in marks) m.Draw(dc, shot);
                }
                RenderTargetBitmap rt = new RenderTargetBitmap(r.Width, r.Height, 96, 96, PixelFormats.Pbgra32); rt.Render(v);
                result = new FormatConvertedBitmap(rt, PixelFormats.Bgr32, null, 0);
            }
            BitmapSource copy = new WriteableBitmap(result); copy.Freeze(); return copy; // lets go of the full-screen picture
        }

        public void Finish(string what)
        {
            if (finished || (sel.IsEmpty && what != "cancel")) return;
            if (what == "translate") patchOn = false; // the text window starts from the original words
            BitmapSource img = what == "cancel" || what == "record" ? null : Render();
            finished = true;
            RECT r = new RECT();
            if (!sel.IsEmpty) { r.Left = mon.Left + (int)sel.Left; r.Top = mon.Top + (int)sel.Top; r.Right = mon.Left + (int)sel.Right; r.Bottom = mon.Top + (int)sel.Bottom; }
            Close();
            if (Done != null) Done(what, img, r);
        }

        // ---------- painting ----------
        void Refresh() { markLayer.InvalidateVisual(); chrome.InvalidateVisual(); PlaceBar(); }

        void PaintMarks(DrawingContext dc)
        {
            if (sel.IsEmpty) return;
            dc.PushClip(new RectangleGeometry(sel));
            if (patchOn) dc.DrawDrawing(patch);
            foreach (Mark m in marks) m.Draw(dc, shot);
            if (cur != null && !cur.IsEmpty) cur.Draw(dc, shot);
            dc.Pop();
        }

        static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(115, 0, 0, 0))), Label = Freeze(new SolidColorBrush(Color.FromArgb(225, 28, 30, 34)));
        FormattedText Txt(string t, double sz)
        {
            return new FormattedText(t, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Microsoft JhengHei UI"), sz * s, Brushes.White, 1.0);
        }
        void Badge(DrawingContext dc, FormattedText t, double x, double y)
        {
            double px = 8 * s, py = 4 * s;
            dc.DrawRoundedRectangle(Label, null, new Rect(x, y, t.Width + px * 2, t.Height + py * 2), 5 * s, 5 * s); dc.DrawText(t, new Point(x + px, y + py));
        }

        void PaintChrome(DrawingContext dc)
        {
            Rect f = sel.IsEmpty ? hover : sel;
            if (f.IsEmpty) dc.DrawRectangle(Dim, null, new Rect(0, 0, W, H));
            else
            {
                dc.DrawRectangle(Dim, null, new Rect(0, 0, W, f.Top)); dc.DrawRectangle(Dim, null, new Rect(0, f.Bottom, W, Math.Max(0, H - f.Bottom)));
                dc.DrawRectangle(Dim, null, new Rect(0, f.Top, f.Left, f.Height)); dc.DrawRectangle(Dim, null, new Rect(f.Right, f.Top, Math.Max(0, W - f.Right), f.Height));
                double bw = Math.Max(1, Math.Round(1.5 * s));
                dc.DrawRectangle(null, new Pen(Accent, bw), new Rect(f.X - bw / 2, f.Y - bw / 2, f.Width + bw, f.Height + bw));
            }
            if (!sel.IsEmpty)
            {
                foreach (Point p in Handles(sel)) dc.DrawEllipse(Brushes.White, new Pen(Accent, 1.5 * s), p, 4.5 * s, 4.5 * s);
                FormattedText t = Txt((int)sel.Width + " × " + (int)sel.Height, 12); double y = sel.Top - t.Height - 14 * s;
                Badge(dc, t, Math.Min(sel.Left, W - t.Width - 16 * s), y < 0 ? sel.Top + 6 * s : y);
            }
            if (sel.IsEmpty && drag < 0)
            {
                FormattedText t = Txt(mode == Mode.Ocr ? "框選要辨識文字的範圍　·　Esc 取消" : mode == Mode.Translate ? "框選要翻譯的範圍　·　Esc 取消" : mode == Mode.Record ? "框選要錄影的範圍，或點一下選取視窗　·　Esc 取消" : "拖曳框選，或點一下選取視窗　·　C 複製顏色　·　Esc 取消", 13);
                Badge(dc, t, (W - t.Width) / 2, 24 * s);
            }
            if ((sel.IsEmpty && drag < 0) || drag == NewSel || (drag >= 0 && drag < 8)) PaintMagnifier(dc);
        }

        string HexAt(Point p)
        {
            byte[] b = new byte[4]; shot.CopyPixels(new Int32Rect((int)p.X, (int)p.Y, 1, 1), b, 4, 0);
            return string.Format("#{0:X2}{1:X2}{2:X2}", b[2], b[1], b[0]);
        }

        void PaintMagnifier(DrawingContext dc)
        {
            const int n = 15; double cell = Math.Round(7 * s), sz = n * cell, foot = 24 * s, gap = 22 * s;
            double x = mouse.X + gap, y = mouse.Y + gap;
            if (x + sz > W) x = mouse.X - gap - sz; if (y + sz + foot > H) y = mouse.Y - gap - sz - foot;
            byte[] px = new byte[n * n * 4]; int cx = (int)mouse.X - n / 2, cy = (int)mouse.Y - n / 2;
            int l = Math.Max(0, cx), t = Math.Max(0, cy), r = Math.Min(W, cx + n), b = Math.Min(H, cy + n);
            shot.CopyPixels(new Int32Rect(l, t, r - l, b - t), px, n * 4, (t - cy) * n * 4 + (l - cx) * 4);
            dc.DrawImage(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgr32, null, px, n * 4), new Rect(x, y, sz, sz));
            dc.DrawRectangle(null, new Pen(Accent, 2), new Rect(x + n / 2 * cell, y + n / 2 * cell, cell, cell));
            dc.DrawRectangle(Label, null, new Rect(x, y + sz, sz, foot));
            FormattedText ft = Txt((int)mouse.X + ", " + (int)mouse.Y + "  " + HexAt(mouse), 10); dc.DrawText(ft, new Point(x + (sz - ft.Width) / 2, y + sz + (foot - ft.Height) / 2));
            dc.DrawRectangle(null, new Pen(Accent, 2), new Rect(x, y, sz, sz + foot));
        }

        // ---------- toolbar ----------
        void BuildBar()
        {
            bar.Child = barRows; bar.Background = new SolidColorBrush(Color.FromRgb(0x24, 0x26, 0x2B)); bar.CornerRadius = new CornerRadius(8); bar.Padding = new Thickness(5);
            bar.LayoutTransform = new ScaleTransform(s, s); bar.Visibility = Visibility.Collapsed; bar.Cursor = Cursors.Arrow;
            FillBar();
        }

        void FillBar()
        {
            barRows.Children.Clear(); toolButtons.Clear(); styleRow = noteRow = null;
            if (mode == Mode.Record)
            {
                StackPanel row = Row(); barRows.Children.Add(row);
                row.Children.Add(Ui.Toggle("\uE767", "系統聲音", "錄下電腦播放的聲音", App.Cfg.SystemSound, delegate(bool v) { App.Cfg.SystemSound = v; }));
                row.Children.Add(Ui.Toggle("\uE720", "麥克風", "錄下你說話的聲音", App.Cfg.Mic, delegate(bool v) { App.Cfg.Mic = v; }));
                row.Children.Add(Ui.Sep());
                row.Children.Add(Ui.Tool("\uE740", "全螢幕", "選取整個螢幕 (Ctrl+A)", delegate { Select(new Rect(0, 0, W, H)); }));
                row.Children.Add(Ui.Tool("\uE7C8", "開始錄影", "Enter", delegate { Finish("record"); }, Color.FromRgb(0xFF, 0x5A, 0x50)));
                row.Children.Add(Ui.Tool("\uE711", "取消", "Esc", delegate { Finish("cancel"); }));
                return;
            }
            StackPanel draw = Row(), edit = Row(); barRows.Children.Add(draw); barRows.Children.Add(edit);
            string[] look = Shapes[shape]; AddTool(draw, Tool.Box, look[0], "形狀", look[1]);
            draw.Children.Add(Ui.Drop("選擇形狀", m => { foreach (KeyValuePair<Tool, string[]> p in Shapes) { Tool t = p.Key; Ui.Choice(m, p.Value[1], t == shape, delegate { SetTool(t); }); } }));
            AddTool(draw, Tool.Arrow, "↗", "箭頭"); AddTool(draw, Tool.Pen, "\uE70F", "畫筆"); AddTool(draw, Tool.Text, "\uE8D2", "文字"); AddTool(draw, Tool.Number, "①", "編號");
            draw.Children.Add(Ui.Sep());
            draw.Children.Add(Ui.Tool("\uE8C1", "文字辨識", "把圖片裡的字變成可複製的文字", delegate { Finish("ocr"); }));
            draw.Children.Add(translateButton = Ui.Tool("\uE774", "翻譯", "直接把圖片裡的字換成譯文（文字會傳給 Google）", delegate { Translate(false); }));
            draw.Children.Add(Ui.Drop("選擇翻譯語言", m => { foreach (string[] l in Translator.Languages) { string code = l[0]; Ui.Choice(m, l[1], code == App.Cfg.Target, delegate { App.Cfg.Target = code; App.Cfg.Save(); Translate(true); }); } }));
            draw.Children.Add(Ui.Tool("\uE714", "錄影", "錄製這個範圍", delegate { CommitText(); SetTool(Tool.None); mode = Mode.Record; FillBar(); Refresh(); }));
            draw.Children.Add(Ui.Tool("\uE718", "釘選", "讓截圖浮在畫面最上層", delegate { Finish("pin"); }));

            edit.Children.Add(Ui.Tool("\uE7A7", "復原", "Ctrl+Z", Undo)); edit.Children.Add(Ui.Tool("\uE7A6", "重做", "Ctrl+Y", Redo));
            edit.Children.Add(Ui.Tool("\uE711", "取消", "Esc", delegate { Finish("cancel"); })); edit.Children.Add(Ui.Tool("\uE74E", "儲存", "Ctrl+S", delegate { Finish("save"); }));
            edit.Children.Add(Ui.Sep()); edit.Children.Add(Ui.Tool("\uE8C8", "複製", "Enter 或按兩下", delegate { Finish("copy"); }, Color.FromRgb(0x4C, 0xC3, 0x8A)));

            styleRow = Row(); styleRow.Margin = new Thickness(6, 4, 0, 3); barRows.Children.Add(styleRow);
            noteRow = Row(); noteRow.Margin = new Thickness(6, 6, 2, 3); barRows.Children.Add(noteRow);
            UpdateStyle(); UpdateNote();
        }

        static readonly Dictionary<Tool, string[]> Shapes = new Dictionary<Tool, string[]> { { Tool.Box, new[] { "\uE739", "方框" } }, { Tool.Ellipse, new[] { "\uEA3A", "圓圈" } }, { Tool.Mosaic, new[] { "▦", "馬賽克" } } };
        static StackPanel Row() { return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; }

        void AddTool(Panel row, Tool t, string icon, string name, string tip = null)
        {
            Button b = Ui.Tool(icon, name, tip, delegate { Tool u = t == Tool.Box ? shape : t; SetTool(tool == u ? Tool.None : u); }); toolButtons[t] = b; row.Children.Add(b);
        }

        public void SetTool(Tool t)
        {
            CommitText(); tool = t; bool isShape = Shapes.ContainsKey(t);
            if (isShape && t != shape) { shape = t; FillBar(); }
            foreach (KeyValuePair<Tool, Button> p in toolButtons) Ui.Mark(p.Value, p.Key == (isShape ? Tool.Box : t)); // all shapes share one button
            UpdateStyle(); Refresh();
        }

        void UpdateStyle()
        {
            if (styleRow == null) return;
            styleRow.Visibility = tool == Tool.None ? Visibility.Collapsed : Visibility.Visible; styleRow.Children.Clear();
            foreach (double v in new[] { 2.0, 4.0, 8.0 })
            {
                double val = v; double d = 5 + v * 1.3;
                styleRow.Children.Add(Ui.Dot(d, Colors.White, Math.Abs(size - v) < 1, v == 2 ? "細" : v == 4 ? "中" : "粗", delegate { size = val; UpdateStyle(); }));
            }
            if (tool != Tool.Mosaic)
            {
                styleRow.Children.Add(Ui.Sep());
                foreach (string c in new[] { "#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#2E9BFF", "#AF52DE", "#FFFFFF", "#111111" })
                {
                    Color cc = (Color)ColorConverter.ConvertFromString(c);
                    styleRow.Children.Add(Ui.Dot(18, cc, cc == color, c, delegate { color = cc; if (box != null) { box.Foreground = new SolidColorBrush(cc); box.CaretBrush = box.Foreground; } UpdateStyle(); }));
                }
            }
            PlaceBar();
        }

        void PlaceBar()
        {
            bool show = !sel.IsEmpty && drag != NewSel && mode != Mode.Ocr;
            bar.Visibility = show ? Visibility.Visible : Visibility.Collapsed; if (!show) return;
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = bar.DesiredSize.Width, h = bar.DesiredSize.Height, gap = 10 * s;
            double x = Math.Max(4, Math.Min(W - w - 4, sel.Right - w)), y = sel.Bottom + gap;
            if (y + h > H) y = sel.Top - h - gap - (sel.Top > h + gap + 34 * s ? 30 * s : 0);
            if (y < 0) y = sel.Bottom - h - gap;
            Canvas.SetLeft(bar, Math.Round(x)); Canvas.SetTop(bar, Math.Round(y));
        }
        public Rect BarBounds { get { return bar.Visibility != Visibility.Visible ? Rect.Empty : new Rect(Canvas.GetLeft(bar), Canvas.GetTop(bar), bar.DesiredSize.Width, bar.DesiredSize.Height); } }
        public Canvas Root { get { return root; } }
    }
}
