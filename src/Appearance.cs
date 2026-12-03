using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Reminder
{
    internal static class Appearance
    {
        public static bool Dark { get; set; }
        public static Color Text { get { return Dark ? Color.FromArgb(237, 242, 250) : Color.FromArgb(22, 32, 51); } }
        public static Color Muted { get { return Dark ? Color.FromArgb(168, 183, 207) : Color.FromArgb(79, 95, 119); } }
        public static Color Canvas { get { return Dark ? Color.FromArgb(18, 24, 25) : Color.FromArgb(246, 248, 245); } }
        public static Color Surface { get { return Dark ? Color.FromArgb(28, 37, 37) : Color.White; } }
        public static Color Subtle { get { return Dark ? Color.FromArgb(36, 56, 54) : Color.FromArgb(229, 241, 235); } }
        public static Color Accent { get { return Dark ? Color.FromArgb(22, 113, 99) : Color.FromArgb(14, 104, 88); } }
        public static Color AccentText { get { return Dark ? Color.FromArgb(155, 231, 212) : Color.FromArgb(14, 103, 87); } }
        public static Color Line { get { return Dark ? Color.FromArgb(65, 82, 78) : Color.FromArgb(211, 224, 218); } }
        public static Color Danger { get { return Dark ? Color.FromArgb(255, 156, 166) : Color.FromArgb(170, 34, 61); } }
        public static Color Success { get { return Dark ? Color.FromArgb(118, 223, 188) : Color.FromArgb(15, 111, 80); } }

        public static Label Label(string text, float size, Color color, bool bold = false)
        {
            return new Label
            {
                Text = text, AutoSize = true, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color, Tag = color == Muted ? "muted" : color == AccentText ? "accent" : null
            };
        }

        public static Button Button(string text, int width, bool primary = false)
        {
            return new ReminderButton
            {
                Text = text, Width = width, Height = 38, Tag = primary, FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 8, 0), Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
        }

        public static void Apply(Control control)
        {
            if (control is Form)
            {
                control.BackColor = Canvas;
                var form = (Form)control;
                if (form.IsHandleCreated) SetTitleBar(form);
                else form.HandleCreated += delegate { SetTitleBar(form); };
            }
            else if (control is DateTimePicker)
            {
                var picker = (DateTimePicker)control;
                picker.CalendarForeColor = Text;
                picker.CalendarMonthBackground = Surface;
                SetWindowTheme(picker.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
            }
            else if (control is ComboBox)
            {
                var combo = (ComboBox)control;
                combo.BackColor = Surface;
                if (combo.DrawMode == DrawMode.Normal)
                {
                    combo.DrawMode = DrawMode.OwnerDrawFixed;
                    combo.FlatStyle = FlatStyle.Flat;
                    combo.DrawItem += DrawChoice;
                }
                combo.ItemHeight = Math.Max(20, combo.Font.Height + 4);
            }
            else if (control is TextBox || control is CheckBox)
                control.BackColor = control is CheckBox ? Canvas : Surface;

            if (control is Label)
            {
                var tone = control.Tag as string;
                control.ForeColor = tone == "muted" ? Muted : tone == "accent" ? AccentText : Text;
                control.BackColor = Canvas;
            }
            else if (!(control is Button))
                control.ForeColor = Text;

            foreach (Control child in control.Controls) Apply(child);
            control.Invalidate();
        }

        private static void SetTitleBar(Form form)
        {
            int value = Dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int));
        }

        private static void DrawChoice(object sender, DrawItemEventArgs e)
        {
            var combo = (ComboBox)sender;
            int index = e.Index >= 0 ? e.Index : combo.SelectedIndex;
            bool highlighted = (e.State & DrawItemState.Selected) != 0 &&
                (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var fill = new SolidBrush(highlighted ? Subtle : Surface))
                e.Graphics.FillRectangle(fill, e.Bounds);
            if (index >= 0 && index < combo.Items.Count)
            {
                var bounds = new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 7, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[index]), combo.Font, bounds,
                    combo.Enabled ? Text : Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            e.DrawFocusRectangle();
        }

        internal static GraphicsPath Rounded(Rectangle rectangle, int radius)
        {
            int span = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(rectangle.Left, rectangle.Top, span, span, 180, 90);
            path.AddArc(rectangle.Right - span, rectangle.Top, span, span, 270, 90);
            path.AddArc(rectangle.Right - span, rectangle.Bottom - span, span, span, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - span, span, span, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr window, string appName, string idList);

        private sealed class ReminderButton : Button
        {
            private bool hovered;
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Canvas);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                bool primary = Enabled && Tag is bool && (bool)Tag;
                Color fill = primary ? Accent : hovered && Enabled ? Subtle : Surface;
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Rounded(bounds, 8))
                using (var brush = new SolidBrush(fill))
                using (var outline = new Pen(Focused ? AccentText : primary ? Accent : Line, Focused ? 2 : 1))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(outline, path);
                }
                var foreground = primary ? Color.White : Enabled ? Appearance.Text : Muted;
                TextRenderer.DrawText(e.Graphics, this.Text, Font, ClientRectangle, foreground,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
