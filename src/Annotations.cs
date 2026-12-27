using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    public enum Tool { None, Box, Ellipse, Arrow, Pen, Text, Mosaic, Number }

    /// <summary>A mark drawn on the picture. Coordinates are picture pixels.</summary>
    public class Mark
    {
        public Tool Kind; public Point A, B; public Color Color = Colors.Red; public double Size = 3;
        public string Text; public int Number; public List<Point> Points;
        BitmapSource mosaic; Int32Rect mosaicAt;

        public Rect Bounds { get { return new Rect(A, B); } }
        public bool IsEmpty
        {
            get
            {
                if (Kind == Tool.Text) return string.IsNullOrWhiteSpace(Text);
                if (Kind == Tool.Number) return false;
                if (Kind == Tool.Pen) return Points.Count < 2;
                return (B - A).Length < 4;
            }
        }

        static Pen MakePen(Color c, double w)
        {
            Pen p = new Pen(new SolidColorBrush(c), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze(); return p;
        }

        public void Draw(DrawingContext dc, BitmapSource shot)
        {
            Brush br = new SolidColorBrush(Color); Pen pen = MakePen(Color, Size);
            switch (Kind)
            {
                case Tool.Box: dc.DrawRoundedRectangle(null, pen, Bounds, Size, Size); break;
                case Tool.Ellipse:
                    dc.DrawEllipse(null, pen, new Point((A.X + B.X) / 2, (A.Y + B.Y) / 2), Math.Abs(A.X - B.X) / 2, Math.Abs(A.Y - B.Y) / 2); break;
                case Tool.Arrow: DrawArrow(dc, br); break;
                case Tool.Pen:
                    StreamGeometry g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open()) { c.BeginFigure(Points[0], false, false); c.PolyLineTo(Points, true, true); }
                    dc.DrawGeometry(null, pen, g); break;
                case Tool.Text: dc.DrawText(Format(Text, FontSize(Size), br), A); break;
                case Tool.Number:
                    double r = FontSize(Size) * 0.8;
                    dc.DrawEllipse(br, MakePen(Colors.White, Math.Max(1.5, r / 9)), A, r, r);
                    double lum = 0.3 * Color.R + 0.59 * Color.G + 0.11 * Color.B;
                    FormattedText t = Format(Number.ToString(), r * 1.15, lum > 170 ? Brushes.Black : Brushes.White);
                    dc.DrawText(t, new Point(A.X - t.Width / 2, A.Y - t.Height / 2)); break;
                case Tool.Mosaic: DrawMosaic(dc, shot); break;
            }
        }

        public static double FontSize(double size) { return 12 + size * 3.2; }
        public static FormattedText Format(string s, double size, Brush b)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft JhengHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, b, 1.0);
        }

        void DrawArrow(DrawingContext dc, Brush br)
        {
            Vector d = B - A; double len = d.Length; if (len < 1) return;
            d /= len; Vector n = new Vector(-d.Y, d.X);
            double head = Math.Min(len * 0.6, 8 + Size * 3.5), wide = head * 0.55, stem = Math.Max(1, Size * 0.6);
            Point neck = B - d * head, inner = B - d * head * 0.8;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(A, true, true);
                c.PolyLineTo(new[] { inner + n * stem, neck + n * wide, B, neck - n * wide, inner - n * stem }, true, true);
            }
            dc.DrawGeometry(br, MakePen(Color, 1.5), g);
        }

        void DrawMosaic(DrawingContext dc, BitmapSource shot)
        {
            Rect r = Bounds; r.Intersect(new Rect(0, 0, shot.PixelWidth, shot.PixelHeight));
            if (r.IsEmpty || r.Width < 1 || r.Height < 1) return;
            Int32Rect at = new Int32Rect((int)r.X, (int)r.Y, Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height));
            if (mosaic == null || at != mosaicAt) { mosaic = Pixelate(shot, at, (int)(10 + Size * 2.5)); mosaicAt = at; }
            dc.DrawImage(mosaic, new Rect(at.X, at.Y, at.Width, at.Height));
        }

        /// <summary>Replaces every block with its average colour, so the original pixels are gone from the result.</summary>
        static BitmapSource Pixelate(BitmapSource src, Int32Rect r, int n)
        {
            int st = r.Width * 4; byte[] p = new byte[st * r.Height];
            src.CopyPixels(r, p, st, 0);
            for (int by = 0; by < r.Height; by += n)
                for (int bx = 0; bx < r.Width; bx += n)
                {
                    int ex = Math.Min(bx + n, r.Width), ey = Math.Min(by + n, r.Height), c = (ex - bx) * (ey - by); long b = 0, g = 0, d = 0;
                    for (int y = by; y < ey; y++) for (int i = y * st + bx * 4; i < y * st + ex * 4; i += 4) { b += p[i]; g += p[i + 1]; d += p[i + 2]; }
                    byte bb = (byte)(b / c), gg = (byte)(g / c), dd = (byte)(d / c);
                    for (int y = by; y < ey; y++) for (int i = y * st + bx * 4; i < y * st + ex * 4; i += 4) { p[i] = bb; p[i + 1] = gg; p[i + 2] = dd; p[i + 3] = 255; }
                }
            BitmapSource o = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, p, st); o.Freeze(); return o;
        }
    }

    /// <summary>An element that paints itself with a callback.</summary>
    public class Layer : FrameworkElement
    {
        public Action<DrawingContext> Paint;
        public Layer() { IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc) { if (Paint != null) Paint(dc); }
    }
}
