using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Reminder
{
    internal partial class GuidePage : UserControl
    {
        private readonly string[] lines;
        public event Action Dismissed;

        public GuidePage()
        {
            InitializeComponent();
            using var reader = new StreamReader(typeof(GuidePage).Assembly.GetManifestResourceStream("Reminder.Guide.txt"));
            lines = reader.ReadToEnd().Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Topics.ItemsSource = Enumerable.Range(0, lines.Length / 3).Select(index => lines[index * 3]).ToArray();
            Reset();
        }

        public void Reset() { Topics.SelectedIndex = 0; }
        public void FocusNavigation() { Topics.Focus(); }

        private void SelectTopic(object sender, SelectionChangedEventArgs e)
        {
            int index = Topics.SelectedIndex;
            if (index < 0) return;
            Counter.Text = "Etapa " + (index + 1) + " de " + Topics.Items.Count;
            Heading.Text = lines[index * 3];
            Instructions.ItemsSource = lines[index * 3 + 1].Split('\t').Select((line, i) => (i + 1) + ".  " + line).ToArray();
            Example.Text = lines[index * 3 + 2];
            Feedback.Text = "";
            CopyButton.Visibility = index < 2 ? Visibility.Visible : Visibility.Collapsed;
            BackButton.IsEnabled = index > 0;
            NextButton.IsEnabled = index + 1 < Topics.Items.Count;
        }

        private void Back(object sender, RoutedEventArgs e) { if (Topics.SelectedIndex > 0) Topics.SelectedIndex--; }
        private void Next(object sender, RoutedEventArgs e) { if (Topics.SelectedIndex + 1 < Topics.Items.Count) Topics.SelectedIndex++; }
        private void Dismiss(object sender, RoutedEventArgs e) => Dismissed?.Invoke();

        private void Copy(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(Example.Text); Feedback.Text = "Exemplo copiado."; }
            catch (ExternalException) { Feedback.Text = "Não foi possível copiar agora. Tente novamente."; }
        }
    }
}
