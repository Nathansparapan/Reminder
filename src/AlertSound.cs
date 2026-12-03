using System;
using System.IO;
using System.Media;

namespace Reminder
{
    internal sealed class AlertSound : IDisposable
    {
        private readonly MemoryStream wave;
        private readonly SoundPlayer player;

        public AlertSound()
        {
            wave = new MemoryStream(CreateWave(), writable: false);
            player = new SoundPlayer(wave);
        }

        public void Play()
        {
            try { player.Play(); }
            catch (InvalidOperationException) { SystemSounds.Exclamation.Play(); }
            catch (TimeoutException) { SystemSounds.Exclamation.Play(); }
        }

        public void Stop() { player.Stop(); }

        public void Dispose()
        {
            Stop();
            player.Dispose();
            wave.Dispose();
        }

        internal static byte[] CreateWave()
        {
            const int rate = 16000;
            const int pulse = 3840;
            const int pause = 1540;
            const int edge = 200;
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer))
            {
                double[] frequencies = { 780, 990, 1240 };
                for (int beep = 0; beep < frequencies.Length; beep++)
                {
                    if (beep > 0)
                        for (int i = 0; i < pause; i++) writer.Write((short)0);
                    for (int i = 0; i < pulse; i++)
                    {
                        double at = i / (double)rate;
                        double envelope = Math.Min(1.0, Math.Min(i, pulse - 1 - i) / (double)edge);
                        double phase = 2 * Math.PI * (frequencies[beep] * at + 120 * at * at);
                        double tone = Math.Sin(phase) + 0.16 * Math.Sin(phase * 2);
                        writer.Write((short)(tone * envelope * 6700));
                    }
                }
                return AudioRecording.MakeWave(buffer.ToArray(), rate);
            }
        }
    }
}
