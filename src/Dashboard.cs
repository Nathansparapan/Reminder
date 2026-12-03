using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Reminder
{
    internal partial class Dashboard : Window, Forms.IWin32Window
    {
        private readonly TaskStore store;
        private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
        private Guid? editing;
        private bool reviewingVoice;
        private bool exiting;
        private string reviewedTitle;
        private DateTime displayedDay;
        public event Action Changed;
        public event Action VoiceRequested;
        public event Action SettingsRequested;
        public event Action GuideRequested;
        public event Action GuideDismissed;

        public static readonly DependencyProperty CardWidthProperty = DependencyProperty.Register(
            nameof(CardWidth), typeof(double), typeof(Dashboard), new PropertyMetadata(236.0));
        public double CardWidth { get => (double)GetValue(CardWidthProperty); private set => SetValue(CardWidthProperty, value); }
        public bool GuideIsOpen => GuideView.Visibility == Visibility.Visible;
        public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

        public Dashboard(TaskStore store, System.Drawing.Icon icon)
        {
            this.store = store;
            InitializeComponent();
            GuideView.Dismissed += CloseGuide;
            Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            ElementHost.EnableModelessKeyboardInterop(this);
            SourceInitialized += delegate { DesktopTheme.Apply(this, Appearance.Dark); };
            ResetEditor();
            RefreshAppearance();
        }

        public void ShowGuide()
        {
            if (!GuideIsOpen)
            {
                GuideView.Reset();
                GuideView.Visibility = Visibility.Visible;
                AgendaView.Visibility = Visibility.Collapsed;
                Title = "Reminder — Como usar";
            }
            GuideView.FocusNavigation();
        }

        public void CloseForExit()
        {
            exiting = true;
            Close();
        }

        private void CloseGuide()
        {
            if (!GuideIsOpen) return;
            GuideView.Visibility = Visibility.Collapsed;
            AgendaView.Visibility = Visibility.Visible;
            Title = "Reminder";
            TaskTitle.Focus();
            GuideDismissed?.Invoke();
        }

        private void WindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (exiting || Dispatcher.HasShutdownStarted) return;
            e.Cancel = true;
            if (GuideIsOpen) CloseGuide();
            else Hide();
        }

        private void WindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F1) { GuideRequested?.Invoke(); e.Handled = true; }
            else if (!GuideIsOpen && e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ResetEditor();
                TaskTitle.Focus();
                e.Handled = true;
            }
        }

        private void HelpClick(object sender, RoutedEventArgs e) => GuideRequested?.Invoke();
        private void SettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
        private void VoiceClick(object sender, RoutedEventArgs e) => VoiceRequested?.Invoke();
        private void InterpretClick(object sender, RoutedEventArgs e) => Interpret(true);
        private void SaveClick(object sender, RoutedEventArgs e) => SaveTask();
        private void CancelClick(object sender, RoutedEventArgs e) { ResetEditor(); SetStatus(""); }
        private void EditClick(object sender, RoutedEventArgs e) => EditSelected();
        private void DoneClick(object sender, RoutedEventArgs e) => CompleteSelected();
        private void DeleteClick(object sender, RoutedEventArgs e) => DeleteSelected();
        private void FilterClick(object sender, RoutedEventArgs e) => RefreshTasks(null);
        private void SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateActions();

        private void TitleKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !reviewingVoice) { SaveTask(); e.Handled = true; }
        }

        private void CardsKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { EditSelected(); e.Handled = true; }
        }

        private void CardDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Cards, source) is ListBoxItem)
                EditSelected();
        }

        private void CardsSizeChanged(object sender, SizeChangedEventArgs e)
        {
            double area = Math.Max(130, e.NewSize.Width - SystemParameters.VerticalScrollBarWidth - 2);
            CardWidth = Math.Floor(area / Math.Max(1, (int)(area / 220)));
        }

        private const string DateError = "Informe uma data válida, como 0212 ou 02/12.";
        private const string ClockError = "Informe uma hora válida, como 17, 1755 ou 17:55.";

        private bool NormalizeDate(int year, out DateTime date)
        {
            if (!Scheduling.TryReadDateInput(DateText.Text, year, out date)) return false;
            DateText.Text = date.ToString("dd/MM/yyyy", Culture);
            if (StatusText.Text == DateError) SetStatus("");
            return true;
        }

        private bool NormalizeClock()
        {
            if (!Scheduling.TryReadClockInput(ClockText.Text, out var time)) return false;
            ClockText.Text = time.ToString(@"hh\:mm", Culture);
            if (StatusText.Text == ClockError) SetStatus("");
            return true;
        }

        private void DateInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (NormalizeDate(DateTime.Today.Year, out _)) ClockText.Focus();
            else SetStatus(DateError);
        }

        private void ClockInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!NormalizeClock()) SetStatus(ClockError);
        }

        private void DateInputLostFocus(object sender, KeyboardFocusChangedEventArgs e) =>
            NormalizeDate(DateTime.Today.Year, out _);

        private void ClockInputLostFocus(object sender, KeyboardFocusChangedEventArgs e) => NormalizeClock();

        private void CalendarClick(object sender, RoutedEventArgs e)
        {
            DateTime today = DateTime.Today;
            DateTime day = NormalizeDate(today.Year, out var value) ? value : today;
            DateCalendar.SelectedDate = day;
            DateCalendar.DisplayDate = day;
            DatePopup.IsOpen = true;
            DateCalendar.Focus();
        }

        private void CalendarMouseUp(object sender, MouseButtonEventArgs e)
        {
            for (var source = e.OriginalSource as Visual; source != null; source = VisualTreeHelper.GetParent(source) as Visual)
                if (source is CalendarDayButton { IsEnabled: true, DataContext: DateTime date })
                {
                    CommitDate(date);
                    e.Handled = true;
                    break;
                }
        }

        private void CalendarKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { CommitDate(DateCalendar.SelectedDate); e.Handled = true; }
            if (e.Key == Key.Escape) { DatePopup.IsOpen = false; DateText.Focus(); e.Handled = true; }
        }

        private void CommitDate(DateTime? date)
        {
            if (date.HasValue) DateText.Text = date.Value.ToString("dd/MM/yyyy", Culture);
            DatePopup.IsOpen = false;
            DateText.Focus();
        }

        private Priority SelectedPriority => HighChoice.IsChecked == true ? Priority.High :
            LowChoice.IsChecked == true ? Priority.Low : Priority.Normal;

        private void SetPriority(Priority priority)
        {
            switch (priority)
            {
                case Priority.High: HighChoice.IsChecked = true; break;
                case Priority.Low: LowChoice.IsChecked = true; break;
                default: NormalChoice.IsChecked = true; break;
            }
        }

        private void SetStatus(string text) { StatusText.Text = text; }

        public void RefreshAppearance()
        {
            DesktopTheme.Apply(this, Appearance.Dark);
            RefreshTasks(null);
        }

        public bool ImportVoice(string phrase, Forms.IWin32Window owner, bool allowReplace)
        {
            if ((editing.HasValue || !string.IsNullOrWhiteSpace(TaskTitle.Text)) &&
                (!allowReplace || Forms.MessageBox.Show(owner, "Substituir o rascunho que está aberto na agenda?", "Reminder",
                    Forms.MessageBoxButtons.YesNo, Forms.MessageBoxIcon.Question, Forms.MessageBoxDefaultButton.Button2) != Forms.DialogResult.Yes))
                return false;
            ResetEditor();
            reviewingVoice = true;
            EditorHeading.Text = "Revisar lembrete por voz";
            SaveButton.Content = "Confirmar lembrete";
            CancelButton.Visibility = Visibility.Visible;
            TaskTitle.Text = phrase;
            if (!Interpret(false))
                SetStatus("Horário não confirmado. Informe a data e digite a hora no formato HH:mm.");
            return true;
        }

        private void ResetEditor()
        {
            editing = null;
            reviewingVoice = false;
            reviewedTitle = null;
            EditorHeading.Text = "Novo lembrete";
            SaveButton.Content = "Agendar lembrete";
            CancelButton.Visibility = Visibility.Collapsed;
            TaskTitle.Clear();
            DateText.Text = DateTime.Today.ToString("dd/MM/yyyy", Culture);
            ClockText.Clear();
            SetPriority(Priority.Normal);
        }

        private bool Interpret(bool reportFailure)
        {
            var now = DateTime.Now;
            if (!Scheduling.TryRead(TaskTitle.Text, now, out var title, out var when, out var priority) ||
                !Scheduling.TryGetFutureTime(when, when.ToString("HH:mm", Culture), now, out var validated))
            {
                if (reportFailure)
                {
                    if (reviewingVoice) ClockText.Clear();
                    SetStatus("Data ou hora futura não reconhecida. Preencha os campos.");
                }
                return false;
            }
            TaskTitle.Text = reviewedTitle = title;
            DateText.Text = validated.ToString("dd/MM/yyyy", Culture);
            ClockText.Text = validated.ToString("HH:mm", Culture);
            if (priority.HasValue) SetPriority(priority.Value);
            SetStatus("Confira " + validated.ToString("dd/MM/yyyy 'às' HH:mm", Culture) + " e a prioridade antes de salvar.");
            return true;
        }

        internal void SaveTask()
        {
            string title = TaskTitle.Text.Trim();
            if (title.Length == 0)
            {
                SetStatus("Informe a tarefa que deseja lembrar.");
                TaskTitle.Focus();
                return;
            }
            if (!reviewingVoice && string.IsNullOrWhiteSpace(ClockText.Text) && title != reviewedTitle && Interpret(false)) return;
            DateTime now = DateTime.Now;
            if (!NormalizeDate(now.Year, out var date))
            {
                SetStatus(DateError);
                DateText.Focus();
                return;
            }
            if (!NormalizeClock())
            {
                SetStatus(ClockError);
                ClockText.Focus();
                return;
            }
            if (!Scheduling.TryGetFutureTime(date, ClockText.Text, now, out var when))
            {
                SetStatus("Escolha uma data e hora futuras válidas no fuso horário do Windows.");
                ClockText.Focus();
                return;
            }
            var item = new TaskItem { Id = editing ?? Guid.NewGuid(), Title = title, DueUtc = when.ToUniversalTime(), Priority = SelectedPriority };
            bool wasEditing = editing.HasValue;
            if (!TrySave(() => store.Put(item))) return;
            ResetEditor();
            PendingFilter.IsChecked = true;
            RefreshTasks(wasEditing ? "Alterações salvas." : "Lembrete agendado.");
            TaskTitle.Focus();
            Changed?.Invoke();
        }

        public bool IsEditing => editing.HasValue;

        public void RefreshDatabase()
        {
            if (editing.HasValue) ResetEditor();
            Cards.SelectedItem = null;
            Cards.ItemsSource = null;
            RefreshTasks("Banco de dados atualizado.");
        }

        public void ReportDatabaseError()
        {
            Overview.Text = "Banco de dados indisponível. Confira o caminho em Configurações.";
        }

        internal static string FormatDateHeading(DateTime day)
        {
            string date = day.ToString("dddd, dd 'de' MMMM", Culture);
            return char.ToUpper(date[0], Culture) + date.Substring(1);
        }

        public void RefreshCalendarDate()
        {
            DateTime today = DateTime.Today;
            if (displayedDay == today) return;
            TodayLabel.Text = FormatDateHeading(today);
            displayedDay = today;
        }

        public void RefreshTasks(string message)
        {
            RefreshCalendarDate();
            bool completed = CompletedFilter.IsChecked == true;
            int done, todo;
            System.Collections.Generic.List<Card> filtered;
            try
            {
                var items = store.List(completed);
                done = completed ? items.Count : store.Count(true);
                todo = completed ? store.Count(false) : items.Count;
                filtered = items.Select(item => new Card(item)).ToList();
                if (editing.HasValue && !(completed ? store.IsPending(editing.Value) : items.Any(item => item.Id == editing)))
                    ResetEditor();
            }
            catch (Exception error) when (error is Microsoft.Data.Sqlite.SqliteException or System.IO.IOException or UnauthorizedAccessException)
            {
                ReportDatabaseError();
                if (Cards.Items.Count == 0)
                {
                    EmptyState.Text = "A agenda será exibida quando o banco voltar a responder.";
                    EmptyState.Visibility = Visibility.Visible;
                }
                return;
            }
            Overview.Text = todo + (todo == 1 ? " pendente" : " pendentes") + "  ·  " +
                done + (done == 1 ? " concluído" : " concluídos");
            var selectedId = ((Card)Cards.SelectedItem)?.Item.Id;
            Cards.ItemsSource = filtered;
            Cards.SelectedItem = filtered.FirstOrDefault(card => card.Item.Id == selectedId);
            EmptyState.Text = completed ? "Nenhum lembrete concluído." : "Nenhum lembrete agendado.";
            EmptyState.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (message != null) SetStatus(message);
            UpdateActions();
        }

        private TaskItem SelectedItem => ((Card)Cards.SelectedItem)?.Item;

        private void UpdateActions()
        {
            if (EditButton == null) return;
            EditButton.IsEnabled = DoneButton.IsEnabled = SelectedItem != null && !SelectedItem.CompletedUtc.HasValue;
            DeleteButton.IsEnabled = SelectedItem != null;
        }

        private void EditSelected()
        {
            var item = SelectedItem;
            if (item == null || item.CompletedUtc.HasValue) return;
            editing = item.Id;
            reviewingVoice = false;
            EditorHeading.Text = "Editar lembrete";
            SaveButton.Content = "Salvar alterações";
            CancelButton.Visibility = Visibility.Visible;
            TaskTitle.Text = reviewedTitle = item.Title;
            DateText.Text = item.DueUtc.ToLocalTime().ToString("dd/MM/yyyy", Culture);
            ClockText.Text = item.DueUtc.ToLocalTime().ToString("HH:mm", Culture);
            SetPriority(item.Priority);
            SetStatus("");
            TaskTitle.Focus();
            TaskTitle.SelectAll();
        }

        private void CompleteSelected()
        {
            var item = SelectedItem;
            if (item == null || item.CompletedUtc.HasValue) return;
            if (!TrySave(() => store.Put(item.With(item.Title, item.DueUtc, item.Priority, DateTime.UtcNow)))) return;
            if (editing == item.Id) ResetEditor();
            RefreshTasks("Lembrete concluído.");
            Changed?.Invoke();
        }

        private void DeleteSelected()
        {
            var item = SelectedItem;
            if (item == null || MessageBox.Show(this, "Excluir este lembrete?", "Reminder",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!TrySave(() => store.Remove(item.Id))) return;
            if (editing == item.Id) ResetEditor();
            RefreshTasks("Lembrete excluído.");
            Changed?.Invoke();
        }

        private bool TrySave(Action action)
        {
            try { action(); return true; }
            catch (Exception error)
            {
                MessageBox.Show(this, "Não foi possível salvar a alteração.\n\n" + error.Message,
                    "Reminder", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private sealed class Card
        {
            public Card(TaskItem item) { Item = item; }
            public TaskItem Item { get; }
            public string Title => Item.Title;
            public string DueText => Item.DueUtc.ToLocalTime().ToString("dd/MM/yyyy 'às' HH:mm", Culture);
            public string PriorityText => TaskItem.PriorityText(Item.Priority);
            public bool High => Item.Priority == Priority.High;
            public string State => Item.CompletedUtc.HasValue ? "Concluído" : Item.DueUtc <= DateTime.UtcNow ? "Vencido" : "";
            public string AccessibleText => Title + ", " + DueText + ", prioridade " + PriorityText + " " + State;
        }
    }
}
