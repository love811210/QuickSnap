using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickSnap
{
    // ---- Media Foundation (built into Windows). Placeholder methods keep the vtable order. ----
    [ComImport, Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18();
        void SetUINT32([In] ref Guid k, int v);
    }
    [ComImport, Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaType
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18();
        void SetUINT32([In] ref Guid k, int v);
        void SetUINT64([In] ref Guid k, long v);
        void _21();
        void SetGUID([In] ref Guid k, [In] ref Guid v);
    }
    [ComImport, Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20();
        void _21(); void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29(); void _30();
        void _31(); void _32(); void _33();
        void SetSampleTime(long t);
        void _35();
        void SetSampleDuration(long t);
        void _37(); void _38(); void _39();
        void AddBuffer(IMFMediaBuffer b);
    }
    [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        void Lock(out IntPtr p, out int max, out int cur);
        void Unlock();
        void GetCurrentLength(out int n);
        void SetCurrentLength(int n);
    }
    [ComImport, Guid("3137F1CD-FE5E-4805-A5D8-FB477448CB3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSinkWriter
    {
        void AddStream(IMFMediaType type, out int idx);
        void SetInputMediaType(int idx, IMFMediaType type, IMFAttributes enc);
        void BeginWriting();
        void WriteSample(int idx, IMFSample s);
        void _5(); void _6(); void _7(); void _8();
        void DoFinalize();
    }

    static class MF
    {
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFStartup(int ver, int flags);
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFShutdown();
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateAttributes(out IMFAttributes a, int n);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMediaType(out IMFMediaType a);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateSample(out IMFSample s);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMemoryBuffer(int n, out IMFMediaBuffer b);
        [DllImport("mfreadwrite.dll", PreserveSig = false, CharSet = CharSet.Unicode)]
        static extern void MFCreateSinkWriterFromURL(string url, IntPtr stream, IMFAttributes a, out IMFSinkWriter w);

        static Guid G(string s) { return new Guid(s); }
        static Guid Sub4(string x) { return new Guid(x + "-0000-0010-8000-00AA00389B71"); }
        static Guid Major = G("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = G("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            Bitrate = G("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = G("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            Size = G("1652c33d-d6b2-4012-b834-72030849a37d"), Rate = G("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            Par = G("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Stride = G("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
            Matrix = G("3e23d450-2c75-4d25-a00e-b91670d12327"), Profile = G("ad76a80b-2d5c-4e0b-b375-64e520137036"),
            Ch = G("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Sps = G("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            Align = G("322de230-9eeb-43bd-ab7a-ff412251541d"), Bps = G("1aab75c8-cfef-451c-ab95-ac034b8e1731"),
            Bits = G("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Hw = G("a634a91c-822b-41b9-a494-4de4643612b0"),
            Video = Sub4("73646976"), Audio = Sub4("73647561"), H264 = Sub4("34363248"), Nv = Sub4("3231564e"),
            Aac = Sub4("00001610"), Pcm = Sub4("00000001");

        static long Pack(int a, int b) { return ((long)a << 32) | (uint)b; }

        static IMFMediaType VideoType(Guid sub, int w, int h, int fps)
        {
            IMFMediaType t; MFCreateMediaType(out t);
            t.SetGUID(ref Major, ref Video); t.SetGUID(ref Sub, ref sub);
            t.SetUINT32(ref Interlace, 2);
            t.SetUINT64(ref Size, Pack(w, h)); t.SetUINT64(ref Rate, Pack(fps, 1)); t.SetUINT64(ref Par, Pack(1, 1));
            return t;
        }
        static IMFMediaType AudioType(Guid sub, int bytesPerSec)
        {
            IMFMediaType t; MFCreateMediaType(out t);
            t.SetGUID(ref Major, ref Audio); t.SetGUID(ref Sub, ref sub);
            t.SetUINT32(ref Ch, 2); t.SetUINT32(ref Sps, 48000); t.SetUINT32(ref Bits, 16); t.SetUINT32(ref Bps, bytesPerSec);
            return t;
        }

        public static IMFSinkWriter Open(string path, int w, int h, int fps, bool audio, bool hw, out int vi, out int ai)
        {
            IMFSinkWriter wr = null;
            try
            {
                IMFAttributes a; MFCreateAttributes(out a, 1);
                a.SetUINT32(ref Hw, hw ? 1 : 0);
                MFCreateSinkWriterFromURL(path, IntPtr.Zero, a, out wr);
                IMFMediaType o = VideoType(H264, w, h, fps);
                // Screen text needs a generous bitrate to stay sharp.
                double br = Math.Max(2.5e6, Math.Min(40e6, (double)w * h * fps * 0.13));
                o.SetUINT32(ref Bitrate, (int)br); o.SetUINT32(ref Profile, 100); o.SetUINT32(ref Matrix, Nv12.IsHd(h) ? 1 : 2);
                wr.AddStream(o, out vi);
                IMFMediaType i = VideoType(Nv, w, h, fps);
                i.SetUINT32(ref Stride, w); i.SetUINT32(ref Matrix, Nv12.IsHd(h) ? 1 : 2);
                wr.SetInputMediaType(vi, i, null);
                ai = -1;
                if (audio)
                {
                    wr.AddStream(AudioType(Aac, 20000), out ai);
                    IMFMediaType p = AudioType(Pcm, 192000); p.SetUINT32(ref Align, 4);
                    wr.SetInputMediaType(ai, p, null);
                }
                wr.BeginWriting();
                return wr;
            }
            catch { if (wr != null) Marshal.ReleaseComObject(wr); throw; }
        }

        public static void WriteFrame(IMFSinkWriter w, int idx, IntPtr bgra, int pw, int ph, long time, long dur)
        {
            Write(w, idx, pw * ph * 3 / 2, time, dur, delegate(IntPtr p) { Nv12.Convert(bgra, p, pw, ph); });
        }
        public static void Write(IMFSinkWriter w, int idx, IntPtr data, int len, long time, long dur)
        {
            Write(w, idx, len, time, dur, delegate(IntPtr p) { Native.CopyMemory(p, data, (UIntPtr)(uint)len); });
        }
        static void Write(IMFSinkWriter w, int idx, int len, long time, long dur, Action<IntPtr> fill)
        {
            IMFMediaBuffer b = null; IMFSample s = null;
            try
            {
                MFCreateMemoryBuffer(len, out b);
                IntPtr p; int m, c; b.Lock(out p, out m, out c);
                try { fill(p); } finally { b.Unlock(); } b.SetCurrentLength(len);
                MFCreateSample(out s); s.AddBuffer(b); s.SetSampleTime(time); s.SetSampleDuration(dur);
                w.WriteSample(idx, s);
            }
            finally { if (s != null) Marshal.ReleaseComObject(s); if (b != null) Marshal.ReleaseComObject(b); }
        }
    }

    // ---- WASAPI (sound) ----
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { void _1(); void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { void Activate([In] ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int share, uint flags, long buf, long period, [In] ref WAVEFORMATEX f, IntPtr session);
        void _2(); void _3(); void _4(); void _5(); void _6(); void _7();
        void Start(); void Stop(); void _10(); void _11();
        void GetService([In] ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr p, out int frames, out int flags, out long dev, out long qpc);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WAVEFORMATEX { public short tag, ch; public int sps, bps; public short align, bits, cb; }

    sealed class AudioInput
    {
        IAudioClient client; IAudioCaptureClient cap;
        readonly Queue<short> q = new Queue<short>();
        short[] tmp = new short[9600];

        public AudioInput(bool loopback)
        {
            IMMDevice d;
            ((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out d);
            Guid iid = typeof(IAudioClient).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o);
            client = (IAudioClient)o;
            WAVEFORMATEX f = new WAVEFORMATEX { tag = 1, ch = 2, sps = 48000, bps = 192000, align = 4, bits = 16 };
            // Let Windows convert whatever the device uses to 48 kHz stereo.
            client.Initialize(0, 0x80000000u | 0x08000000u | (loopback ? 0x20000u : 0u), 5000000, 0, ref f, IntPtr.Zero);
            iid = typeof(IAudioCaptureClient).GUID; client.GetService(ref iid, out o);
            cap = (IAudioCaptureClient)o;
            client.Start();
        }
        public void Pump(bool keep)
        {
            int n; cap.GetNextPacketSize(out n);
            while (n > 0)
            {
                IntPtr p; int fr, fl; long a, b;
                cap.GetBuffer(out p, out fr, out fl, out a, out b);
                if (keep)
                {
                    if (tmp.Length < fr * 2) tmp = new short[fr * 2];
                    if ((fl & 2) != 0) Array.Clear(tmp, 0, fr * 2); else Marshal.Copy(p, tmp, 0, fr * 2);
                    for (int i = 0; i < fr * 2; i++) q.Enqueue(tmp[i]);
                }
                cap.ReleaseBuffer(fr);
                cap.GetNextPacketSize(out n);
            }
            if (!keep) q.Clear();
            while (q.Count > 48000) { q.Dequeue(); q.Dequeue(); } // never drift more than 0.5 s
        }
        public void MixInto(int[] mix, int count)
        {
            int n = Math.Min(count, q.Count);
            for (int i = 0; i < n; i++) mix[i] += q.Dequeue();
        }
        public void Close() { try { client.Stop(); } catch { } Marshal.ReleaseComObject(cap); Marshal.ReleaseComObject(client); }
    }

    public sealed class Recorder
    {
        readonly RECT area; readonly int fps; readonly bool sys, mic;
        public readonly string FilePath;
        public string Warning; public Exception Error; public int Frames;
        public int OutW, OutH; public bool Hardware, UsedGpu, Saved;
        volatile bool stop, paused;
        readonly Stopwatch clock = new Stopwatch();
        Thread main; IMFSinkWriter writer; int vi, ai;
        public event Action Finished;

        public Recorder(RECT area, string path, int fps, bool sys, bool mic)
        {
            this.area = area; FilePath = path; this.fps = fps; this.sys = sys; this.mic = mic;
            // H.264 allows at most 4096 px per side; larger areas are scaled down.
            double k = Math.Min(1, Math.Min(3840.0 / area.W, 2160.0 / area.H));
            OutW = Math.Max(2, (int)(area.W * k)) & ~1; OutH = Math.Max(2, (int)(area.H * k)) & ~1;
        }
        public TimeSpan Elapsed { get { return clock.Elapsed; } }
        public bool Paused { get { return paused; } }
        public void Start() { main = new Thread(Run); main.SetApartmentState(ApartmentState.MTA); main.Start(); }
        public void TogglePause() { if (paused) { clock.Start(); paused = false; } else { paused = true; clock.Stop(); } }
        public void Stop() { stop = true; }
        public void Wait() { if (main != null) main.Join(); }

        void Run()
        {
            Thread at = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                MF.MFStartup(0x20070, 0);
                try
                {
                    bool audio = sys || mic;
                    try { writer = MF.Open(FilePath, OutW, OutH, fps, audio, true, out vi, out ai); Hardware = true; }
                    catch (Exception) { writer = MF.Open(FilePath, OutW, OutH, fps, audio, false, out vi, out ai); }
                    clock.Start();
                    if (audio) { at = new Thread(AudioLoop); at.SetApartmentState(ApartmentState.MTA); at.Start(); }
                    try { VideoLoop(); }
                    catch (Exception ex) { Error = ex; } // still finish the file, so that what was recorded is kept
                    stop = true; clock.Stop(); if (at != null) at.Join();
                    if (Frames > 0) { writer.DoFinalize(); Saved = true; }
                }
                finally { if (writer != null) Marshal.ReleaseComObject(writer); writer = null; MF.MFShutdown(); }
            }
            catch (Exception ex) { if (Error == null) Error = ex; }
            Action f = Finished; if (f != null) f();
        }

        void VideoLoop()
        {
            Native.timeBeginPeriod(1); Native.SetThreadExecutionState(0x80000003); // no sleep or screen-off while recording; ends with this thread
            IntPtr sdc = Native.GetDC(IntPtr.Zero);
            bool scale = OutW < area.W - 1 || OutH < area.H - 1;
            // Without scaling, an odd last row or column is simply not captured.
            int cw = scale ? area.W : OutW, ch = scale ? area.H : OutH;
            Dib full = null, small = new Dib(OutW, OutH);
            GpuGrabber gpu = null;
            try { gpu = new GpuGrabber(area, OutW, OutH, scale); } catch (Exception) { }
            try
            {
                long step = 10000000L / fps, next = 0, last = -1;
                while (!stop)
                {
                    long now = clock.Elapsed.Ticks;
                    if (paused || now < next) { Thread.Sleep(1); continue; }
                    bool got;
                    if (gpu != null)
                    {
                        try { got = gpu.Grab(small.Bits); }
                        catch (Exception) { gpu.Dispose(); gpu = null; continue; } // carry on with GDI
                    }
                    else if (scale)
                    {
                        if (full == null) full = new Dib(cw, ch);
                        got = Native.BitBlt(full.DC, 0, 0, cw, ch, sdc, area.Left, area.Top, Native.SRCCOPY);
                        Native.SetStretchBltMode(small.DC, 4);
                        Native.StretchBlt(small.DC, 0, 0, OutW, OutH, full.DC, 0, 0, cw, ch, Native.SRCCOPY);
                    }
                    else got = Native.BitBlt(small.DC, 0, 0, cw, ch, sdc, area.Left, area.Top, Native.SRCCOPY);
                    if (got)
                    {
                        UsedGpu = gpu != null;
                        Native.DrawCursor(small.DC, area.Left, area.Top, (double)OutW / cw);
                        Native.GdiFlush();
                        if (now <= last) now = last + 1;
                        MF.WriteFrame(writer, vi, small.Bits, OutW, OutH, now, step);
                        last = now; Frames++;
                    }
                    next += step; if (next < now) next = now - (now % step) + step;
                }
            }
            finally
            {
                if (gpu != null) gpu.Dispose();
                if (full != null) full.Dispose(); small.Dispose();
                Native.ReleaseDC(IntPtr.Zero, sdc); Native.timeEndPeriod(1);
            }
        }

        void AudioLoop()
        {
            List<AudioInput> ins = new List<AudioInput>();
            if (sys) try { ins.Add(new AudioInput(true)); } catch (Exception) { Warning = "無法錄製系統聲音。"; }
            if (mic) try { ins.Add(new AudioInput(false)); } catch (Exception) { Warning = (Warning ?? "") + "無法使用麥克風，請檢查裝置或 Windows 隱私權設定。"; }
            long written = 0; int[] mix = new int[9600]; short[] pcm = new short[9600];
            GCHandle h = GCHandle.Alloc(pcm, GCHandleType.Pinned);
            try
            {
                while (true)
                {
                    bool last = stop;
                    for (int i = ins.Count - 1; i >= 0; i--)
                        try { ins[i].Pump(!paused); }
                        catch (Exception) { ins.RemoveAt(i); Warning = "錄影途中有音訊裝置中斷，之後的聲音可能不完整。"; }
                    // Follow the video clock, a little behind so that captured sound has arrived.
                    long target = clock.Elapsed.Ticks * 48 / 10000 - (last ? 0 : 4800);
                    while (target - written >= 480 || (last && target > written))
                    {
                        int fr = (int)Math.Min(4800, target - written);
                        Array.Clear(mix, 0, mix.Length);
                        foreach (AudioInput a in ins) a.MixInto(mix, fr * 2);
                        for (int i = 0; i < fr * 2; i++) pcm[i] = (short)Math.Max(-32768, Math.Min(32767, mix[i]));
                        MF.Write(writer, ai, h.AddrOfPinnedObject(), fr * 4, written * 10000 / 48, fr * 10000L / 48);
                        written += fr;
                    }
                    if (last) break;
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex) { Error = ex; stop = true; }
            finally { h.Free(); foreach (AudioInput a in ins) a.Close(); }
        }
    }
}
