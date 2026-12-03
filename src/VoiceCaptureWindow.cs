using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Reminder
{
    internal sealed class VoiceCaptureWindow : Form
    {
        private readonly AudioInput input;
        private readonly string engine;
        private readonly Func<string, bool, bool> useText;
        private readonly Label state = Appearance.Label("", 10, Appearance.Muted);
        private readonly Button action = Appearance.Button("Terminar gravação", 167, true);
        private readonly Button retry = Appearance.Button("Gravar de novo", 139);
        private readonly Button close = Appearance.Button("Cancelar", 96);
        private readonly TextBox text = new TextBox();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 80 };
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly string shortcut;
        private AudioRecording recording;
        private CancellationTokenSource transcription;
        public VoiceCaptureWindow(AudioInput input, string shortcut, string engine, Icon icon, Func<string, bool, bool> useText)
        {
            this.input = input;
            this.engine = engine;
            this.useText = useText;
            this.shortcut = shortcut;
            Text = "Reminder — Captura de voz";
            Icon = icon;
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(510, 278);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;

            Add(Appearance.Label("Captura de voz", 19, Appearance.Text, true), 18, 12);
            var device = Appearance.Label(input.Name, 10, Appearance.Muted);
            device.AutoEllipsis = true;
            device.AutoSize = false;
            device.Size = new Size(471, 25);
            Add(device, 19, 49);
            state.AutoSize = false;
            state.Size = new Size(471, 53);
            Add(state, 19, 78);
            text.Multiline = true;
            text.AccessibleName = "Texto transcrito";
            text.ScrollBars = ScrollBars.Vertical;
            text.Size = new Size(470, 89);
            Add(text, 20, 133);
            Add(action, 19, 232);
            Add(retry, 194, 232);
            Add(close, 394, 232);
            close.Click += delegate { Close(); };
            CancelButton = close;
            action.Click += delegate
            {
                if (recording != null) Toggle();
                else if (text.Text.Trim().Length > 240) ShowDraft("Encurte o texto para 240 caracteres antes de enviá-lo para a agenda.");
                else if (!string.IsNullOrWhiteSpace(text.Text) && useText(text.Text.Trim(), true)) Close();
            };
            retry.Click += delegate { StartRecording(); };
            timer.Tick += delegate
            {
                try
                {
                    recording.Poll();
                    if (elapsed.Elapsed.TotalSeconds >= 45) FinishRecording(false);
                    else ShowRecordingState();
                }
                catch (Exception error) { ShowError(error.Message); }
            };
            Shown += delegate { StartRecording(); };
            Appearance.Apply(this);
        }

        public void Toggle() { FinishRecording(true); }

        private async void FinishRecording(bool userFinished)
        {
            if (recording == null) return;
            timer.Stop();
            byte[] wave;
            try
            {
                wave = recording.Finish();
                recording = null;
            }
            catch (Exception error)
            {
                ShowError(error.Message);
                return;
            }
            if (!VoiceTranscription.HasSignal(wave))
            {
                ShowError("Nenhum áudio audível capturado. Confira o microfone e tente de novo.");
                return;
            }
            state.ForeColor = Appearance.Muted;
            state.Text = "Transcrevendo no computador…";
            action.Enabled = retry.Enabled = false;
            var source = new CancellationTokenSource();
            transcription = source;
            try
            {
                string result = await Task.Run(() => VoiceTranscription.Transcribe(wave, engine, source.Token));
                if (IsDisposed || source.IsCancellationRequested) return;
                if (string.IsNullOrWhiteSpace(result))
                {
                    ShowError("Nenhuma fala foi reconhecida. Tente de novo mais perto do microfone.");
                    return;
                }
                text.Text = result.Trim();
                if (text.Text.Length > 240)
                {
                    ShowDraft("Encurte o texto para 240 caracteres antes de enviá-lo para a agenda.");
                    return;
                }
                if (!userFinished)
                {
                    ShowDraft("A gravação atingiu 45 segundos. Confira o texto na agenda para agendar.");
                    return;
                }
                if (useText(text.Text, false)) Close();
                else ShowDraft("Já existe um rascunho aberto. Revise esta gravação antes de enviá-la para a agenda.");
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!IsDisposed && !source.IsCancellationRequested) ShowError(error.Message);
            }
            finally
            {
                transcription = null;
                source.Dispose();
            }
        }

        private void ShowDraft(string message)
        {
            state.ForeColor = Appearance.Muted;
            state.Text = message;
            text.ReadOnly = false;
            text.Enabled = true;
            action.Text = "Abrir na agenda";
            action.Enabled = retry.Enabled = true;
            text.Focus();
        }

        private void StartRecording()
        {
            if (transcription != null || recording != null) return;
            var current = AudioRecording.Inputs().Find(candidate => candidate.Id == input.Id);
            if (current == null)
            {
                ShowError("O microfone selecionado está desconectado. Reconecte-o ou escolha outra entrada em Configurações.");
                return;
            }
            try
            {
                VoiceTranscription.CheckEngine(engine);
                recording = new AudioRecording(current);
                text.Clear();
                text.ReadOnly = false;
                text.Enabled = false;
                retry.Enabled = false;
                action.Enabled = true;
                action.Text = "Terminar gravação";
                elapsed.Restart();
                ShowRecordingState();
                timer.Start();
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void ShowRecordingState()
        {
            state.ForeColor = Appearance.Danger;
            state.Text = "Gravando  " + elapsed.Elapsed.ToString(@"mm\:ss") + " / 00:45" + Environment.NewLine +
                (shortcut == null ? "Clique em Terminar gravação." : "Ao terminar, pressione " + shortcut + " ou use o botão abaixo.");
        }

        private void ShowError(string message)
        {
            timer.Stop();
            if (recording != null) recording.Dispose();
            recording = null;
            state.ForeColor = Appearance.Danger;
            state.Text = message;
            action.Enabled = text.Enabled = false;
            retry.Enabled = true;
        }

        private void Add(Control control, int x, int y)
        {
            control.Location = new Point(x, y);
            Controls.Add(control);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                if (recording != null) recording.Dispose();
                recording = null;
                if (transcription != null) transcription.Cancel();
            }
            base.Dispose(disposing);
        }
    }
}
