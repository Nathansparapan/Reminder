using System;
using System.Drawing;
using System.Windows.Forms;

namespace Reminder
{
    internal sealed class SettingsWindow : Form
    {
        private readonly ComboBox theme = new ComboBox();
        private readonly CheckBox enabled = new CheckBox();
        private readonly ComboBox modifiers = new ComboBox();
        private readonly ComboBox key = new ComboBox();
        private readonly ComboBox microphones = new ComboBox();
        private readonly Label status = Appearance.Label("", 9, Appearance.Muted);

        public SettingsWindow(ReminderPreferences current, bool available, Icon icon, Func<ReminderPreferences, bool> apply,
            Action previewSound = null, Action<IWin32Window> openDatabase = null)
        {
            Text = "Reminder — Configurações";
            Icon = icon;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 527);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;

            Add(Appearance.Label("Configurações", 19, Appearance.Text, true), 19, 16);
            Add(Appearance.Label("Tema da interface", 11, Appearance.Text, true), 20, 69);
            theme.AccessibleName = "Tema da interface";
            theme.DropDownStyle = ComboBoxStyle.DropDownList;
            theme.Width = 196;
            theme.Items.AddRange(new object[] { "Claro", "Escuro" });
            theme.SelectedIndex = current.DarkTheme ? 1 : 0;
            Add(theme, 22, 101);

            Add(Appearance.Label("Entrada de áudio", 11, Appearance.Text, true), 20, 151);
            microphones.DropDownStyle = ComboBoxStyle.DropDownList;
            microphones.AccessibleName = "Entrada de áudio";
            microphones.Width = 397;
            microphones.DropDownWidth = 475;
            Add(microphones, 22, 183);
            var refresh = Appearance.Button("Atualizar", 97);
            Add(refresh, 440, 179);
            refresh.Click += delegate
            {
                var input = microphones.SelectedItem as AudioInput;
                LoadInputs(input == null ? current.InputId : input.Id, input == null ? current.InputName : input.Name);
            };
            LoadInputs(current.InputId, current.InputName);

            enabled.Text = "Ativar atalho global de voz";
            enabled.AutoSize = true;
            enabled.Checked = current.Enabled;
            Add(enabled, 22, 239);
            modifiers.DropDownStyle = key.DropDownStyle = ComboBoxStyle.DropDownList;
            modifiers.Width = 166;
            key.Width = 84;
            modifiers.AccessibleName = "Modificadores do atalho";
            key.AccessibleName = "Tecla do atalho";
            modifiers.Items.AddRange(ReminderPreferences.ModifierNames);
            foreach (Keys option in ReminderPreferences.ValidKeys) key.Items.Add(option);
            modifiers.SelectedIndex = Array.IndexOf(ReminderPreferences.ModifierValues, current.Modifiers);
            key.SelectedItem = current.Key;
            modifiers.Enabled = key.Enabled = enabled.Checked;
            enabled.CheckedChanged += delegate { modifiers.Enabled = key.Enabled = enabled.Checked; };
            Add(modifiers, 22, 274);
            Add(key, 202, 274);
            Add(Appearance.Label("Pressione uma vez para gravar e outra para revisar na agenda.", 9,
                Appearance.Muted), 20, 313);

            var alertSound = new CheckBox { Text = "Ativar som do alerta", AutoSize = true, Checked = current.SoundEnabled };
            Add(alertSound, 22, 363);
            var listen = Appearance.Button("Ouvir alerta", 120);
            listen.Enabled = previewSound != null;
            listen.Click += delegate { if (previewSound != null) previewSound(); };
            Add(listen, 417, 355);

            status.AutoSize = false;
            status.Size = new Size(497, 47);
            if (current.Enabled && !available) status.Text = "O atalho atual está em uso. Escolha outra combinação.";
            Add(status, 20, 411);
            var save = Appearance.Button("Salvar configurações", 179, true);
            var cancel = Appearance.Button("Cancelar", 96);
            var database = Appearance.Button("Banco de dados…", 156);
            database.Enabled = openDatabase != null;
            database.Click += delegate { openDatabase?.Invoke(this); };
            Add(database, 20, 473);
            Add(save, 358, 473);
            Add(cancel, 250, 473);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = save;
            save.Click += delegate
            {
                var input = (AudioInput)microphones.SelectedItem;
                var next = new ReminderPreferences
                {
                    Enabled = enabled.Checked, Key = (Keys)key.SelectedItem,
                    Modifiers = ReminderPreferences.ModifierValues[modifiers.SelectedIndex],
                    InputId = input.Id, InputName = input.Name,
                    DarkTheme = theme.SelectedIndex == 1,
                    SoundEnabled = alertSound.Checked
                };
                try
                {
                    if (apply(next)) DialogResult = DialogResult.OK;
                    else status.Text = "Essa combinação está em uso. Escolha outro atalho.";
                }
                catch (Exception error) { status.Text = "Não foi possível salvar. " + error.Message; }
            };
            Appearance.Apply(this);
        }

        private void LoadInputs(string selectedId, string selectedName)
        {
            var inputs = AudioRecording.Inputs();
            var selected = inputs.Find(input => input.Id == selectedId);
            if (selected == null)
            {
                string name = selectedName.Replace(" — indisponível", "");
                selected = new AudioInput(0, selectedId, name + " — indisponível");
                inputs.Add(selected);
            }
            microphones.Items.Clear();
            microphones.Items.AddRange(inputs.ToArray());
            microphones.SelectedItem = selected;
        }

        private void Add(Control control, int x, int y)
        {
            control.Location = new Point(x, y);
            Controls.Add(control);
        }
    }
}
