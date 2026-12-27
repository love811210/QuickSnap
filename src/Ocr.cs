using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace QuickSnap
{
    public class TextLine
    {
        public string Text; public double L, T, R, B, FirstW, LineH, Size; public List<TextLine> Lines;
        public double H { get { return B - T; } }
    }

    public static class Ocr
    {
        public static async Task<List<TextLine>> Recognize(BitmapSource src, bool split = false)
        {
            OcrEngine engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null && OcrEngine.AvailableRecognizerLanguages.Count > 0)
                engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
            if (engine == null) throw new InvalidOperationException("Windows 沒有安裝文字辨識語言，請到「設定 → 時間與語言」加入語言。");

            // Small text is recognised far better when enlarged; stay under the engine's limit.
            double max = OcrEngine.MaxImageDimension;
            double k = Math.Min(2.0, max / Math.Max(src.PixelWidth, src.PixelHeight));
            int pad = 24;
            int iw = Math.Max(1, (int)(src.PixelWidth * k)), ih = Math.Max(1, (int)(src.PixelHeight * k));
            int w = (int)Math.Min(max, iw + pad * 2), h = (int)Math.Min(max, ih + pad * 2);
            int ox = (w - iw) / 2, oy = (h - ih) / 2;

            byte[] edge = new byte[4];
            new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0).CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), edge, 4, 0);
            DrawingVisual v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(edge[2], edge[1], edge[0])), null, new System.Windows.Rect(0, 0, w, h));
                dc.DrawImage(src, new System.Windows.Rect(ox, oy, iw, ih));
            }
            RenderTargetBitmap rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rt.Render(v);
            byte[] px = new byte[w * h * 4];
            rt.CopyPixels(px, w * 4, 0);

            using (SoftwareBitmap sb = SoftwareBitmap.CreateCopyFromBuffer(Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(px), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied))
            {
                List<TextLine> lines = Read(await engine.RecognizeAsync(sb).Go(), k, ox, oy, split);
                // The Chinese recogniser is weak at English, so hand English text to the English one when Windows has it.
                Windows.Globalization.Language en = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l => l.LanguageTag.StartsWith("en"));
                if (en != null && !engine.RecognizerLanguage.LanguageTag.StartsWith("en") && MostlyLatin(Plain(lines)))
                    lines = Read(await OcrEngine.TryCreateFromLanguage(en).RecognizeAsync(sb).Go(), k, ox, oy, split);
                return lines;
            }
        }

        public static bool MostlyLatin(string s)
        {
            int latin = s.Count(c => c < 0x250 && char.IsLetter(c)), cjk = s.Count(c => IsCjk(c) && char.IsLetter(c));
            return latin > 0 && cjk * 10 < latin;
        }

        /// <summary>Collects the lines, with positions in pixels of the original picture. Split keeps menu items and table cells apart.</summary>
        static List<TextLine> Read(OcrResult res, double k, double ox, double oy, bool split)
        {
            List<TextLine> lines = new List<TextLine>();
            foreach (IEnumerable<OcrWord> words in res.Lines.SelectMany(l => split ? Cells(l) : new[] { l.Words }))
            {
                TextLine t = new TextLine { L = double.MaxValue, T = double.MaxValue };
                StringBuilder s = new StringBuilder(); double prevR = 0;
                foreach (OcrWord word in words)
                {
                    double x = word.BoundingRect.X, y = word.BoundingRect.Y, ww = word.BoundingRect.Width, hh = word.BoundingRect.Height;
                    if (s.Length > 0)
                    {
                        bool c1 = IsCjk(s[s.Length - 1]), c2 = IsCjk(word.Text[0]);
                        if (!(c1 && c2) && (!(c1 || c2) || x - prevR > hh * 0.3)) s.Append(' ');
                    }
                    else t.FirstW = ww;
                    s.Append(word.Text); prevR = x + ww;
                    t.L = Math.Min(t.L, x); t.T = Math.Min(t.T, y);
                    t.R = Math.Max(t.R, x + ww); t.B = Math.Max(t.B, y + hh);
                }
                t.L = (t.L - ox) / k; t.R = (t.R - ox) / k; t.T = (t.T - oy) / k; t.B = (t.B - oy) / k; t.FirstW /= k; t.LineH = t.H;
                t.Text = Tidy(s.ToString());
                if (t.Text.Length > 0) { t.Size = Cover.FontSize(t.Text, t.R - t.L); lines.Add(t); }
            }
            return lines;
        }

        static IEnumerable<IEnumerable<OcrWord>> Cells(OcrLine l)
        {
            double tall = l.Words.Max(x => x.BoundingRect.Height); List<List<OcrWord>> o = new List<List<OcrWord>>(); double end = double.MinValue;
            foreach (OcrWord x in l.Words) { if (x.BoundingRect.X - end > tall * 1.2) o.Add(new List<OcrWord>()); o[o.Count - 1].Add(x); end = x.BoundingRect.X + x.BoundingRect.Width; }
            return o;
        }

        public static bool IsCjk(char c)
        {
            return (c >= 0x2E80 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFF00 && c <= 0xFF60)
                || c == '\u2014' || c == '\u2026';
        }

        /// <summary>Repairs mistakes the Windows engine makes regularly in mixed Chinese and English.</summary>
        public static string Tidy(string s)
        {
            s = Regex.Replace(s, @"(?<=[A-Za-z])0+(?=[a-z])", m => new string('o', m.Length));
            s = Regex.Replace(s, "[丿亅]\\s*(?=[a-z])", "J");
            s = Regex.Replace(s, @"(?<=\b[A-Z])I(?=[a-z])", "l"); // PIease, CIick
            s = Regex.Replace(s, @"^(\s*\d{1,3})\s*·\s*", "$1. ");
            const string cjk = @"[\u4E00-\u9FFF」』）》]";
            s = Regex.Replace(s, "(?<=" + cjk + @")\s*,\s*", "，");
            s = Regex.Replace(s, "(?<=" + cjk + @")\s*;\s*", "；");
            return s;
        }

        public static string Plain(List<TextLine> lines) { return string.Join("\r\n", lines.Select(l => l.Text)); }

        static readonly Regex Bullet = new Regex(@"^\s*([-•·●○▪◆■*]|\(?\d{1,3}\s*[.)、．·](?!\d)|[一二三四五六七八九十]{1,3}[、.])\s*");

        /// <summary>Joins lines that were only wrapped by the page width back into paragraphs.</summary>
        public static List<TextLine> Paragraphs(List<TextLine> lines)
        {
            List<TextLine> ps = new List<TextLine>(); if (lines.Count == 0) return ps;
            double med = lines.Select(l => l.H).OrderBy(x => x).ElementAt(lines.Count / 2);
            for (int i = 0; i < lines.Count; i++)
            {
                TextLine b = lines[i];
                // Columns are read row by row, so the line above may belong to an earlier paragraph.
                TextLine p = ps.LastOrDefault(q => { TextLine a = q.Lines[q.Lines.Count - 1]; return a.L < b.R && a.R > b.L && ShouldJoin(lines, a, b, med); });
                if (p == null) { ps.Add(new TextLine { Text = b.Text, L = b.L, T = b.T, R = b.R, B = b.B, LineH = b.H, Lines = new List<TextLine> { b } }); continue; }
                string t = p.Text; char e = t[t.Length - 1], s = b.Text[0];
                if (e == '-' && t.Length > 1 && char.IsLetter(t[t.Length - 2]) && char.IsLower(s)) t = t.Substring(0, t.Length - 1);
                else if (!(IsCjk(e) && IsCjk(s))) t += " ";
                p.Text = t + b.Text; p.Lines.Add(b); p.LineH = Math.Max(p.LineH, b.H);
                p.L = Math.Min(p.L, b.L); p.T = Math.Min(p.T, b.T); p.R = Math.Max(p.R, b.R); p.B = Math.Max(p.B, b.B);
            }
            return ps;
        }
        public static string Merge(List<TextLine> lines) { return string.Join("\r\n", Paragraphs(lines).Select(p => p.Text)); }

        static bool SameSize(TextLine a, TextLine b) { return Math.Max(a.Size, b.Size) < 1.3 * Math.Min(a.Size, b.Size); }
        static bool ShouldJoin(List<TextLine> all, TextLine a, TextLine b, double med)
        {
            if (Bullet.IsMatch(b.Text)) return false;
            double gap = b.T - a.B;
            if (gap < -0.5 * med || gap > 1.1 * med) return false;               // another column, or a blank line
            if (!SameSize(a, b)) return false;      // heading next to body text
            if (b.L - a.L > 1.2 * med && !Bullet.IsMatch(a.Text)) return false;   // first-line indent
            // If the next word would still have fitted, the line break was intentional.
            // Only nearby lines of the same size say how wide the column is.
            double right = all.Where(l => l.L < a.R && l.R > a.L && Math.Abs(l.T - a.T) < 5 * a.H && SameSize(l, a)).Max(l => l.R);
            double need = IsCjk(b.Text[0]) ? 1.6 * med : b.FirstW + 0.8 * med;
            return a.R + need > right;
        }
    }
}
