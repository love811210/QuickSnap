using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    /// <summary>Paints translated paragraphs over the original ones: removes the old words, then writes in the same size, weight, colour and alignment.</summary>
    public class Cover
    {
        readonly byte[] px; readonly int w, h; readonly Point origin;

        Cover(BitmapSource shot, Rect area)
        {
            w = (int)area.Width; h = (int)area.Height; origin = area.TopLeft; px = new byte[w * h * 4];
            shot.CopyPixels(new Int32Rect((int)area.X, (int)area.Y, w, h), px, w * 4, 0);
        }

        /// <summary>Paragraphs are placed relative to area.</summary>
        public static Drawing Build(BitmapSource shot, Rect area, List<TextLine> ps, string text)
        {
            string[] to = text.Replace("\r", "").Split('\n');
            if (to.Length != ps.Count) throw new TranslateException("譯文的段落對不上原圖，請改用「文字視窗」查看。");
            Cover c = new Cover(shot, area); DrawingGroup g = new DrawingGroup();
            using (DrawingContext dc = g.Open())
                for (int i = 0; i < to.Length; i++)
                {
                    string t = to[i].Trim();
                    // Unchanged words, numbers and icons misread as a letter stay as they are.
                    if (t.Length > 0 && t.Replace(" ", "") != ps[i].Text.Replace(" ", "") && (ps[i].Text.Count(char.IsLetter) > 1 || ps[i].Text.Any(Ocr.IsCjk))) c.Paint(dc, ps[i], t);
                }
            g.Freeze(); return g;
        }

        static int Far(byte[] a, int i, byte[] b, int j) { return Math.Abs(a[i] - b[j]) + Math.Abs(a[i + 1] - b[j + 1]) + Math.Abs(a[i + 2] - b[j + 2]); }

        /// <summary>Removes one line of text, never painting past the button, box or picture it stands on.</summary>
        void Erase(DrawingContext dc, TextLine p, out int l, out int r, out int left, out int right, out bool walls, out Brush brush, out double ink)
        {
            l = Clip(p.L, w - 1); int top = Clip(p.T, h - 1); r = Math.Max(l + 1, Clip(p.R, w)); int b = Math.Max(top + 1, Clip(p.B, h));
            byte[] back = Background(l, top, r, b); // null when the background is not one plain colour
            if (back != null) // the reader's box may stick out of a small button
            {
                while (r - l > 4 && Wall(back, l, -1, top, b, true)) l++; while (r - l > 4 && Wall(back, r - 1, 1, top, b, true)) r--;
                while (b - top > 4 && Wall(back, top, -1, l, r, false)) top++; while (b - top > 4 && Wall(back, b - 1, 1, l, r, false)) b--;
            }
            int reach = (int)(p.LineH * 0.6), run = Math.Max(2, (int)(p.LineH * 0.2));
            // The box often cuts off a full stop or an accent, so grow until there is a clean gap.
            int gl = Grow(back, l - 1, -1, reach, run, top, b, true), gr = Grow(back, r, 1, reach, run, top, b, true); l -= gl; r += gr;
            int gt = Grow(back, top - 1, -1, reach / 2, 2, l, r, false), gb = Grow(back, b, 1, reach / 2, 2, l, r, false); top -= gt; b += gb;
            bool wallL, wallR; left = Free(back, l - 1, -1, top, b, out wallL); right = Free(back, r, 1, top, b, out wallR); walls = wallL && wallR;

            int cw = r - l, ch = b - top; byte[] fill = Fill(back, l, top, cw, ch, (int)Math.Max(3, p.LineH / 2)); brush = Ink(fill, l, top, cw, ch, out ink);
            dc.DrawImage(BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgr32, null, fill, cw * 4), new Rect(origin.X + l, origin.Y + top, cw, ch));
        }

        void Paint(DrawingContext dc, TextLine p, string t)
        {
            int l = 0, r = 0, left = 0, right = 0; bool walls = false; Brush brush = null; double ink = 0;
            foreach (TextLine line in p.Lines) { Brush br; double a; Erase(dc, line, out l, out r, out left, out right, out walls, out br, out a); brush = brush ?? br; ink += a; }
            int cw = r - l;

            // The original words tell the font size (from their width) and the weight (from the amount of ink).
            double size = FontSize(p.Text, p.Lines.Sum(x => x.R - x.L)); size = Math.Max(p.LineH * 0.85, Math.Min(p.LineH * 1.5, size));
            double thin = Text(p.Text, size, brush, false).BuildGeometry(new Point()).GetArea(), thick = Text(p.Text, size, brush, true).BuildGeometry(new Point()).GetArea(); bool bold = ink > Math.Sqrt(thin * thick);

            bool one = p.Lines.Count == 1; double mid = p.Lines[0].L + p.Lines[0].R;
            bool centred = one ? walls && left > p.LineH * 0.3 && Math.Abs(left - right) <= Math.Max(3, (left + right) * 0.06)
                : p.Lines.Max(x => x.L) - p.Lines.Min(x => x.L) > p.LineH && p.Lines.All(x => Math.Abs(x.L + x.R - mid) < p.LineH * 0.6);
            double pitch = one ? 0 : (p.Lines[p.Lines.Count - 1].T - p.Lines[0].T) / (p.Lines.Count - 1), pad = p.LineH * 0.3;
            double own = p.R - p.L + 2, room = Math.Max(own, centred ? cw + 2 * Math.Min(left, right) - 2 * pad : cw + right - (r + right < w ? pad : 0)), least = Math.Max(7, size * 0.5);
            FormattedText f;
            for (double fs = size; ; fs = Math.Max(least, fs * 0.96))
            {
                f = Text(t, fs, brush, bold); if (one) { if (f.Width <= room) break; if (fs > least) continue; f.MaxTextWidth = room; f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; break; }
                f.MaxTextWidth = own; if (centred) f.TextAlignment = TextAlignment.Center;
                if (pitch * fs / size > f.Height / Math.Max(1, Math.Round(f.Height / (fs * 1.33)))) f.LineHeight = pitch * fs / size;
                if (f.Height <= p.H + p.LineH * 0.6 || fs <= least) break;
            }
            Rect g = f.BuildGeometry(new Point()).Bounds; if (g.IsEmpty) return;
            double x0 = one && centred ? (l + r) / 2.0 - g.X - g.Width / 2 : (one ? Math.Max(p.L, l + 1) : p.L) - g.X, y0 = p.T - g.Y;
            if (one) { FormattedText was = Text(p.Text, size, brush, bold); Rect o = was.BuildGeometry(new Point()).Bounds; y0 = (p.T + p.B) / 2 - o.Y - o.Height / 2 + was.Baseline - f.Baseline; } // keep the baseline
            dc.DrawText(f, new Point(origin.X + Math.Round(x0), origin.Y + Math.Round(y0)));
        }

        static int Clip(double v, int max) { return (int)Math.Max(0, Math.Min(max, Math.Round(v))); }
        static FormattedText Text(string s, double size, Brush b, bool bold)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Microsoft JhengHei UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, b, 1.0);
        }

        /// <summary>The font size at which the text is this wide; box heights depend too much on which letters there are.</summary>
        public static double FontSize(string text, double width) { Rect r = Text(text, 100, Brushes.Black, false).BuildGeometry(new Point()).Bounds; return r.IsEmpty ? 1 : 100 * width / Math.Max(1, r.Width); }

        byte[] Background(int l, int t, int r, int b)
        {
            Dictionary<int, int> n = new Dictionary<int, int>(); int best = 0, colour = 0;
            for (int y = t; y < b; y++) for (int x = l; x < r; x++) { int i = (y * w + x) * 4, k = px[i] | px[i + 1] << 8 | px[i + 2] << 16, c; n.TryGetValue(k, out c); n[k] = ++c; if (c > best) { best = c; colour = k; } }
            byte[] o = { (byte)colour, (byte)(colour >> 8), (byte)(colour >> 16), 255 }; int near = 0;
            for (int y = t; y < b; y++) for (int x = l; x < r; x++) if (Far(px, (y * w + x) * 4, o, 0) <= 9) near++;
            return near > (r - l) * (b - t) * 0.4 ? o : null;
        }

        /// <summary>True when the pixel column (or row) at p holds nothing but background.</summary>
        bool Clean(byte[] back, int p, int dir, int from, int to, bool column)
        {
            for (int q = from; q < to; q++)
            {
                if (back == null && (p - dir < 0 || p - dir >= (column ? w : h))) continue; // nothing to compare the outermost line with
                int i = column ? q * w + p : p * w + q, j = column ? i - dir : i - dir * w;
                if (back != null ? Far(px, i * 4, back, 0) > 45 : Far(px, i * 4, px, j * 4) > 60) return false;
            }
            return true;
        }
        /// <summary>True when the column (or row) is an edge: different from the background all along, and beyond the text on both ends.</summary>
        bool Wall(byte[] back, int p, int dir, int from, int to, bool column)
        {
            int max = column ? h : w; if (p < 0 || p >= (column ? w : h)) return true;
            for (int q = Math.Max(0, from - 3); q < Math.Min(max, to + 3); q++) if (Clean(back, p, dir, q, q + 1, column)) return false;
            return true;
        }
        int Grow(byte[] back, int p, int dir, int reach, int run, int from, int to, bool column)
        {
            int clean = 0;
            for (int d = 0; d < reach + run; d++)
            {
                int q = p + d * dir; if (Wall(back, q, dir, from, to, column)) return d - clean;
                clean = Clean(back, q, dir, from, to, column) ? clean + 1 : 0; if (clean == run) return d + 2 - run; // one clean pixel more, for faint edges
            }
            return 0; // something else touches the text
        }
        /// <summary>Counts the clean columns up to the next thing; wall tells whether that is an edge and not just other text.</summary>
        int Free(byte[] back, int p, int dir, int from, int to, out bool wall)
        {
            int n = 0; while (p >= 0 && p < w && Clean(back, p, dir, from, to, true)) { n++; p += dir; }
            wall = Wall(back, p, dir, from, to, true); return n;
        }

        /// <summary>The area without its text: one colour, or a blend of the pixels around it.</summary>
        byte[] Fill(byte[] back, int l, int t, int cw, int ch, int blur)
        {
            byte[] o = new byte[cw * ch * 4];
            if (back != null) { for (int i = 0; i < o.Length; i++) o[i] = back[i % 4]; return o; }
            double[] a = Edge(l, Math.Max(0, t - 1), 1, 0, cw, blur), b = Edge(l, Math.Min(h - 1, t + ch), 1, 0, cw, blur), c = Edge(Math.Max(0, l - 1), t, 0, 1, ch, blur), d = Edge(Math.Min(w - 1, l + cw), t, 0, 1, ch, blur);
            for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
                {
                    double ka = 1.0 / (y + 1), kb = 1.0 / (ch - y), kc = 1.0 / (x + 1), kd = 1.0 / (cw - x), sum = ka + kb + kc + kd; int i = (y * cw + x) * 4;
                    for (int k = 0; k < 3; k++) o[i + k] = (byte)((a[x * 3 + k] * ka + b[x * 3 + k] * kb + c[y * 3 + k] * kc + d[y * 3 + k] * kd) / sum);
                }
            return o;
        }
        double[] Edge(int x, int y, int dx, int dy, int n, int blur)
        {
            double[] o = new double[n * 3];
            for (int i = 0; i < n; i++) for (int k = 0; k < 3; k++)
                {
                    int from = Math.Max(0, i - blur), to = Math.Min(n - 1, i + blur); double s = 0;
                    for (int j = from; j <= to; j++) s += px[((y + dy * j) * w + x + dx * j) * 4 + k];
                    o[i * 3 + k] = s / (to - from + 1);
                }
            return o;
        }

        /// <summary>The text colour is what differs most from the background; amount is how many pixels of it there are.</summary>
        Brush Ink(byte[] fill, int l, int t, int cw, int ch, out double amount)
        {
            int max = 1; double b = 0, g = 0, r = 0, n = 0, lum = 0; amount = 0;
            Func<int, int> src = i => ((t + i / cw) * w + l + i % cw) * 4;
            for (int i = 0; i < cw * ch; i++) { max = Math.Max(max, Far(px, src(i), fill, i * 4)); lum += 0.11 * fill[i * 4] + 0.59 * fill[i * 4 + 1] + 0.3 * fill[i * 4 + 2]; }
            for (int i = 0; i < cw * ch; i++) { int s = src(i), d = Far(px, s, fill, i * 4); amount += (double)d / max; if (d >= max * 0.8) { b += px[s]; g += px[s + 1]; r += px[s + 2]; n++; } }
            if (max < 90) return lum / (cw * ch) > 128 ? Brushes.Black : Brushes.White; // keeps faint text readable
            return new SolidColorBrush(Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n)));
        }
    }
}
