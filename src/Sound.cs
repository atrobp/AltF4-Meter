using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AltF4
{
    // Loudness only. Mic audio is turned into one number per 100 ms and then
    // overwritten; nothing is stored, sent or turned into words.

    // Decides when the room got loud: a shout (stays loud) or a slam (one sharp hit).
    class MicJudge
    {
        public float Sensitivity = 1f; // higher = triggers more easily
        float floor = 0.02f;
        int loudBlocks;
        DateTime last = DateTime.MinValue;
        readonly Queue<DateTime> outbursts = new Queue<DateTime>();

        public void Feed(float rms, float peak, DateTime now, Meter meter)
        {
            bool loud = rms > Math.Max(floor * 4, 0.18f / Sensitivity);
            bool slam = !loud && peak > 0.9f / Sensitivity && rms > floor * 3;
            if (!loud) floor = Math.Max(0.005f, floor * 0.97f + rms * 0.03f);
            loudBlocks = loud ? loudBlocks + 1 : 0;

            if ((now - last).TotalSeconds < 3) return;
            if (loudBlocks >= 3) Hit(now, meter, 10, "heard shouting");
            else if (slam) Hit(now, meter, 8, "heard a bang");
        }

        void Hit(DateTime now, Meter meter, double points, string reason)
        {
            last = now;
            meter.Add(points, reason);
            outbursts.Enqueue(now);
            while ((now - outbursts.Peek()).TotalSeconds > 60) outbursts.Dequeue();
            if (outbursts.Count >= 3) { meter.Add(8, "you keep yelling"); outbursts.Clear(); }
        }
    }

    // Sudden blasts from the speakers or headphones.
    class SpeakerJudge
    {
        float usual = -1;
        DateTime last = DateTime.MinValue;

        public void Feed(float peak, DateTime now, Meter meter)
        {
            if (usual < 0) { usual = peak; return; }
            if (peak > 0.7f && peak - usual > 0.4f && (now - last).TotalSeconds > 10)
            {
                last = now;
                meter.Add(6, "sudden loud sound");
            }
            usual = usual * 0.95f + peak * 0.05f;
        }
    }

    class MicListener
    {
        const int Rate = 16000, BlockSamples = 1600, Blocks = 4;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format { public ushort Tag, Channels; public uint SamplesPerSecond, BytesPerSecond; public ushort Align, Bits, Extra; }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr Data; public uint Length, Recorded; public IntPtr User;
            public uint Flags, Loops; public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr handle, int device, ref Format format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr handle);

        readonly Meter meter;
        public readonly MicJudge Judge = new MicJudge();
        Thread thread;
        volatile bool running;
        public volatile bool Failed;
        public int BlocksHeard;

        public MicListener(Meter m) { meter = m; }

        public bool On { get { return thread != null; } }

        public void Start()
        {
            if (On) return;
            running = true;
            Failed = false;
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Start();
        }

        // Returns once the microphone has really been released.
        public void Stop()
        {
            if (!On) return;
            running = false;
            thread.Join(1000);
            thread = null;
        }

        void Loop()
        {
            Format format = new Format { Tag = 1, Channels = 1, SamplesPerSecond = Rate, BytesPerSecond = Rate * 2, Align = 2, Bits = 16 };
            IntPtr mic;
            if (waveInOpen(out mic, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) { Failed = true; return; }

            int size = Marshal.SizeOf(typeof(Header));
            IntPtr[] headers = new IntPtr[Blocks];
            short[] samples = new short[BlockSamples];
            try
            {
                for (int i = 0; i < Blocks; i++)
                {
                    Header h = new Header { Data = Marshal.AllocHGlobal(BlockSamples * 2), Length = BlockSamples * 2 };
                    headers[i] = Marshal.AllocHGlobal(size);
                    Marshal.StructureToPtr(h, headers[i], false);
                    waveInPrepareHeader(mic, headers[i], size);
                    waveInAddBuffer(mic, headers[i], size);
                }
                if (waveInStart(mic) != 0) { Failed = true; return; }

                int next = 0;
                while (running)
                {
                    Header h = (Header)Marshal.PtrToStructure(headers[next], typeof(Header));
                    if ((h.Flags & 1) == 0) { Thread.Sleep(20); continue; } // not filled yet

                    int count = (int)h.Recorded / 2;
                    if (count > 0)
                    {
                        Marshal.Copy(h.Data, samples, 0, count);
                        double sum = 0, peak = 0;
                        for (int i = 0; i < count; i++)
                        {
                            double v = Math.Abs(samples[i] / 32768.0);
                            sum += v * v;
                            if (v > peak) peak = v;
                        }
                        Array.Clear(samples, 0, samples.Length);
                        Judge.Feed((float)Math.Sqrt(sum / count), (float)peak, DateTime.UtcNow, meter);
                        BlocksHeard++;
                    }
                    waveInAddBuffer(mic, headers[next], size);
                    next = (next + 1) % Blocks;
                }
            }
            finally
            {
                waveInReset(mic);
                foreach (IntPtr header in headers)
                {
                    if (header == IntPtr.Zero) continue;
                    Header h = (Header)Marshal.PtrToStructure(header, typeof(Header));
                    waveInUnprepareHeader(mic, header, size);
                    Marshal.FreeHGlobal(h.Data);
                    Marshal.FreeHGlobal(header);
                }
                waveInClose(mic);
            }
        }
    }

    // Reads the level meter of the default output device. No audio is captured.
    static class Speakers
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class Enumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator
        {
            int EnumAudioEndpoints(int flow, int state, out IntPtr devices);
            int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILevel
        {
            int GetPeakValue(out float peak);
        }

        static ILevel level;
        static DateTime opened;

        // 0..1, or -1 if there is no output device.
        public static float Peak()
        {
            try
            {
                // Reopened now and then so it follows a change of headphones.
                if (level == null || (DateTime.UtcNow - opened).TotalSeconds > 5)
                {
                    IDevice device;
                    ((IDeviceEnumerator)new Enumerator()).GetDefaultAudioEndpoint(0, 1, out device);
                    Guid id = typeof(ILevel).GUID;
                    object result;
                    device.Activate(ref id, 23, IntPtr.Zero, out result);
                    level = (ILevel)result;
                    opened = DateTime.UtcNow;
                }
                float peak;
                return level.GetPeakValue(out peak) == 0 ? peak : -1;
            }
            catch (Exception)
            {
                level = null;
                return -1;
            }
        }
    }
}
