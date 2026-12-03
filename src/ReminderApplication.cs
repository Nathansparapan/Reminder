using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Reminder
{
    internal sealed class ReminderApplication : ApplicationContext
    {
        private const string HelpRegistryKey = @"Software\Reminder";
        private const string HelpRegistryValue = "GuiaVersaoVista";
        private static readonly string CurrentVersion = typeof(ReminderApplication).Assembly.GetName().Version.ToString();
        private readonly TaskStore store;
        private readonly EventWaitHandle showSignal;
        private readonly EventWaitHandle guideSignal;
        private readonly AlertSound sound = new AlertSound();
        private readonly Dashboard dashboard;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Icon icon;
        private readonly VoiceShortcut shortcut;
        private readonly string voiceEngine = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Voz");
        private ReminderPreferences preferences;
        private VoiceCaptureWindow capture;
        private bool shortcutAvailable;
        private bool settingsOpen;
        private AlertWindow alert;
        private bool guideSeen;
        private DateTime nextSoundUtc;
        private DateTime nextDatabaseCheckUtc;
        private bool checkingAlerts;
        private bool databaseUnavailable;
        private bool closing;
        private int agendaRevision;

        public ReminderApplication(TaskStore store, EventWaitHandle showSignal, EventWaitHandle guideSignal)
        {
            this.store = store;
            this.showSignal = showSignal;
            this.guideSignal = guideSignal;
            preferences = ReminderPreferences.Load();
            guideSeen = Registry.GetValue(@"HKEY_CURRENT_USER\" + HelpRegistryKey, HelpRegistryValue, "") as string == CurrentVersion;
            Appearance.Dark = preferences.DarkTheme;
            icon = (Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Information.Clone());
            dashboard = new Dashboard(store, icon);
            dashboard.Changed += AgendaChanged;
            dashboard.VoiceRequested += StartVoice;
            dashboard.SettingsRequested += OpenSettings;
            dashboard.GuideRequested += OpenHelp;
            dashboard.GuideDismissed += MarkGuideSeen;
            shortcut = new VoiceShortcut(StartVoice);
            shortcutAvailable = shortcut.Apply(preferences, delegate { });
            menu = new ContextMenuStrip();
            menu.Items.Add("Abrir Reminder", null, delegate { Open(); });
            menu.Items.Add("Gravar por voz", null, delegate { StartVoice(); });
            menu.Items.Add("Configurações", null, delegate { OpenSettings(); });
            menu.Items.Add("Ajuda", null, delegate { OpenHelp(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Encerrar Reminder", null, delegate { ExitThread(); });
            tray = new NotifyIcon { Icon = icon, Text = "Reminder", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { Open(); };
            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += delegate
            {
                dashboard.RefreshCalendarDate();
                if (!settingsOpen && capture == null && guideSignal.WaitOne(0)) OpenPostInstall();
                else if (showSignal.WaitOne(0)) Open();
                RefreshAlert();
            };
            timer.Start();
        }

        public void OpenPostInstall()
        {
            guideSeen = false;
            OpenHelp();
        }

        public void Open()
        {
            ShowDashboard();
            if (!guideSeen && !dashboard.GuideIsOpen) dashboard.ShowGuide();
        }

        private void ShowDashboard()
        {
            dashboard.Show();
            if (dashboard.WindowState == System.Windows.WindowState.Minimized)
                dashboard.WindowState = System.Windows.WindowState.Normal;
            dashboard.Activate();
        }

        private void OpenHelp()
        {
            if (settingsOpen) return;
            ShowDashboard();
            dashboard.ShowGuide();
        }

        private void MarkGuideSeen()
        {
            if (guideSeen) return;
            guideSeen = true;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(HelpRegistryKey))
                    key.SetValue(HelpRegistryValue, CurrentVersion, RegistryValueKind.String);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        private void OpenSettings()
        {
            if (settingsOpen || dashboard.GuideIsOpen) return;
            if (capture != null) { capture.Activate(); return; }
            settingsOpen = true;
            try
            {
                using (var settings = new SettingsWindow(preferences, shortcutAvailable, icon, ApplyPreferences, sound.Play, OpenDatabaseSettings))
                {
                    if (dashboard.IsVisible) settings.ShowDialog(dashboard);
                    else settings.ShowDialog();
                }
            }
            finally { settingsOpen = false; }
        }

        private void OpenDatabaseSettings(IWin32Window owner)
        {
            using var settings = new DatabaseWindow(store, icon, SelectDatabase);
            settings.ShowDialog(owner);
        }

        private bool SelectDatabase(string input, IWin32Window owner)
        {
            string previous = store.DatabasePath;
            string next = store.NormalizePath(input);
            bool changed = !string.Equals(previous, next, StringComparison.OrdinalIgnoreCase);
            if (changed && dashboard.IsEditing &&
                MessageBox.Show(owner, "Trocar o banco encerra a edição do lembrete atual. Continuar?",
                    "Reminder", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;
            store.SelectDatabase(next, value =>
            {
                using var key = Registry.CurrentUser.CreateSubKey(HelpRegistryKey);
                key.SetValue("CaminhoBanco", value, RegistryValueKind.String);
            });
            if (changed) CloseAlert();
            databaseUnavailable = false;
            if (changed) dashboard.RefreshDatabase();
            else dashboard.RefreshTasks(null);
            AgendaChanged();
            return true;
        }

        private bool ApplyPreferences(ReminderPreferences next)
        {
            if (!shortcut.Apply(next, next.Save)) return false;
            if (preferences.SoundEnabled != next.SoundEnabled)
            {
                nextSoundUtc = DateTime.MinValue;
                if (!next.SoundEnabled) sound.Stop();
            }
            preferences = next;
            shortcutAvailable = true;
            if (Appearance.Dark != next.DarkTheme)
            {
                Appearance.Dark = next.DarkTheme;
                dashboard.RefreshAppearance();
                if (alert != null) alert.RefreshAppearance();
            }
            return true;
        }

        private void StartVoice()
        {
            if (settingsOpen || dashboard.GuideIsOpen) return;
            if (capture != null)
            {
                capture.Activate();
                capture.Toggle();
                return;
            }

            var inputs = AudioRecording.Inputs();
            var input = inputs.Find(device => device.Id == preferences.InputId);
            if (input == null)
            {
                var message = "O microfone selecionado está desconectado. Abrir Configurações para escolher outra entrada?";
                DialogResult result;
                settingsOpen = true;
                try { result = MessageBox.Show(message, "Reminder", MessageBoxButtons.YesNo, MessageBoxIcon.Information); }
                finally { settingsOpen = false; }
                if (result == DialogResult.Yes) OpenSettings();
                return;
            }

            string shortcutText = preferences.Enabled && shortcutAvailable ? preferences.ShortcutText : null;
            capture = new VoiceCaptureWindow(input, shortcutText, voiceEngine, icon, delegate(string phrase, bool allowReplace)
            {
                if (!dashboard.ImportVoice(phrase, capture, allowReplace)) return false;
                Open();
                return true;
            });
            capture.FormClosed += delegate { capture = null; };
            capture.Show();
            capture.Activate();
        }

        private void AgendaChanged()
        {
            agendaRevision++;
            nextDatabaseCheckUtc = DateTime.MinValue;
            RefreshAlert();
        }

        private async void RefreshAlert()
        {
            DateTime now = DateTime.UtcNow;
            if (closing || checkingAlerts || now < nextDatabaseCheckUtc) return;
            int revision = agendaRevision;
            string path = store.DatabasePath;
            checkingAlerts = true;
            TaskItem item;
            int count;
            try
            {
                (item, count) = await Task.Run(() => store.NextDue(path, now));
            }
            catch (Exception error) when (error is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
            {
                if (closing || revision != agendaRevision) return;
                nextDatabaseCheckUtc = DateTime.UtcNow.AddSeconds(10);
                if (!databaseUnavailable)
                {
                    databaseUnavailable = true;
                    dashboard.ReportDatabaseError();
                    tray.ShowBalloonTip(5500, "Reminder", "Banco de dados indisponível. Os alertas serão retomados quando ele voltar a responder.", ToolTipIcon.Warning);
                }
                sound.Stop();
                return;
            }
            finally { checkingAlerts = false; }
            if (closing || revision != agendaRevision) return;
            if (databaseUnavailable)
            {
                databaseUnavailable = false;
                dashboard.RefreshTasks(null);
                nextSoundUtc = DateTime.MinValue;
            }
            if (item == null)
            {
                CloseAlert();
                return;
            }

            if (alert == null || alert.Item.Id != item.Id || alert.Item.DueUtc != item.DueUtc ||
                alert.Item.Title != item.Title || alert.Item.Priority != item.Priority)
            {
                CloseAlert();
                dashboard.RefreshTasks(null);
                alert = new AlertWindow(item, icon, Complete, Snooze, Open);
                alert.UpdateQueue(count);
                alert.Show();
                nextSoundUtc = DateTime.MinValue;
            }
            else alert.UpdateQueue(count);
            if (preferences.SoundEnabled && now >= nextSoundUtc)
            {
                sound.Play();
                nextSoundUtc = now.AddSeconds(item.Priority == Priority.High ? 8 : 12);
            }
        }

        private void Complete(TaskItem item)
        {
            SaveAlertAction(item.With(item.Title, item.DueUtc, item.Priority, DateTime.UtcNow), "Lembrete concluído.");
        }

        private void Snooze(TaskItem item, int minutes)
        {
            SaveAlertAction(item.With(item.Title, DateTime.UtcNow.AddMinutes(minutes), item.Priority, null),
                "Lembrete adiado por " + minutes + " min.");
        }

        private void SaveAlertAction(TaskItem item, string message)
        {
            try { store.Put(item); }
            catch (Exception error)
            {
                MessageBox.Show(alert, "Não foi possível salvar a alteração.\n\n" + error.Message,
                    "Reminder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            dashboard.RefreshTasks(message);
            CloseAlert();
            AgendaChanged();
        }

        private void CloseAlert()
        {
            if (alert == null) return;
            var closed = alert;
            alert = null;
            closed.Dismiss();
            sound.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closing = true;
                timer.Dispose();
                shortcut.Dispose();
                if (capture != null) capture.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                CloseAlert();
                sound.Dispose();
                dashboard.CloseForExit();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
