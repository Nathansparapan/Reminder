using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Reminder
{
    internal static class VoiceTranscription
    {
        private const string ModelFile = "ggml-base-q5_1.bin";

        public static void CheckEngine(string directory)
        {
            if (!File.Exists(Path.Combine(directory, "whisper-cli.exe")) ||
                !File.Exists(Path.Combine(directory, ModelFile)))
                throw new IOException("O motor de voz está indisponível. Reinstale o Reminder pelo MSI.");
        }

        public static string Transcribe(byte[] wave, string directory, CancellationToken cancellation)
        {
            CheckEngine(directory);
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(directory, "whisper-cli.exe"),
                    Arguments = "-m " + ModelFile + " -f - -of reminder -l pt -nt -np -ng -t " +
                        Math.Max(1, Math.Min(4, Environment.ProcessorCount)),
                    WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                cancellation.ThrowIfCancellationRequested();
                if (!process.Start()) throw new IOException("Não foi possível iniciar o motor de voz.");
                using (cancellation.Register(() => StopProcess(process)))
                try
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    var input = SendWave(process.StandardInput, wave);
                    var elapsed = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (elapsed.Elapsed > TimeSpan.FromMinutes(3))
                            throw new TimeoutException("A transcrição levou mais de três minutos. Tente uma frase mais curta.");
                    }
                    cancellation.ThrowIfCancellationRequested();
                    if (process.ExitCode == unchecked((int)0xC0000135) || process.ExitCode == unchecked((int)0xC0000139))
                        throw new IOException("O motor de voz precisa do Microsoft Visual C++ Redistributable v14 (x64).");
                    if (process.ExitCode != 0)
                        throw new IOException("O motor de voz falhou. Código: " + process.ExitCode);
                    input.GetAwaiter().GetResult();
                    string details = error.GetAwaiter().GetResult();
                    string text = output.GetAwaiter().GetResult();
                    if (string.IsNullOrWhiteSpace(text) && details.IndexOf("failed to read", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new IOException("O motor não conseguiu ler o áudio. " + details.Trim());
                    return string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                }
                finally
                {
                    StopProcess(process);
                    process.WaitForExit();
                }
            }
        }

        private static void StopProcess(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        private static async Task SendWave(StreamWriter writer, byte[] wave)
        {
            try { await writer.BaseStream.WriteAsync(wave, 0, wave.Length).ConfigureAwait(false); }
            finally { writer.BaseStream.Close(); }
        }

        public static bool HasSignal(byte[] wave)
        {
            if (wave.Length < 16044) return false;
            int active = 0;
            for (int i = 44; i + 1 < wave.Length; i += 2)
                if (Math.Abs((int)BitConverter.ToInt16(wave, i)) >= 180 && ++active >= 320) return true;
            return false;
        }
    }
}
