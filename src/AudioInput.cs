using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Reminder
{
    internal sealed class AudioInput
    {
        public readonly uint Index;
        public readonly string Id;
        public readonly string Name;

        public AudioInput(uint index, string id, string name)
        {
            Index = index;
            Id = id;
            Name = name;
        }

        public override string ToString() { return Name; }
    }

    internal sealed class AudioRecording : IDisposable
    {
        private const int TargetRate = 16000;
        private const uint Done = 1;
        private const uint QueryInterfaceSize = 0x80C;
        private const uint QueryInterface = 0x80D;
        private readonly MemoryStream samples = new MemoryStream();
        private readonly List<Buffer> buffers = new List<Buffer>();
        private IntPtr handle;
        private int rate;

        public static List<AudioInput> Inputs()
        {
            var inputs = new List<AudioInput> { new AudioInput(uint.MaxValue, "", "Microfone padrão do Windows") };
            for (uint index = 0; index < waveInGetNumDevs(); index++)
            {
                Capabilities caps;
                if (waveInGetDevCaps(new UIntPtr(index), out caps, Marshal.SizeOf(typeof(Capabilities))) != 0) continue;
                var id = InterfaceId(index);
                inputs.Add(new AudioInput(index, id ?? ("wave:" + index + ":" + caps.Name),
                    caps.Name + " (" + (index + 1) + ")"));
            }
            return inputs;
        }

        private static string InterfaceId(uint index)
        {
            IntPtr sizeValue = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                var device = new IntPtr(index);
                if (waveInMessage(device, QueryInterfaceSize, sizeValue, IntPtr.Zero) != 0) return null;
                int size = Marshal.ReadInt32(sizeValue);
                if (size <= 2 || size > 16384) return null;
                var text = Marshal.AllocHGlobal(size);
                try
                {
                    return waveInMessage(device, QueryInterface, text, new IntPtr(size)) == 0
                        ? Marshal.PtrToStringUni(text) : null;
                }
                finally { Marshal.FreeHGlobal(text); }
            }
            finally { Marshal.FreeHGlobal(sizeValue); }
        }

        public AudioRecording(AudioInput input)
        {
            uint result = 0;
            foreach (int candidate in new[] { TargetRate, 48000, 44100 })
            {
                var format = new WaveFormat
                {
                    Tag = 1, Channels = 1, SamplesPerSecond = (uint)candidate,
                    BytesPerSecond = (uint)candidate * 2, BlockAlign = 2, BitsPerSample = 16
                };
                result = waveInOpen(out handle, new UIntPtr(input.Index), ref format, IntPtr.Zero, IntPtr.Zero, 0);
                if (result == 0) { rate = candidate; break; }
            }
            if (result != 0)
                throw new IOException("Não foi possível abrir o microfone. Confira a conexão e a permissão de microfone no Windows. Código: " + result);

            try
            {
                for (int i = 0; i < 5; i++)
                {
                    var buffer = new Buffer(rate / 5 * 2);
                    buffers.Add(buffer);
                    Check(waveInPrepareHeader(handle, buffer.Header, Buffer.HeaderSize));
                    buffer.Prepared = true;
                    Check(waveInAddBuffer(handle, buffer.Header, Buffer.HeaderSize));
                }
                Check(waveInStart(handle));
            }
            catch { Dispose(); throw; }
        }

        public void Poll()
        {
            // The driver fills buffers in queue order. Each completed buffer moves to the end.
            for (int count = buffers.Count; count > 0; count--)
            {
                var buffer = buffers[0];
                var header = buffer.Read();
                if ((header.Flags & Done) == 0) break;
                Append(buffer, header);
                header.BytesRecorded = 0;
                Marshal.StructureToPtr(header, buffer.Header, false);
                Check(waveInAddBuffer(handle, buffer.Header, Buffer.HeaderSize));
                buffers.RemoveAt(0);
                buffers.Add(buffer);
            }
        }

        public byte[] Finish()
        {
            Check(waveInReset(handle));
            foreach (var buffer in buffers) Append(buffer, buffer.Read());
            byte[] pcm = samples.ToArray();
            byte[] wave = MakeWave(pcm, rate);
            Dispose();
            return wave;
        }

        internal static byte[] MakeWave(byte[] pcm, int inputRate)
        {
            int inputCount = pcm.Length / 2;
            int count = (int)((long)inputCount * TargetRate / inputRate);
            using (var output = new MemoryStream())
            using (var writer = new BinaryWriter(output))
            {
                writer.Write(0x46464952); writer.Write(36 + count * 2); writer.Write(0x45564157);
                writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(TargetRate); writer.Write(TargetRate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(0x61746164); writer.Write(count * 2);
                if (inputRate == TargetRate) writer.Write(pcm, 0, count * 2);
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        int first = (int)((long)i * inputRate / TargetRate);
                        int end = (int)((long)(i + 1) * inputRate / TargetRate);
                        int sum = 0;
                        for (int j = first; j < end; j++) sum += BitConverter.ToInt16(pcm, j * 2);
                        writer.Write((short)(sum / (end - first)));
                    }
                }
                return output.ToArray();
            }
        }

        private void Append(Buffer buffer, WaveHeader header)
        {
            int size = (int)header.BytesRecorded;
            if (size == 0) return;
            samples.Write(buffer.Data, 0, size);
        }

        private static void Check(uint result)
        {
            if (result != 0) throw new IOException("A gravação do microfone foi interrompida. Código: " + result);
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero)
            {
                waveInReset(handle);
                foreach (var buffer in buffers)
                {
                    if (buffer.Prepared) waveInUnprepareHeader(handle, buffer.Header, Buffer.HeaderSize);
                    buffer.Dispose();
                }
                buffers.Clear();
                waveInClose(handle);
                handle = IntPtr.Zero;
            }
            samples.Dispose();
        }

        private sealed class Buffer : IDisposable
        {
            public static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveHeader));
            public readonly byte[] Data;
            public readonly IntPtr Header;
            private GCHandle pin;
            public bool Prepared;

            public Buffer(int size)
            {
                Data = new byte[size];
                pin = GCHandle.Alloc(Data, GCHandleType.Pinned);
                Header = Marshal.AllocHGlobal(HeaderSize);
                Marshal.StructureToPtr(new WaveHeader
                {
                    Data = pin.AddrOfPinnedObject(), BufferLength = (uint)size
                }, Header, false);
            }

            public WaveHeader Read() { return (WaveHeader)Marshal.PtrToStructure(Header, typeof(WaveHeader)); }

            public void Dispose()
            {
                Marshal.FreeHGlobal(Header);
                pin.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Tag, Channels;
            public uint SamplesPerSecond, BytesPerSecond;
            public ushort BlockAlign, BitsPerSample, ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint BufferLength, BytesRecorded;
            public UIntPtr User;
            public uint Flags, Loops;
            public IntPtr Next;
            public UIntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Capabilities
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }

        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint waveInGetDevCaps(UIntPtr device, out Capabilities caps, int size);
        [DllImport("winmm.dll")] private static extern uint waveInMessage(IntPtr device, uint message, IntPtr first, IntPtr second);
        [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr input, UIntPtr device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr input);
        [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr input);
        [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr input);
    }
}
