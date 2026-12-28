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
        readonly Border bar = new Border(); readonly Grid barRows = new Grid();
        readonly Dictionary<Tool, Button> toolButtons = new Dictionary<Tool, Button>();
        StackPanel styleRow, noteRow; Button translateButton;
        Tool shape = Tool.Box; static readonly Dictionary<Tool, int> styles = new Dictionary<Tool, int> { { Tool.Arrow, 0 }, { Tool.Pen, 0 }, { Tool.Text, 0 }, { Tool.Number, 0 } }; Rect glassAt;
        Drawing patch; Rect patchAt; bool patchOn, busy, noteBad; int request; string note; // translation painted over the selection

        Rect sel = Rect.Empty, startSel, hover = Rect.Empty; Point start, mouse; int drag = -1; bool finished;
        const int NewSel = 9, Drawing = 10, Move = 8, MoveMark = 11, Grip0 = 12; // Grip0 + n: handle n of the selected mark
        Tool tool; Color color = Color.FromRgb(0xFF, 0x3B, 0x30); double size = 4, letters = 20; // letters: text height before screen scaling
        List<Mark> marks = new List<Mark>(); readonly List<List<Mark>> past = new List<List<Mark>>(), future = new List<List<Mark>>(); string lastEdit;
        Mark cur, picked, before, editing; bool moved; TextBox box; // editing: the text mark that is open in the box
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
        public Mark Picked { get { return picked; } }
        public void Select(Rect r) { sel = Clamp(r); Refresh(); }

        // ---------- mouse ----------
        public void Down(Point p, int clicks)
        {
            bool typed = box != null; CommitText(); start = p; startSel = sel; moved = false;
            int g = Grip(p); Mark at = MarkAt(p);
            if (clicks == 2 && at != null) { if (at.Kind == Tool.Text) EditText(at); return; }
            if (clicks == 2 && tool == Tool.None && !sel.IsEmpty && sel.Contains(p)) { if (mode == Mode.Snap) Finish("copy"); return; }
            int h = Hit(p);
            if (typed && h == Move) return; // this click only finished the text
            if (g >= 0) { drag = Grip0 + g; before = picked.Copy(); return; }
            if (h >= 0 && h < 8) { drag = h; return; }
            Pick(at);
            if (at != null) { drag = MoveMark; before = at.Copy(); }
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
            else if (drag >= MoveMark)
            {
                if (!moved && d.Length >= 3) { Save(null); moved = true; }
                if (moved) Reshape(d);
            }
            else hover = sel.IsEmpty ? windows.FirstOrDefault(r => r.Contains(mouse)) : Rect.Empty;
            if (hover.Width == 0) hover = Rect.Empty;
            if (drag < 0) { int g = Grip(mouse); Cursor = g >= 0 ? (picked.Kind == Tool.Arrow ? Cursors.SizeAll : CursorFor(g)) : MarkAt(mouse) != null ? Cursors.Hand : CursorFor(Hit(mouse)); }
            Refresh();
        }

        public void Up(Point p)
        {
            int was = drag; if (drag < 0) return;
            MoveTo(p); drag = -1;
            if (was == Drawing) { if (!cur.IsEmpty) { Save(null); marks.Add(cur); } else Pick(Find(p)); cur = null; }
            if (was == Move && (p - start).Length < 4) Pick(Find(p)); // a click, not a drag
            if (was == MoveMark && !moved && tool == Tool.Text && picked.Kind == Tool.Text) EditText(picked);
            if (was == NewSel && (p - start).Length < 4) sel = startSel.IsEmpty ? (hover.IsEmpty ? sel : hover) : Rect.Empty;
            hover = Rect.Empty;
            if (was == NewSel && !sel.IsEmpty && mode == Mode.Ocr) { Finish("ocr"); return; }
            if (was == NewSel && !sel.IsEmpty && mode == Mode.Translate) { mode = Mode.Snap; Translate(false); }
            Refresh();
        }

        public void Wheel(int dir)
        {
            if (sel.IsEmpty) return;
            if (Kind == Tool.Text) { letters = Math.Max(8, Math.Min(200, letters + dir)); Restyle("size"); return; }
            if (tool != Tool.None || picked != null) { size = Math.Max(1, Math.Min(20, size + dir)); Restyle("size"); return; }
            double k = dir > 0 ? 1.05 : 1 / 1.05, w = Math.Min(W, sel.Width * k), h = Math.Min(H, sel.Height * k);
            if (w < 16 || h < 16) return;
            sel = Clamp(new Rect(sel.X + (sel.Width - w) / 2, sel.Y + (sel.Height - h) / 2, w, h)); Refresh();
        }

        void Back()
        {
            if (box != null) { CancelText(); return; }
            if (picked != null) { Pick(null); return; }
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
        void Save(string what) // before every change; a run of the same small change is one step
        {
            if (what != null && what == lastEdit) return;
            past.Add(marks.Select(m => m.Copy()).ToList()); future.Clear(); lastEdit = what;
        }
        /// <summary>What the style row applies to.</summary>
        Tool Kind { get { return box != null ? Tool.Text : picked != null ? picked.Kind : tool; } }
        void Pick(Mark m)
        {
            lastEdit = null; if (m == picked) return;
            picked = m; if (m != null) { color = m.Color; if (m.Kind == Tool.Text) letters = Math.Round(Mark.FontSize(m.Size) / s); else size = m.Size / s; }
            UpdateStyle(); Refresh();
        }
        // With a tool in hand only its own kind reacts, so that new marks can start on top of others.
        Mark MarkAt(Point p) { return mode == Mode.Record || Hit(p) != Move ? null : marks.LastOrDefault(m => (m == picked || tool == Tool.None || (tool == m.Kind && tool != Tool.Pen)) && m.Hit(p, 5 * s, false)); }
        Mark Find(Point p) { return mode == Mode.Record ? null : marks.LastOrDefault(m => m.Hit(p, 5 * s, true)); }

        static Point[] Grips(Mark m) { return m.Kind == Tool.Arrow ? new[] { m.A, m.B } : m.Kind == Tool.Box || m.Kind == Tool.Ellipse || m.Kind == Tool.Mosaic ? Handles(m.Bounds) : new Point[0]; }
        int Grip(Point p) { return picked == null ? -1 : Array.FindIndex(Grips(picked), g => (g - p).Length <= 8 * s); }

        void Reshape(Vector d)
        {
            if (drag == MoveMark) { picked.Shift(before, d); return; }
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (picked.Kind != Tool.Arrow) { Rect r = Resize(before.Bounds, drag - Grip0, d); picked.A = r.TopLeft; picked.B = r.BottomRight; }
            else if (drag == Grip0) picked.A = before.A + d;
            else picked.B = shift ? Constrain(picked, before.B + d) : before.B + d;
        }
        void Restyle(string what)
        {
            if (box != null) { box.Foreground = box.CaretBrush = new SolidColorBrush(color); box.FontSize = letters * s; }
            else if (picked != null) { Save(what); picked.Color = color; picked.Size = picked.Kind == Tool.Text ? Mark.SizeFor(letters * s) : size * s; }
            UpdateStyle(); Refresh();
        }
        public void DeletePicked() { if (picked == null) return; Save(null); marks.Remove(picked); Pick(null); }

        void BeginMark(Point p)
        {
            int look; styles.TryGetValue(tool, out look);
            Mark m = new Mark { Kind = tool, A = p, B = p, Color = color, Size = size * s, Style = look };
            if (tool == Tool.Text) { StartText(p, ""); return; }
            if (tool == Tool.Number) { m.Number = marks.Count(x => x.Kind == Tool.Number) + 1; Save(null); marks.Add(m); Refresh(); return; }
            if (tool == Tool.Pen) m.Points = new List<Point> { p };
            cur = m; drag = Drawing;
        }

        void EditText(Mark m) { Pick(m); Pick(null); editing = m; styles[Tool.Text] = m.Style; StartText(m.A, m.Text); box.SelectAll(); UpdateStyle(); Refresh(); }
        void StartText(Point p, string text)
        {
            double fs = letters * s; int font = styles[Tool.Text];
            box = new TextBox
            {
                FontFamily = Mark.Fonts[font], FontWeight = Mark.Weight(font), FontSize = fs, Foreground = new SolidColorBrush(color), CaretBrush = new SolidColorBrush(color),
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), BorderBrush = Accent, BorderThickness = new Thickness(1), Padding = new Thickness(0),
                AcceptsReturn = true, MinWidth = fs * 3, Tag = p, Text = text
            };
            Canvas.SetLeft(box, p.X - 3); Canvas.SetTop(box, p.Y - 1);
            textHost.Children.Add(box); TextBox b = box;
            Dispatcher.BeginInvoke(new Action(delegate { b.Focus(); Keyboard.Focus(b); }), System.Windows.Threading.DispatcherPriority.Input);
        }
        void CancelText() { if (box == null) return; textHost.Children.Remove(box); box = null; editing = null; Focus(); UpdateStyle(); Refresh(); }
        void CommitText()
        {
            if (box == null) return;
            Mark m = new Mark { Kind = Tool.Text, A = (Point)box.Tag, Text = box.Text.TrimEnd(), Color = ((SolidColorBrush)box.Foreground).Color, Size = Mark.SizeFor(box.FontSize), Style = styles[Tool.Text] };
            Mark old = editing; int at = old == null ? marks.Count : marks.IndexOf(old); CancelText();
            if (old != null || !m.IsEmpty) { Save(null); if (old != null) marks.RemoveAt(at); if (!m.IsEmpty) marks.Insert(at, m); }
            Refresh();
        }
        public void TypeText(string t) { box.Text = t; CommitText(); }

        public void Undo() { if (box != null) { CancelText(); return; } Step(past, future); }
        public void Redo() { Step(future, past); }
        void Step(List<List<Mark>> from, List<List<Mark>> to)
        {
            if (from.Count == 0 || drag >= 0) return;
            to.Add(marks); marks = from[from.Count - 1]; from.RemoveAt(from.Count - 1); Pick(null); Refresh();
        }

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
            if (k == Key.Escape) { if (picked != null) Pick(null); else if (tool != Tool.None) SetTool(Tool.None); else Finish("cancel"); }
            else if (k == Key.C && sel.IsEmpty) { App.SetText(HexAt(mouse)); Finish("cancel"); }
            else if (sel.IsEmpty) e.Handled = false;
            else if ((k == Key.Delete || k == Key.Back) && picked != null) DeletePicked();
            else if (k == Key.Enter) Finish(mode == Mode.Record ? "record" : "copy");
            else if (ctrl && k == Key.C) Finish("copy");
            else if (ctrl && k == Key.S) Finish("save");
            else if (ctrl && k == Key.Z) Undo();
            else if (ctrl && k == Key.Y) Redo();
            else if (ctrl && k == Key.A) Select(new Rect(0, 0, W, H));
            else if (k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down)
            {
                double n = ctrl ? 10 : 1, x = k == Key.Left ? -n : k == Key.Right ? n : 0, y = k == Key.Up ? -n : k == Key.Down ? n : 0;
                if (picked != null) { Save("nudge"); picked.Shift(picked.Copy(), new Vector(x, y)); Refresh(); } else Nudge(x, y, shift);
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
            foreach (Mark m in marks) if (m != editing) m.Draw(dc, shot);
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
            if (picked != null && drag != MoveMark)
            {
                Rect a = picked.Area; a.Inflate(5 * s, 5 * s);
                if (Grips(picked).Length == 0) dc.DrawRoundedRectangle(null, new Pen(Accent, 1.5 * s) { DashStyle = DashStyles.Dash }, a, 4 * s, 4 * s);
                foreach (Point p in Grips(picked)) dc.DrawEllipse(Accent, new Pen(Brushes.White, 1.5 * s), p, 4.5 * s, 4.5 * s);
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
            bar.Child = barRows; bar.BorderBrush = Ui.Edge; bar.BorderThickness = new Thickness(1); bar.CornerRadius = new CornerRadius(12); bar.Padding = new Thickness(5);
            bar.LayoutTransform = new ScaleTransform(s, s); bar.Visibility = Visibility.Collapsed; bar.Cursor = Cursors.Arrow;
            FillBar();
        }

        void FillBar()
        {
            barRows.Children.Clear(); barRows.ColumnDefinitions.Clear(); barRows.RowDefinitions.Clear(); toolButtons.Clear(); styleRow = noteRow = null;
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
            // Columns: drawing tools | four actions, each above its partner in the second row | copy. Column 4 is the arrow beside 翻譯.
            for (int i = 0; i < 9; i++) barRows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < 3; i++) barRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            StackPanel draw = Row(); draw.HorizontalAlignment = HorizontalAlignment.Left; At(draw, 0, 0);
            string[] look = Shapes[shape]; AddTool(draw, Tool.Box, look[0], "形狀", look[1]);
            draw.Children.Add(Ui.Drop("選擇形狀", m => { foreach (KeyValuePair<Tool, string[]> p in Shapes) { Tool t = p.Key; Ui.Choice(m, p.Value[1], t == shape, delegate { SetTool(t); }); } }));
            AddStyled(draw, Tool.Arrow, "箭頭", "選擇箭頭造型"); AddStyled(draw, Tool.Pen, "畫筆", "選擇畫筆"); AddStyled(draw, Tool.Text, "文字", "選擇字型"); AddStyled(draw, Tool.Number, "編號", "選擇編號樣式");
            At(Ui.Sep(), 0, 1, 2);
            At(Ui.Tool("\uE8C1", "文字辨識", "把圖片裡的字變成可複製的文字", delegate { Finish("ocr"); }), 0, 2);
            At(translateButton = Ui.Tool("\uE774", "翻譯", "直接把圖片裡的字換成譯文（文字會傳給 Google）", delegate { Translate(false); }), 0, 3);
            At(Ui.Drop("選擇翻譯語言", m => { foreach (string[] l in Translator.Languages) { string code = l[0]; Ui.Choice(m, l[1], code == App.Cfg.Target, delegate { App.Cfg.Target = code; App.Cfg.Save(); Translate(true); }); } }), 0, 4);
            At(Ui.Tool("\uE714", "錄影", "錄製這個範圍", delegate { CommitText(); SetTool(Tool.None); mode = Mode.Record; FillBar(); Refresh(); }), 0, 5);
            At(Ui.Tool("\uE718", "釘選", "讓截圖浮在畫面最上層", delegate { Finish("pin"); }), 0, 6);

            styleRow = Row(); styleRow.HorizontalAlignment = HorizontalAlignment.Left; At(styleRow, 1, 0);
            At(Ui.Tool("\uE7A7", "復原", "Ctrl+Z", Undo), 1, 2); At(Ui.Tool("\uE7A6", "重做", "Ctrl+Y", Redo), 1, 3);
            At(Ui.Tool("\uE711", "取消", "Esc", delegate { Finish("cancel"); }), 1, 5); At(Ui.Tool("\uE74E", "儲存", "Ctrl+S", delegate { Finish("save"); }), 1, 6);
            At(Ui.Sep(), 0, 7, 2); Button copy; At(copy = Ui.Tool("\uE8C8", "複製", "Enter 或按兩下", delegate { Finish("copy"); }, Color.FromRgb(0x4C, 0xC3, 0x8A)), 0, 8, 2); copy.VerticalAlignment = VerticalAlignment.Center;

            noteRow = Row(); noteRow.Margin = new Thickness(6, 6, 2, 3); At(noteRow, 2, 0); Grid.SetColumnSpan(noteRow, 9);
            UpdateStyle(); UpdateNote();
        }

        static readonly Dictionary<Tool, string[]> Shapes = new Dictionary<Tool, string[]> { { Tool.Box, new[] { "\uE739", "方框" } }, { Tool.Ellipse, new[] { "\uEA3A", "圓圈" } }, { Tool.Mosaic, new[] { "▦", "馬賽克" } } };
        static readonly Dictionary<Tool, string[]> Styles = new Dictionary<Tool, string[]> // in the order of ArrowStyle, PenStyle, Mark.Fonts and NumberStyle
        {
            { Tool.Arrow, new[] { "實心箭頭", "雙箭頭", "細箭頭", "虛線箭頭", "圓點箭頭", "直線" } }, { Tool.Pen, new[] { "鉛筆", "馬克筆", "螢光筆" } }, { Tool.Text, new[] { "微軟正黑體", "標楷體", "黑體" } }, { Tool.Number, new[] { "實心", "只有邊框", "中文（一二三）" } }
        };
        static Layer Preview(Tool t, int style, bool wide)
        {
            double w = wide && t != Tool.Number && t != Tool.Text ? 44 : 22; Mark m = new Mark { Kind = t, Style = style, Color = Colors.White, Size = t == Tool.Number ? Mark.SizeFor(9) : t == Tool.Text ? Mark.SizeFor(17) : wide ? 2 : 1, Number = t == Tool.Number && style == (int)NumberStyle.Chinese ? 3 : 1, Text = "字" }; // a lone 一 looks like a minus sign
            if (t == Tool.Number) m.A = new Point(11, 11);
            else if (t == Tool.Text) { Rect a = m.Area; m.A = new Point(11 - a.Width / 2, 11 - a.Height / 2); }
            else if (t == Tool.Arrow) { m.A = wide ? new Point(4, 11) : new Point(3, 19); m.B = wide ? new Point(40, 11) : new Point(19, 3); }
            else { m.Size = 2; m.Points = Enumerable.Range(0, 25).Select(i => new Point(3 + i * (w - 6) / 24, 11 - (wide ? 4 : 5) * Math.Sin(i * Math.PI / 12))).ToList(); }
            return new Layer { Width = w, Height = 22, Paint = dc => m.Draw(dc, null) };
        }
        void AddStyled(Panel row, Tool t, string name, string tip)
        {
            AddTool(row, t, "↗", name); StackPanel face = (StackPanel)toolButtons[t].Content; face.Children.RemoveAt(0); face.Children.Insert(0, Preview(t, styles[t], false));
            row.Children.Add(Ui.Drop(tip, m => { for (int i = 0; i < Styles[t].Length; i++) { int n = i; Ui.Choice(m, Styles[t][i], i == (picked != null && picked.Kind == t ? picked.Style : styles[t]), delegate { SetStyle(t, n); }).Icon = Preview(t, i, true); } }));
        }
        /// <summary>Changes the selected mark if it is of this kind, or else picks the style for the next one.</summary>
        public void SetStyle(Tool t, int style)
        {
            styles[t] = style; FillBar();
            if (box != null && t == Tool.Text) { box.FontFamily = Mark.Fonts[style]; box.FontWeight = Mark.Weight(style); ShowTool(); box.Focus(); return; }
            if (picked == null || picked.Kind != t) { SetTool(t); return; }
            Save(null); picked.Style = style; ShowTool(); Refresh();
        }
        void At(UIElement e, int row, int column, int rows = 1) { Grid.SetRow(e, row); Grid.SetColumn(e, column); Grid.SetRowSpan(e, rows); barRows.Children.Add(e); }
        void ShowTool() { foreach (KeyValuePair<Tool, Button> p in toolButtons) Ui.Mark(p.Value, p.Key == (Shapes.ContainsKey(tool) ? Tool.Box : tool)); } // all shapes share one button
        static StackPanel Row() { return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; }

        void AddTool(Panel row, Tool t, string icon, string name, string tip = null)
        {
            Button b = Ui.Tool(icon, name, tip, delegate { Tool u = t == Tool.Box ? shape : t; SetTool(tool == u ? Tool.None : u); }); toolButtons[t] = b; row.Children.Add(b);
        }

        public void SetTool(Tool t)
        {
            CommitText(); Pick(null); tool = t;
            if (Shapes.ContainsKey(t) && t != shape) { shape = t; FillBar(); }
            ShowTool(); UpdateStyle(); Refresh();
        }

        void UpdateStyle()
        {
            if (styleRow == null) return;
            Tool kind = Kind;
            styleRow.Children.Clear();
            if (kind == Tool.Text)
            {
                Button b = Ui.Push(letters + " ▾", false, null); b.Width = 67; b.Height = 28; b.Padding = b.Margin = new Thickness(4, 0, 4, 0); b.Focusable = false; b.ToolTip = "字體大小，也可以用滾輪調整"; // as wide as the three dots
                System.Windows.Automation.AutomationProperties.SetName(b, "字體大小");
                b.Click += delegate { Ui.OpenMenu(b, m => { foreach (int n in new[] { 12, 14, 16, 18, 20, 24, 28, 32, 40, 48, 64, 80 }) { int v = n; Ui.Choice(m, n.ToString(), n == letters, delegate { letters = v; Restyle("size"); }); } }); };
                styleRow.Children.Add(b);
            }
            else foreach (double v in new[] { 2.0, 4.0, 8.0 })
            {
                double val = v; double d = 5 + v * 1.3;
                styleRow.Children.Add(Ui.Dot(d, Colors.White, Math.Abs(size - v) < 1, v == 2 ? "細" : v == 4 ? "中" : "粗", delegate { size = val; Restyle("size"); }));
            }
            if (kind != Tool.Mosaic)
            {
                styleRow.Children.Add(Ui.Sep());
                foreach (string c in new[] { "#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#2E9BFF", "#AF52DE", "#FFFFFF", "#111111" })
                {
                    Color cc = (Color)ColorConverter.ConvertFromString(c);
                    styleRow.Children.Add(Ui.Dot(16, cc, cc == color, c, delegate { color = cc; Restyle("color"); }));
                }
            }
            Button bin = Ui.Small("\uE74D", "刪除這個標註 (Delete)", DeletePicked); bin.Visibility = picked != null ? Visibility.Visible : Visibility.Hidden; styleRow.Children.Add(bin); // keeps its place, so the bar does not jump
            PlaceBar();
        }

        void PlaceBar()
        {
            bool show = !sel.IsEmpty && drag != NewSel && mode != Mode.Ocr;
            bar.Visibility = show ? Visibility.Visible : Visibility.Collapsed; if (!show) return;
            barRows.InvalidateMeasure(); bar.InvalidateMeasure(); // a changed row does not reach the bar by itself
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = bar.DesiredSize.Width, h = bar.DesiredSize.Height, gap = 10 * s;
            double x = Math.Max(4, Math.Min(W - w - 4, sel.Right - w)), y = sel.Bottom + gap;
            if (y + h > H) y = sel.Top - h - gap - (sel.Top > h + gap + 34 * s ? 30 * s : 0);
            if (y < 0) y = sel.Bottom - h - gap;
            Canvas.SetLeft(bar, Math.Round(x)); Canvas.SetTop(bar, Math.Round(y));
            Rect at = Clamp(new Rect(x, y, w, h)); if (at == glassAt) return;
            glassAt = at; bar.Background = Glass.Over(new CroppedBitmap(shot, new Int32Rect((int)at.X, (int)at.Y, (int)at.Width, (int)at.Height)));
        }
        public Rect BarBounds { get { return bar.Visibility != Visibility.Visible ? Rect.Empty : new Rect(Canvas.GetLeft(bar), Canvas.GetTop(bar), bar.DesiredSize.Width, bar.DesiredSize.Height); } }
        public Canvas Root { get { return root; } }
    }
}
