using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    public enum Tool { None, Box, Ellipse, Arrow, Pen, Text, Mosaic, Number }
    public enum ArrowStyle { Solid, Double, Thin, Dashed, Dot, Line }
    public enum PenStyle { Pencil, Marker, Highlighter }
    public enum NumberStyle { Solid, Ring, Chinese }

    /// <summary>A mark drawn on the picture. Coordinates are picture pixels.</summary>
    public class Mark
    {
        public Tool Kind; public Point A, B; public Color Color = Colors.Red; public double Size = 3;
        public string Text; public int Number; public List<Point> Points; public int Style; // an ArrowStyle, PenStyle, NumberStyle or place in Fonts, depending on Kind
        BitmapSource mosaic; Int32Rect mosaicAt; int mosaicBlock;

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

        public Mark Copy() { Mark m = (Mark)MemberwiseClone(); if (Points != null) m.Points = new List<Point>(Points); return m; }
        public void Shift(Mark from, Vector d) { A = from.A + d; B = from.B + d; if (Points != null) Points = from.Points.Select(p => p + d).ToList(); }

        double Width { get { return Kind != Tool.Pen ? Size : Size * (Style == (int)PenStyle.Pencil ? 0.6 : Style == (int)PenStyle.Marker ? 1.6 : 5); } }

        /// <summary>The line of a shape; null for marks that are solid areas.</summary>
        Geometry Outline()
        {
            switch (Kind)
            {
                case Tool.Box: return new RectangleGeometry(Bounds, Size, Size);
                case Tool.Ellipse: return new EllipseGeometry(Bounds);
                case Tool.Arrow: return new LineGeometry(A, B);
                case Tool.Pen:
                    StreamGeometry g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open()) { c.BeginFigure(Points[0], false, false); c.PolyLineTo(Points, true, true); }
                    return g;
            }
            return null;
        }
        /// <summary>The space the mark takes up, used to show that it is selected.</summary>
        public Rect Area
        {
            get
            {
                if (Kind == Tool.Text) { FormattedText t = Format(Text, FontSize(Size), Brushes.Black, Style); return new Rect(A.X, A.Y, t.Width, t.Height); }
                if (Kind == Tool.Number) { double r = FontSize(Size) * 0.8; return new Rect(A.X - r, A.Y - r, r * 2, r * 2); }
                return Kind == Tool.Pen ? Outline().Bounds : Bounds;
            }
        }
        /// <summary>True when the point is on the mark. The inside of a box or circle counts only when asked for.</summary>
        public bool Hit(Point p, double reach, bool inside)
        {
            Geometry g = Outline();
            if (g == null) return Rect.Inflate(Area, reach / 2, reach / 2).Contains(p);
            return g.StrokeContains(new Pen(Brushes.Black, Width + reach * 2), p) || (inside && (Kind == Tool.Box || Kind == Tool.Ellipse) && g.FillContains(p));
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
                case Tool.Box: case Tool.Ellipse: dc.DrawGeometry(null, pen, Outline()); break;
                case Tool.Pen: DrawStroke(dc); break;
                case Tool.Arrow: DrawArrow(dc, br, pen); break;
                case Tool.Text: dc.DrawText(Format(Text, FontSize(Size), br, Style), A); break;
                case Tool.Number:
                    double r = FontSize(Size) * 0.8;
                    bool ring = Style == (int)NumberStyle.Ring; double edge = Math.Max(1.5, r / 9);
                    if (ring) dc.DrawEllipse(null, MakePen(Color, edge * 1.3), A, r - edge / 2, r - edge / 2); else dc.DrawEllipse(br, MakePen(Colors.White, edge), A, r, r);
                    double lum = 0.3 * Color.R + 0.59 * Color.G + 0.11 * Color.B;
                    FormattedText t = Format(Style == (int)NumberStyle.Chinese ? Chinese(Number) : Number.ToString(), r * 1.15, ring ? br : lum > 170 ? Brushes.Black : Brushes.White);
                    if (t.Width > r * 1.6) t.SetFontSize(r * 1.15 * r * 1.6 / t.Width); // 十一, 二十一 and 100 still fit
                    dc.DrawText(t, new Point(A.X - t.Width / 2, A.Y - t.Height / 2)); break;
                case Tool.Mosaic: DrawMosaic(dc, shot); break;
            }
        }

        public static double FontSize(double size) { return 12 + size * 3.2; }
        /// <summary>The size that gives letters of this many picture pixels.</summary>
        public static double SizeFor(double pixels) { return (pixels - 12) / 3.2; }
        // The first installed name of each entry is used.
        public static readonly FontFamily[] Fonts = { new FontFamily("Microsoft JhengHei UI"), new FontFamily("DFKai-SB, Microsoft JhengHei UI"), new FontFamily("Noto Sans TC, SimHei, Microsoft YaHei, Microsoft JhengHei UI") };
        public static FontWeight Weight(int font) { return font == 2 ? FontWeights.Black : FontWeights.Bold; }

        /// <summary>1 to 99 in Chinese; larger numbers stay digits.</summary>
        public static string Chinese(int n)
        {
            const string d = "〇一二三四五六七八九"; if (n < 1 || n > 99) return n.ToString();
            return (n < 10 ? "" : (n < 20 ? "" : d[n / 10].ToString()) + "十") + (n % 10 == 0 ? "" : d[n % 10].ToString());
        }
        public static FormattedText Format(string s, double size, Brush b, int font = 0)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Fonts[font], FontStyles.Normal, Weight(font), FontStretches.Normal), size, b, 1.0);
        }

        void DrawStroke(DrawingContext dc)
        {
            if (Style == (int)PenStyle.Highlighter)
            {
                Pen wide = new Pen(new SolidColorBrush(Color.FromArgb(105, Color.R, Color.G, Color.B)), Width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
                dc.DrawGeometry(null, wide, Outline()); return; // one see-through line, so crossing itself does not get darker
            }
            dc.DrawGeometry(null, MakePen(Color, Width), Outline());
            if (Style != (int)PenStyle.Pencil) return;
            // A second, fainter strand that wanders a little gives the pencil its rough edge.
            StreamGeometry g = new StreamGeometry(); double off = Width * 0.55;
            using (StreamGeometryContext c = g.Open()) { c.BeginFigure(Points[0], false, false); c.PolyLineTo(Points.Select((p, i) => p + new Vector(Math.Sin(i * 2.3), Math.Cos(i * 1.7)) * off).ToList(), true, true); }
            dc.DrawGeometry(null, MakePen(Color.FromArgb(120, Color.R, Color.G, Color.B), Width * 0.6), g);
        }

        void DrawArrow(DrawingContext dc, Brush br, Pen pen)
        {
            ArrowStyle look = (ArrowStyle)Style; Vector d = B - A; double len = d.Length; if (len < 1) return;
            d /= len; Vector n = new Vector(-d.Y, d.X);
            double head = Math.Min(len * (look == ArrowStyle.Double ? 0.4 : 0.6), 8 + Size * 3.5), wide = head * 0.55, stem = Math.Max(1, Size * 0.6);
            Point neck = B - d * head, inner = B - d * head * 0.8;
            if (look != ArrowStyle.Solid && look != ArrowStyle.Double)
            {
                Pen line = pen; if (look == ArrowStyle.Dashed) { line = pen.Clone(); line.DashCap = PenLineCap.Flat; line.DashStyle = new DashStyle(new[] { 3.0, 2.0 }, 0); }
                dc.DrawLine(line, A, B);
                if (look == ArrowStyle.Dot) dc.DrawEllipse(br, null, A, Size * 1.4 + 2, Size * 1.4 + 2);
                if (look != ArrowStyle.Line) { dc.DrawLine(pen, neck + n * wide, B); dc.DrawLine(pen, neck - n * wide, B); }
                return;
            }
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(A, true, true); Point neck2 = A + d * head, inner2 = A + d * head * 0.8;
                if (look == ArrowStyle.Double) c.PolyLineTo(new[] { neck2 + n * wide, inner2 + n * stem }, true, true);
                c.PolyLineTo(new[] { inner + n * stem, neck + n * wide, B, neck - n * wide, inner - n * stem }, true, true);
                if (look == ArrowStyle.Double) c.PolyLineTo(new[] { inner2 - n * stem, neck2 - n * wide }, true, true);
            }
            dc.DrawGeometry(br, MakePen(Color, 1.5), g);
        }

        void DrawMosaic(DrawingContext dc, BitmapSource shot)
        {
            Rect r = Bounds; r.Intersect(new Rect(0, 0, shot.PixelWidth, shot.PixelHeight));
            if (r.IsEmpty || r.Width < 1 || r.Height < 1) return;
            Int32Rect at = new Int32Rect((int)r.X, (int)r.Y, Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height));
            int block = (int)(10 + Size * 2.5);
            if (mosaic == null || at != mosaicAt || block != mosaicBlock) { mosaic = Pixelate(shot, at, block); mosaicAt = at; mosaicBlock = block; }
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
