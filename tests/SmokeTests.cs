using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Wpf = System.Windows;
using System.Threading;
using System.Windows.Forms;

namespace Reminder
{
    internal static class SmokeTests
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--preview-images")
            {
                RenderPreviews(args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--layout")
            {
                CheckLayout(args[1]);
                return;
            }
            if (args.Length == 1 && args[0] == "--shortcut")
            {
                CheckShortcut();
                return;
            }
            if (args.Length == 3 && args[0] == "--voice")
            {
                string phrase = VoiceTranscription.Transcribe(File.ReadAllBytes(args[1]), args[2], CancellationToken.None);
                Console.WriteLine(phrase);
                string title;
                DateTime when;
                Priority? priority;
                var reference = new DateTime(2026, 11, 27, 11, 15, 20);
                Check(Scheduling.TryRead(phrase, reference, out title, out when, out priority) &&
                    when == new DateTime(2026, 11, 28, 14, 0, 0) && priority == Priority.High,
                    "transcrição em português e preenchimento do horário e prioridade");
                return;
            }
            if (args.Length == 0)
            {
                LaunchPreview();
                return;
            }

            var now = new DateTime(2026, 11, 27, 11, 15, 20);
            Parse("Retornar chamado amanhã às 14h, prioridade alta.", now,
                "Retornar chamado", new DateTime(2026, 11, 28, 14, 0, 0), Priority.High);
            Parse("Me lembre de revisar a fila em cinco minutos, prioridade baixa.", now,
                "revisar a fila", new DateTime(2026, 11, 27, 11, 20, 0), Priority.Low);
            Parse("Enviar relatório dia 02/12/2026 às 16:30", now,
                "Enviar relatório", new DateTime(2026, 12, 2, 16, 30, 0), null);
            Parse("Retornar às duas e meia da tarde", now,
                "Retornar", new DateTime(2026, 11, 27, 14, 30, 0), null);
            Parse("Retornar chamado amanhã às quatorze horas e 30 minutos com prioridade alta", now,
                "Retornar chamado", new DateTime(2026, 11, 28, 14, 30, 0), Priority.High);
            Parse("Retornar às 8h", now, "Retornar", new DateTime(2026, 11, 27, 8, 0, 0), null);
            Parse("Preciso que você me lembre as 1550 de executar a consulta, definir essa lembrete como a prioridade alta.", now,
                "executar a consulta", new DateTime(2026, 11, 27, 15, 50, 0), Priority.High);
            Parse("Me lembre às 17:50 de executar a consulta.", now, "executar a consulta",
                new DateTime(2026, 11, 27, 17, 50, 0), null);
            Parse("Me lembre amanhã às dezessete horas e cinquenta de executar a consulta.", now, "executar a consulta",
                new DateTime(2026, 11, 28, 17, 50, 0), null);
            DateTime confirmed;
            Check(!Scheduling.TryGetFutureTime(now.Date, "", now, out confirmed), "bloqueio sem hora");
            Check(!Scheduling.TryGetFutureTime(now.Date, "08:00", now, out confirmed), "bloqueio de hora passada sem mudar o dia");
            Check(!Scheduling.TryGetFutureTime(now.Date, "17:60", now, out confirmed), "minuto inválido");
            Check(Scheduling.TryReadDateInput("02 12", 2026, out var shortDate) && shortDate == new DateTime(2026, 12, 2),
                "dia e mês com espaço usam o ano de referência");
            Check(Scheduling.TryReadDateInput("2/12", 2026, out shortDate) && shortDate == new DateTime(2026, 12, 2) &&
                Scheduling.TryReadDateInput("02/12/2027", 2026, out shortDate) && shortDate == new DateTime(2027, 12, 2),
                "data abreviada com barra e ano explícito");
            Check(!Scheduling.TryReadDateInput("31 02", 2026, out _) && !Scheduling.TryReadDateInput("29/02", 2026, out _) &&
                Scheduling.TryReadDateInput("29/02", 2028, out _), "dias inválidos e ano bissexto");
            Check(Scheduling.TryReadClockInput("17", out var shortClock) && shortClock == TimeSpan.FromHours(17) &&
                Scheduling.TryReadClockInput("0", out shortClock) && shortClock == TimeSpan.Zero &&
                !Scheduling.TryReadClockInput("24", out _), "horas inteiras em formato de 24 horas");
            Check(Dashboard.FormatDateHeading(new DateTime(2026, 12, 1)) == "Terça-feira, 01 de dezembro" &&
                Dashboard.FormatDateHeading(new DateTime(2026, 12, 2)) == "Quarta-feira, 02 de dezembro", "dia da semana por extenso");
            Check(Scheduling.TryReadDateInput("0212", 2026, out shortDate) && shortDate == new DateTime(2026, 12, 2) &&
                !Scheduling.TryReadDateInput("3102", 2026, out _), "data compacta válida e inválida");
            Check(Scheduling.TryReadClockInput("1755", out shortClock) && shortClock == new TimeSpan(17, 55, 0) &&
                Scheduling.TryReadClockInput("0000", out shortClock) && shortClock == TimeSpan.Zero &&
                !Scheduling.TryReadClockInput("1760", out _) && !Scheduling.TryReadClockInput("2400", out _), "hora compacta válida e inválida");
            Reject("Retornar 31/11 às 14h", now);
            Reject("Retornar amanhã às 25h", now);
            Reject("Me lembre às 15:50 de executar a consulta às 17:50.", now);
            Reject("Me lembre às 17:50 de executar a consulta amanhã.", now);
            Reject("Retornar em 0 minutos", now);
            Reject("Retornar chamado sem horário", now);

            var silent = AudioRecording.MakeWave(new byte[48000 * 2], 48000);
            Check(silent.Length == 32044 && BitConverter.ToInt32(silent, 24) == 16000 &&
                !VoiceTranscription.HasSignal(silent), "conversão para WAV mono e rejeição de silêncio");
            var samples = new byte[48000 * 2];
            for (int i = 1; i < samples.Length; i += 2) samples[i] = 8;
            Check(VoiceTranscription.HasSignal(AudioRecording.MakeWave(samples, 48000)), "detecção de áudio capturado");
            var inputs = AudioRecording.Inputs();
            Check(inputs.Count > 0 && inputs[0].Id == "" && inputs.Select(input => input.Id).Distinct().Count() == inputs.Count,
                "identificação das entradas de áudio");
            Console.WriteLine("Entradas de áudio detectadas: " + (inputs.Count - 1) + ".");
            var alertWave = AlertSound.CreateWave();
            Check(BitConverter.ToInt32(alertWave, 8) == 0x45564157 && BitConverter.ToInt32(alertWave, 24) == 16000 &&
                BitConverter.ToInt32(alertWave, 40) == alertWave.Length - 44,
                "áudio do alerta em WAV PCM");
            Check(alertWave.Skip(44).Any(value => value != 0) && new ReminderPreferences().SoundEnabled,
                "som de alerta ativo por padrão");
            File.WriteAllBytes(Path.Combine(args[0], "Reminder-alerta.wav"), alertWave);

            string folder = Path.Combine(args[0], "store-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var utc = DateTime.SpecifyKind(now, DateTimeKind.Utc);
                var store = new TaskStore(folder);
                var low = Item("Conferir fila", utc.AddMinutes(-4), Priority.Low);
                var high = Item("Retornar chamado", utc.AddMinutes(-2), Priority.High);
                var later = Item("Conferir pendências", utc.AddMinutes(20), Priority.High);
                store.Put(low);
                store.Put(high);
                store.Put(later);
                store = new TaskStore(folder);
                Check(store.Due(utc).Select(item => item.Id).SequenceEqual(new[] { high.Id, low.Id }), "ordem dos alertas");
                var queue = store.NextDue(store.DatabasePath, utc);
                Check(queue.Item.Id == high.Id && queue.Count == 2, "próximo alerta e total da fila em SQLite");
                store.Put(high.With(high.Title, utc.AddMinutes(10), high.Priority, null));
                store.Put(low.With(low.Title, low.DueUtc, low.Priority, utc));
                store = new TaskStore(folder);
                Check(!store.Due(utc).Any() && store.Due(utc.AddMinutes(10)).Single().Id == high.Id, "adiar e concluir");
                Check(store.Items.Single(item => item.Id == low.Id).CompletedUtc == utc, "histórico persistido");
                store.Remove(later.Id);
                Check(new TaskStore(folder).Items.Count() == 2, "exclusão persistida");

                string legacyFolder = Path.Combine(folder, "legacy");
                Directory.CreateDirectory(legacyFolder);
                string xml = Path.Combine(legacyFolder, "lembretes.xml");
                var completed = low.With(low.Title, low.DueUtc, low.Priority, utc);
                using (var stream = File.Create(xml))
                    new System.Xml.Serialization.XmlSerializer(typeof(List<TaskItem>)).Serialize(stream, new List<TaskItem> { high, completed });
                string originalXml = File.ReadAllText(xml);
                var migrated = new TaskStore(legacyFolder);
                Check(migrated.List(false).Single().Id == high.Id && migrated.List(true).Single().CompletedUtc == utc,
                    "migração de pendentes e concluídos");
                migrated.Remove(low.Id);
                Check(new TaskStore(legacyFolder).Count(true) == 0 && File.ReadAllText(xml) == originalXml,
                    "XML preservado e importação executada uma vez");

                string moved = Path.Combine(folder, "agenda-movida.db");
                File.Move(migrated.DefaultPath, moved);
                migrated = new TaskStore(legacyFolder);
                Check(!File.Exists(migrated.DefaultPath), "banco movido não recria agenda desatualizada");
                string savedPath = null;
                Check(migrated.NormalizePath(@"\\servidor\pasta\lembretes.db") == @"\\servidor\pasta\lembretes.db",
                    "caminho UNC reconhecido");
                migrated.SelectDatabase(moved, path => savedPath = path);
                Check(savedPath == moved && new TaskStore(legacyFolder, savedPath).Items.Single().Id == high.Id,
                    "seleção de arquivo existente persistida");
                try
                {
                    migrated.SelectDatabase(xml, _ => throw new Exception("Caminho inválido aceito"));
                    Check(false, "banco inválido deve ser rejeitado");
                }
                catch (Microsoft.Data.Sqlite.SqliteException) { }
                Check(migrated.DatabasePath == moved && migrated.Items.Single().Id == high.Id,
                    "falha de seleção mantém banco anterior");
                string missing = Path.Combine(folder, "inexistente.db");
                try
                {
                    migrated.SelectDatabase(missing, _ => throw new Exception("Arquivo inexistente aceito"));
                    Check(false, "destino inexistente deve ser rejeitado");
                }
                catch (Microsoft.Data.Sqlite.SqliteException) { }
                Check(!File.Exists(missing) && migrated.DatabasePath == moved, "nenhum banco vazio criado no destino");
                File.Copy(moved, migrated.DefaultPath);
                migrated.SelectDatabase("", path => savedPath = path);
                Check(savedPath == "" && migrated.DatabasePath == migrated.DefaultPath && migrated.Items.Single().Id == high.Id,
                    "retorno ao caminho padrão");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            Console.WriteLine("Agendamento, migração do XML, troca de caminho, persistência e ordem dos alertas validados.");
        }

        private static void LaunchPreview()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var dashboard = new Dashboard(PreviewStore(Path.GetTempPath(), out var directory), icon);
            dashboard.Title = "Reminder — Prévia";
            dashboard.GuideRequested += dashboard.ShowGuide;
            dashboard.Closing += (_, e) => { if (!dashboard.GuideIsOpen) e.Cancel = false; };
            dashboard.Closed += (_, __) => Application.ExitThread();
            dashboard.Show();
            try { Application.Run(); } finally { DeletePreview(directory); }
        }

        private static TaskStore PreviewStore(string folder, out string directory)
        {
            directory = Path.Combine(folder, "reminder-preview-" + Guid.NewGuid().ToString("N"));
            var store = new TaskStore(directory);
            store.Put(Item("Retornar chamado do cliente", DateTime.UtcNow.AddHours(1), Priority.High));
            store.Put(Item("Revisar a fila de suporte", DateTime.UtcNow.AddHours(2), Priority.Normal));
            store.Put(Item("Enviar o resumo da semana", DateTime.UtcNow.AddDays(1), Priority.Low));
            store.Put(Item("Conferir os acessos da equipe", DateTime.UtcNow.AddDays(2), Priority.Normal));
            return store;
        }

        private static void DeletePreview(string directory)
        {
            foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }

        private static TaskItem Item(string title, DateTime due, Priority priority)
        {
            return new TaskItem { Id = Guid.NewGuid(), Title = title, DueUtc = due, Priority = priority };
        }

        private static void CheckShortcut()
        {
            using (var first = new VoiceShortcut(delegate { }))
            using (var second = new VoiceShortcut(delegate { }))
            {
                var combination = new ReminderPreferences { Modifiers = 7 };
                bool registered = false;
                foreach (Keys key in ReminderPreferences.ValidKeys.AsEnumerable().Reverse())
                {
                    combination.Key = key;
                    if (first.Apply(combination, delegate { })) { registered = true; break; }
                }
                Check(registered, "registro de atalho global");
                bool wrote = false;
                Check(!second.Apply(combination, delegate { wrote = true; }) && !wrote, "detecção de atalho em uso");
                var disabled = new ReminderPreferences { Enabled = false };
                Check(first.Apply(disabled, delegate { }) && second.Apply(combination, delegate { }), "liberação do atalho");
                Console.WriteLine("Registro, detecção de conflito e liberação do atalho validados.");
            }
        }

        private static void CheckLayout(string folder)
        {
            Application.EnableVisualStyles();
            var directory = Path.Combine(folder, "voice-review-" + Guid.NewGuid().ToString("N"));
            var store = new TaskStore(directory);
            using var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var dashboard = new Dashboard(store, icon);
            dashboard.GuideRequested += dashboard.ShowGuide;
            try
            {
                ShowOffscreen(dashboard);
                Click(FindButton(dashboard, "Ajuda"));
                Check(dashboard.GuideIsOpen, "Ajuda abre o guia dentro da janela");
                dashboard.UpdateLayout();
                Click(dashboard.GuideView.NextButton);
                Check(dashboard.GuideView.Topics.SelectedIndex == 1, "navegação do guia");
                Click(FindButton(dashboard.GuideView, "Fechar guia"));
                Check(!dashboard.GuideIsOpen, "encerramento explícito do guia");

                dashboard.UpdateLayout();
                var today = DateTime.Today;
                dashboard.DateText.Text = $"{today.Day:D2}{today.Month:D2}";
                PressEnter(dashboard.DateText);
                Check(dashboard.DateText.Text == today.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
                    "Enter completa a data na agenda");
                dashboard.ClockText.Text = "1755";
                PressEnter(dashboard.ClockText);
                Check(dashboard.ClockText.Text == "17:55" && !store.Items.Any(), "Enter completa a hora sem agendar");

                Check(dashboard.ImportVoice("Me lembre amanhã às 1550 de executar a consulta, definir esse lembrete como prioridade alta.", dashboard, true),
                    "interpretação de voz");
                Check(dashboard.ClockText.Text == "15:50" && dashboard.HighChoice.IsChecked == true, "horário compacto e prioridade na revisão");
                Check(!store.Items.Any(), "revisão não persiste automaticamente");
                dashboard.ClockText.Text = "1755";
                Click(dashboard.SaveButton);
                var edited = new TaskStore(directory).Items.Single();
                Check(edited.DueUtc.ToLocalTime().TimeOfDay == new TimeSpan(17, 55, 0) && edited.Priority == Priority.High,
                    "hora e prioridade confirmadas foram persistidas");

                store.Put(Item("Retornar chamado", DateTime.UtcNow.AddDays(1), Priority.Low));
                dashboard.RefreshTasks(null);
                dashboard.UpdateLayout();
                Check(dashboard.Cards.Items.Count == 2 && dashboard.CardWidth < dashboard.Cards.ActualWidth * 0.6, "dois cartões lado a lado");
                dashboard.Width = dashboard.MinWidth;
                dashboard.UpdateLayout();
                Check(dashboard.CardWidth > dashboard.Cards.ActualWidth * 0.8, "uma coluna no tamanho mínimo");
                dashboard.Cards.SelectedIndex = 0;
                Click(dashboard.DoneButton);
                Check(store.Items.Count(item => item.CompletedUtc.HasValue) == 1 && dashboard.Cards.Items.Count == 1, "concluir pela agenda");

                bool completed = false;
                int snooze = 0;
                var alert = new AlertWindow(edited, icon, item => completed = item.Id == edited.Id, (_, minutes) => snooze = minutes, () => { });
                try
                {
                    ShowOffscreen(alert);
                    alert.SnoozeChoice.SelectedIndex = 2;
                    Click(FindButton(alert, "Adiar"));
                    Click(FindButton(alert, "Concluir"));
                    Check(snooze == 15 && completed, "ações do alerta");
                }
                finally { alert.Dismiss(); }
            }
            finally
            {
                dashboard.CloseForExit();
                if (Directory.Exists(directory))
                {
                    foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
            Console.WriteLine("Guia, revisão de voz, cartões responsivos e ações do alerta validados.");
        }

        private static void ShowOffscreen(Wpf.Window window)
        {
            window.WindowStartupLocation = Wpf.WindowStartupLocation.Manual;
            window.Left = -16000;
            window.Top = -16000;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Opacity = 0;
            window.Show();
            window.Dispatcher.Invoke(() => window.UpdateLayout(), Wpf.Threading.DispatcherPriority.ApplicationIdle);
        }

        private static System.Windows.Controls.Button FindButton(Wpf.DependencyObject root, string content) =>
            VisualChildren(root).OfType<System.Windows.Controls.Button>().Single(button => Equals(button.Content, content) && button.IsVisible);

        private static void Click(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new Wpf.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

        private static void PressEnter(Wpf.UIElement control) =>
            control.RaiseEvent(new Wpf.Input.KeyEventArgs(Wpf.Input.Keyboard.PrimaryDevice,
                Wpf.PresentationSource.FromVisual(control), Environment.TickCount, Wpf.Input.Key.Enter)
            {
                RoutedEvent = Wpf.Input.Keyboard.PreviewKeyDownEvent
            });

        private static IEnumerable<Wpf.DependencyObject> VisualChildren(Wpf.DependencyObject root)
        {
            for (int index = 0; index < Wpf.Media.VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var child = Wpf.Media.VisualTreeHelper.GetChild(root, index);
                yield return child;
                foreach (var descendant in VisualChildren(child)) yield return descendant;
            }
        }

        private static void RenderPreviews(string folder)
        {
            Directory.CreateDirectory(folder);
            var store = PreviewStore(folder, out var directory);
            using var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var dashboard = new Dashboard(store, icon);
            try
            {
                ShowOffscreen(dashboard);
                foreach (var dark in new[] { false, true })
                {
                    Appearance.Dark = dark;
                    dashboard.RefreshAppearance();
                    dashboard.Cards.SelectedIndex = dark ? 0 : -1;
                    dashboard.Dispatcher.Invoke(() => dashboard.UpdateLayout(), Wpf.Threading.DispatcherPriority.ApplicationIdle);
                    RenderWindow(dashboard, Path.Combine(folder, dark ? "Reminder-2.0.0-escuro.png" : "Reminder-2.0.0-claro.png"));
                }
                dashboard.ShowGuide();
                dashboard.GuideView.Topics.SelectedIndex = 1;
                dashboard.UpdateLayout();
                RenderWindow(dashboard, Path.Combine(folder, "Reminder-2.0.0-guia.png"));

                var alert = new AlertWindow(store.Items.First(), icon, _ => { }, (_, _) => { }, () => { });
                try
                {
                    ShowOffscreen(alert);
                    RenderWindow(alert, Path.Combine(folder, "Reminder-2.0.0-alerta.png"));
                }
                finally { alert.Dismiss(); }
            }
            finally
            {
                dashboard.CloseForExit();
                DeletePreview(directory);
            }
        }

        private static void RenderWindow(Wpf.Window window, string filename)
        {
            var content = (Wpf.FrameworkElement)window.Content;
            var drawing = new Wpf.Media.DrawingVisual();
            var margin = content.Margin;
            var bounds = new Wpf.Rect(0, 0, content.ActualWidth + margin.Left + margin.Right, content.ActualHeight + margin.Top + margin.Bottom);
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle((Wpf.Media.Brush)window.FindResource("Canvas"), null, bounds);
                context.DrawRectangle(new Wpf.Media.VisualBrush(content), null,
                    new Wpf.Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight));
            }
            var bitmap = new Wpf.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height), 96, 96, Wpf.Media.PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var encoder = new Wpf.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(Wpf.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(filename);
            encoder.Save(file);
        }

        private static void Parse(string input, DateTime now, string expectedTitle, DateTime expectedWhen, Priority? expectedPriority)
        {
            string title;
            DateTime when;
            Priority? priority;
            Check(Scheduling.TryRead(input, now, out title, out when, out priority) &&
                title == expectedTitle && when == expectedWhen && priority == expectedPriority, input);
        }

        private static void Reject(string input, DateTime now)
        {
            string title;
            DateTime when;
            Priority? priority;
            Check(!Scheduling.TryRead(input, now, out title, out when, out priority), input);
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Falha no teste: " + description);
        }
    }
}
