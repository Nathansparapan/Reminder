using System;
using System.Drawing;
using System.Windows.Forms;

namespace Reminder
{
    internal sealed class DatabaseWindow : Form
    {
        public DatabaseWindow(TaskStore store, Icon icon, Func<string, IWin32Window, bool> select)
        {
            Text = "Reminder — Banco de dados";
            Icon = icon;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 315);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;

            Add(Appearance.Label("Banco de dados SQLite", 18, Appearance.Text, true), 20, 15);
            Add(Appearance.Label("Caminho do arquivo", 11, Appearance.Text, true), 20, 66);
            var path = new TextBox { Text = store.DatabasePath, Width = 478, AccessibleName = "Caminho do banco de dados SQLite" };
            Add(path, 20, 94);

            var browse = Appearance.Button("Procurar…", 108);
            Add(browse, 512, 86);
            browse.Click += delegate
            {
                using var dialog = new OpenFileDialog
                {
                    Title = "Selecione um banco existente do Reminder",
                    Filter = "Banco SQLite (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|Todos os arquivos (*.*)|*.*",
                    CheckFileExists = true
                };
                if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.FileName;
            };

            var local = Appearance.Button("Usar caminho padrão", 166);
            Add(local, 20, 129);
            local.Click += delegate { path.Text = store.DefaultPath; };

            var help = Appearance.Label(
                @"Para mover, encerre o Reminder, copie o banco e selecione o arquivo por aqui." + Environment.NewLine +
                @"Na rede use um caminho como \\servidor\pasta\lembretes.db e acesse o arquivo por uma única instância.",
                9, Appearance.Muted);
            help.AutoSize = false;
            help.Size = new Size(600, 54);
            Add(help, 20, 180);

            var status = Appearance.Label("", 9, Appearance.Danger);
            status.AutoSize = false;
            status.Size = new Size(350, 43);
            Add(status, 20, 262);

            var save = Appearance.Button("Salvar caminho", 122, true);
            var cancel = Appearance.Button("Cancelar", 95);
            Add(save, 498, 255);
            Add(cancel, 390, 255);
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save;
            CancelButton = cancel;
            save.Click += delegate
            {
                status.Text = "";
                try
                {
                    if (select(path.Text, this)) DialogResult = DialogResult.OK;
                }
                catch (Exception error)
                {
                    status.Text = "Caminho não alterado. " + error.Message;
                }
            };
            Appearance.Apply(this);
            status.ForeColor = Appearance.Danger;
        }

        private void Add(Control control, int x, int y)
        {
            control.Location = new Point(x, y);
            Controls.Add(control);
        }
    }
}

