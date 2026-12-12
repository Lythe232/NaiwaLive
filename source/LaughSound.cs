using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NaiwaDesktop
{
    internal sealed class LaughSound : IDisposable
    {
        private readonly byte[] samples;
        private WaveFormat format;
        private readonly Stopwatch playback = new Stopwatch();
        private IntPtr device, header;
        private GCHandle pinnedSamples;
        private bool prepared;
        private double lastPosition;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            internal ushort Encoding, Channels;
            internal uint SampleRate, ByteRate;
            internal ushort FrameSize, Bits, ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            internal IntPtr Data;
            internal uint Length, Recorded;
            internal IntPtr User;
            internal uint Flags, Loops;
            internal IntPtr Next, Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AudioPosition
        {
            internal uint Type, Count, Reserved;
        }

        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(WaveHeader));

        internal LaughSound()
        {
            using (var reader = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Naiwa.Laugh.wav")))
            {
                reader.BaseStream.Position = 12;
                while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
                {
                    uint chunk = reader.ReadUInt32();
                    int length = reader.ReadInt32();
                    long end = reader.BaseStream.Position + length;
                    if (length < 0 || end > reader.BaseStream.Length) break;
                    if (chunk == 0x20746d66 && length >= 16) // fmt
                    {
                        format.Encoding = reader.ReadUInt16();
                        format.Channels = reader.ReadUInt16();
                        format.SampleRate = reader.ReadUInt32();
                        format.ByteRate = reader.ReadUInt32();
                        format.FrameSize = reader.ReadUInt16();
                        format.Bits = reader.ReadUInt16();
                    }
                    else if (chunk == 0x61746164) samples = reader.ReadBytes(length); // data
                    reader.BaseStream.Position = end + (length & 1);
                }
            }
            if (Available) PrepareOutput();
        }

        internal bool Available
        {
            get { return format.Encoding == 1 && format.SampleRate != 0 && format.ByteRate != 0 && samples != null && samples.Length > 0; }
        }

        private bool PrepareOutput()
        {
            if (prepared) return true;
            if (waveOutOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                device = IntPtr.Zero;
                return false;
            }
            pinnedSamples = GCHandle.Alloc(samples, GCHandleType.Pinned);
            header = Marshal.AllocHGlobal((int)HeaderSize);
            Marshal.StructureToPtr(new WaveHeader { Data = pinnedSamples.AddrOfPinnedObject(), Length = (uint)samples.Length }, header, false);
            prepared = waveOutPrepareHeader(device, header, HeaderSize) == 0;
            if (!prepared) Dispose();
            return prepared;
        }

        internal void Play()
        {
            if (!Available || !PrepareOutput()) return;
            Stop();
            if (waveOutWrite(device, header, HeaderSize) != 0)
            {
                Dispose();
                return;
            }
            lastPosition = 0;
            playback.Restart();
        }

        internal double? Position
        {
            get
            {
                if (!playback.IsRunning) return null;
                var position = new AudioPosition { Type = 2 }; // TIME_SAMPLES
                if (waveOutGetPosition(device, ref position, 12) != 0) return null;
                double seconds;
                switch (position.Type)
                {
                    case 1: seconds = position.Count / 1000.0; break;
                    case 2: seconds = position.Count / (double)format.SampleRate; break;
                    case 4: seconds = position.Count / (double)format.ByteRate; break;
                    default: return null;
                }
                double duration = samples.Length / (double)format.ByteRate;
                // A detached or suspended audio device must not hold the pet in this animation.
                if (playback.Elapsed.TotalSeconds > duration + .45) return duration;
                lastPosition = Math.Max(lastPosition, seconds);
                return lastPosition;
            }
        }

        internal void Stop()
        {
            if (!playback.IsRunning) return;
            playback.Reset();
            waveOutReset(device);
        }

        public void Dispose()
        {
            Stop();
            if (prepared) waveOutUnprepareHeader(device, header, HeaderSize);
            prepared = false;
            if (device != IntPtr.Zero) { waveOutClose(device); device = IntPtr.Zero; }
            if (header != IntPtr.Zero) { Marshal.FreeHGlobal(header); header = IntPtr.Zero; }
            if (pinnedSamples.IsAllocated) pinnedSamples.Free();
        }

        [DllImport("winmm.dll")] private static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr user, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveOutGetPosition(IntPtr device, ref AudioPosition position, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutReset(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveOutClose(IntPtr device);
    }
}
