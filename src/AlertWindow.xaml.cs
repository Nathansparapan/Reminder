using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Reminder
{
    internal partial class AlertWindow : Window, System.Windows.Forms.IWin32Window
    {
        private static readonly int[] SnoozeMinutes = { 5, 10, 15, 30, 60 };
        private readonly Action<TaskItem> complete;
        private readonly Action<TaskItem, int> snooze;
        private readonly Action open;
        private bool dismissing;
        public TaskItem Item { get; }
        public IntPtr Handle => new WindowInteropHelper(this).Handle;

        public AlertWindow(TaskItem item, System.Drawing.Icon icon, Action<TaskItem> complete, Action<TaskItem, int> snooze, Action open)
        {
            Item = item;
            this.complete = complete;
            this.snooze = snooze;
            this.open = open;
            InitializeComponent();
            ElementHost.EnableModelessKeyboardInterop(this);
            Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            TaskLabel.Text = item.Title;
            PriorityLabel.Text = "Prioridade " + TaskItem.PriorityText(item.Priority).ToLowerInvariant();
            if (item.Priority == Priority.High) PriorityLabel.SetResourceReference(ForegroundProperty, "Danger");
            DueLabel.Text = "Agendado para " + item.DueUtc.ToLocalTime().ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"));
            SnoozeChoice.ItemsSource = SnoozeMinutes.Select(value => value + " min").ToArray();
            SnoozeChoice.SelectedIndex = 1;
            RefreshAppearance();
            SourceInitialized += delegate { RefreshAppearance(); };
            SizeChanged += delegate { PositionAlert(); };
            Closing += (_, e) => e.Cancel = !dismissing && !Dispatcher.HasShutdownStarted;
        }

        public void RefreshAppearance() => DesktopTheme.Apply(this, Appearance.Dark);

        public void Dismiss()
        {
            dismissing = true;
            Close();
        }

        private void PositionAlert()
        {
            var work = SystemParameters.WorkArea;
            Left = Math.Max(work.Left, work.Right - ActualWidth - 17);
            Top = Math.Max(work.Top, work.Bottom - ActualHeight - 17);
        }

        public void UpdateQueue(int count)
        {
            QueueLabel.Text = "Outros lembretes no horário: " + (count - 1);
            QueueLabel.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SnoozeClick(object sender, RoutedEventArgs e)
        {
            if (SnoozeChoice.SelectedIndex >= 0) snooze(Item, SnoozeMinutes[SnoozeChoice.SelectedIndex]);
        }

        private void OpenClick(object sender, RoutedEventArgs e) => open();
        private void CompleteClick(object sender, RoutedEventArgs e) => complete(Item);
    }
}
