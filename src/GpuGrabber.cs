using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickSnap
{
    /// <summary>
    /// Fast screen capture through DXGI desktop duplication, cropped and scaled on the GPU.
    /// COM methods are called by vtable slot, so no wrapper library is needed.
    /// </summary>
    sealed class GpuGrabber : IDisposable
    {
        delegate int FnEnum(IntPtr t, uint i, out IntPtr o);
        delegate int FnDesc(IntPtr t, IntPtr desc);
        delegate int FnDup(IntPtr t, IntPtr dev, out IntPtr dup);
        delegate int FnAcquire(IntPtr t, uint ms, IntPtr info, out IntPtr res);
        delegate int Fn0(IntPtr t);
        delegate int FnTex(IntPtr t, uint[] desc, IntPtr init, out IntPtr tex);
        delegate int FnMap(IntPtr t, IntPtr res, uint sub, uint type, uint fl, out MAPPED m);
        delegate void FnUnmap(IntPtr t, IntPtr res, uint sub);
        delegate void FnCopyRegion(IntPtr t, IntPtr d, uint ds, uint x, uint y, uint z, IntPtr s, uint ss, uint[] box);
        delegate void FnCopy(IntPtr t, IntPtr d, IntPtr s);
        delegate int FnVpEnum(IntPtr t, uint[] desc, out IntPtr e);
        delegate int FnVp(IntPtr t, IntPtr e, uint rate, out IntPtr vp);
        delegate int FnView(IntPtr t, IntPtr res, IntPtr e, uint[] desc, out IntPtr v);
        delegate void FnAuto(IntPtr t, IntPtr vp, uint stream, int on);
        delegate int FnBlt(IntPtr t, IntPtr vp, IntPtr outView, uint frame, uint n, ref STREAM s);

        [StructLayout(LayoutKind.Sequential)] struct MAPPED { public IntPtr p; public uint row, depth; }
        [StructLayout(LayoutKind.Sequential)]
        struct STREAM { public int enable; public uint outIdx, inFrame, past, future; public IntPtr ppPast, input, ppFuture, ppPastR, inputR, ppFutureR; }

        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1([In] ref Guid iid, out IntPtr f);
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr ad, int type, IntPtr sw, uint flags, IntPtr lv, uint nlv, uint sdk, out IntPtr dev, out uint got, out IntPtr ctx);

        static T Fn<T>(IntPtr o, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T));
        }
        static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        static IntPtr Qi(IntPtr o, string iid) { Guid g = new Guid(iid); IntPtr r; Ok(Marshal.QueryInterface(o, ref g, out r)); return r; }
        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

        readonly int outW, outH; readonly bool scale; readonly uint[] box;
        IntPtr output1, dev, ctx, dup, crop, scaled, staging, vdev, vctx, vpEnum, vp, inView, outView, info;
        MAPPED map; bool mapped, ready; int tries;

        public GpuGrabber(RECT area, int outW, int outH, bool scale)
        {
            this.outW = outW; this.outH = outH; this.scale = scale;
            info = Marshal.AllocHGlobal(64);
            try
            {
                RECT mon = FindOutput(area);
                int w = scale ? area.W : outW, h = scale ? area.H : outH;
                uint l = (uint)(area.Left - mon.Left), t = (uint)(area.Top - mon.Top);
                box = new uint[] { l, t, 0, l + (uint)w, t + (uint)h, 1 };
                staging = Texture(outW, outH, 3, 0, 0x20000);
                if (scale) SetupScaler(w, h);
                Duplicate();
            }
            catch { Dispose(); throw; }
        }

        RECT FindOutput(RECT area)
        {
            Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); IntPtr f; Ok(CreateDXGIFactory1(ref iid, out f));
            IntPtr desc = Marshal.AllocHGlobal(128);
            try
            {
                IntPtr ad;
                for (uint a = 0; Fn<FnEnum>(f, 7)(f, a, out ad) >= 0; a++)
                {
                    IntPtr o;
                    for (uint i = 0; Fn<FnEnum>(ad, 7)(ad, i, out o) >= 0; i++)
                    {
                        Ok(Fn<FnDesc>(o, 7)(o, desc));
                        RECT r = (RECT)Marshal.PtrToStructure(new IntPtr(desc.ToInt64() + 64), typeof(RECT));
                        int rotation = Marshal.ReadInt32(desc, 64 + 16 + 4);
                        if (area.Left >= r.Left && area.Top >= r.Top && area.Right <= r.Right && area.Bottom <= r.Bottom && rotation <= 1)
                        {
                            output1 = Qi(o, "00cddea8-939b-4b83-a340-a685226666cc");
                            uint lv; int hr = D3D11CreateDevice(ad, 0, IntPtr.Zero, 0x20u | (scale ? 0x800u : 0u), IntPtr.Zero, 0, 7, out dev, out lv, out ctx);
                            Marshal.Release(o); Marshal.Release(ad); Ok(hr);
                            return r;
                        }
                        Marshal.Release(o);
                    }
                    Marshal.Release(ad);
                }
            }
            finally { Marshal.FreeHGlobal(desc); Marshal.Release(f); }
            throw new NotSupportedException("找不到對應的螢幕");
        }

        IntPtr Texture(int w, int h, uint usage, uint bind, uint cpu)
        {
            IntPtr t;
            Ok(Fn<FnTex>(dev, 5)(dev, new uint[] { (uint)w, (uint)h, 1, 1, 87, 1, 0, usage, bind, cpu, 0 }, IntPtr.Zero, out t));
            return t;
        }

        void SetupScaler(int w, int h)
        {
            crop = Texture(w, h, 0, 0x28, 0); scaled = Texture(outW, outH, 0, 0x20, 0);
            vdev = Qi(dev, "10EC4D5B-975A-4689-B9E4-D0AAC30FE333"); vctx = Qi(ctx, "61F21C45-3C0E-4a74-9CEA-67100D9AD5E4");
            Ok(Fn<FnVpEnum>(vdev, 10)(vdev, new uint[] { 0, 30, 1, (uint)w, (uint)h, 30, 1, (uint)outW, (uint)outH, 2 }, out vpEnum));
            Ok(Fn<FnVp>(vdev, 4)(vdev, vpEnum, 0, out vp));
            Ok(Fn<FnView>(vdev, 8)(vdev, crop, vpEnum, new uint[] { 0, 1, 0, 0 }, out inView));
            Ok(Fn<FnView>(vdev, 9)(vdev, scaled, vpEnum, new uint[] { 1, 0, 0, 0 }, out outView));
            Fn<FnAuto>(vctx, 33)(vctx, vp, 0, 0);
        }

        void Duplicate() { Free(ref dup); Ok(Fn<FnDup>(output1, 22)(output1, dev, out dup)); }

        /// <summary>Copies the newest picture to dst. False while no picture is available yet.</summary>
        public bool Grab(IntPtr dst)
        {
            IntPtr res = IntPtr.Zero;
            int hr = dup == IntPtr.Zero ? unchecked((int)0x887A0026) : Fn<FnAcquire>(dup, 8)(dup, (uint)(ready ? 0 : 100), info, out res);
            if (hr >= 0)
            {
                try
                {
                    // Pointer-only updates carry no new picture.
                    if (Marshal.ReadInt64(info) != 0 || (!ready && ++tries > 5)) Fetch(res);
                }
                finally { Marshal.Release(res); Fn<Fn0>(dup, 14)(dup); }
            }
            else if (hr == unchecked((int)0x887A0026)) // access lost: UAC prompt, lock screen, resolution change
            {
                try { Duplicate(); } catch (Exception) { Thread.Sleep(20); }
            }
            else if (hr != unchecked((int)0x887A0027)) Ok(hr); // anything but "nothing changed"
            if (!ready) return false;
            if ((int)map.row == outW * 4) Native.CopyMemory(dst, map.p, (UIntPtr)(uint)(outW * 4 * outH));
            else for (int y = 0; y < outH; y++)
                Native.CopyMemory(new IntPtr(dst.ToInt64() + (long)y * outW * 4), new IntPtr(map.p.ToInt64() + (long)y * map.row), (UIntPtr)(uint)(outW * 4));
            return true;
        }

        void Fetch(IntPtr res)
        {
            IntPtr tex = Qi(res, "6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            try
            {
                if (mapped) { Fn<FnUnmap>(ctx, 15)(ctx, staging, 0); mapped = false; }
                Fn<FnCopyRegion>(ctx, 46)(ctx, scale ? crop : staging, 0, 0, 0, 0, tex, 0, box);
                if (scale)
                {
                    STREAM s = new STREAM { enable = 1, input = inView };
                    Ok(Fn<FnBlt>(vctx, 53)(vctx, vp, outView, 0, 1, ref s));
                    Fn<FnCopy>(ctx, 47)(ctx, staging, scaled);
                }
                Ok(Fn<FnMap>(ctx, 14)(ctx, staging, 0, 1, 0, out map));
                mapped = true; ready = true;
            }
            finally { Marshal.Release(tex); }
        }

        public void Dispose()
        {
            if (mapped) { Fn<FnUnmap>(ctx, 15)(ctx, staging, 0); mapped = false; }
            Free(ref dup); Free(ref inView); Free(ref outView); Free(ref vp); Free(ref vpEnum); Free(ref vctx); Free(ref vdev);
            Free(ref crop); Free(ref scaled); Free(ref staging); Free(ref output1); Free(ref ctx); Free(ref dev);
            if (info != IntPtr.Zero) { Marshal.FreeHGlobal(info); info = IntPtr.Zero; }
        }
    }
}
