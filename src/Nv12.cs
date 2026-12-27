using System;
using System.Threading.Tasks;

namespace QuickSnap
{
    /// <summary>
    /// BGRA to NV12 conversion. Encoders do not reliably write the colour matrix into the file, and players then
    /// guess it from the picture height, so this uses the matrix they will guess: BT.709 for HD, BT.601 below.
    /// </summary>
    static class Nv12
    {
        static readonly int[] Hd = { 11966, 40254, 4064, -6596, -22189, 28784, 28784, -26145, -2639 };
        static readonly int[] Sd = { 16829, 33039, 6416, -9714, -19070, 28784, 28784, -24103, -4681 };
        public static bool IsHd(int h) { return h > 576; }

        public static void Convert(IntPtr src, IntPtr dst, int w, int h)
        {
            int[] m = IsHd(h) ? Hd : Sd;
            const int band = 32;
            Parallel.For(0, (h + band - 1) / band, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(6, Environment.ProcessorCount / 2)) },
                delegate(int b) { Band(src, dst, w, h, b * band, Math.Min(h, (b + 1) * band), m); });
        }

        static unsafe void Band(IntPtr src, IntPtr dst, int w, int h, int y0, int y1, int[] m)
        {
            int yr = m[0], yg = m[1], yb = m[2], ur = m[3], ug = m[4], ub = m[5], vr = m[6], vg = m[7], vb = m[8];
            const int yo = (16 << 16) + 32768, co = (128 << 18) + (1 << 17);
            for (int y = y0; y < y1; y += 2)
            {
                byte* a = (byte*)src + (long)y * w * 4, c = a + w * 4;
                byte* p = (byte*)dst + (long)y * w, q = p + w, uv = (byte*)dst + (long)w * h + (long)(y / 2) * w;
                for (int x = 0; x < w; x += 2, a += 8, c += 8, p += 2, q += 2, uv += 2)
                {
                    p[0] = (byte)((yr * a[2] + yg * a[1] + yb * a[0] + yo) >> 16);
                    p[1] = (byte)((yr * a[6] + yg * a[5] + yb * a[4] + yo) >> 16);
                    q[0] = (byte)((yr * c[2] + yg * c[1] + yb * c[0] + yo) >> 16);
                    q[1] = (byte)((yr * c[6] + yg * c[5] + yb * c[4] + yo) >> 16);
                    int r = a[2] + a[6] + c[2] + c[6], g = a[1] + a[5] + c[1] + c[5], bl = a[0] + a[4] + c[0] + c[4];
                    uv[0] = (byte)((ur * r + ug * g + ub * bl + co) >> 18);
                    uv[1] = (byte)((vr * r + vg * g + vb * bl + co) >> 18);
                }
            }
        }
    }
}
