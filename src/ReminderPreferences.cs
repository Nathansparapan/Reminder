using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Reminder
{
    internal sealed class ReminderPreferences
    {
        private const string KeyPath = @"Software\Reminder\Voz";
        public static readonly string[] ModifierNames = { "Ctrl + Shift", "Ctrl + Alt", "Alt + Shift", "Ctrl + Alt + Shift" };
        public static readonly uint[] ModifierValues = { 6, 3, 5, 7 };
        public static readonly List<Keys> ValidKeys = GetKeys();
        public uint Modifiers = 6;
        public Keys Key = Keys.F9;
        public bool Enabled = true;
        public string InputId = "";
        public string InputName = "";
        public bool DarkTheme;
        public bool SoundEnabled = true;

        public string ShortcutText
        {
            get { return ModifierNames[Array.IndexOf(ModifierValues, Modifiers)] + " + " + Key; }
        }

        public static ReminderPreferences Load()
        {
            var value = new ReminderPreferences();
            using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
            {
                var values = key == null ? null : key.GetValue("Preferencias") as string[];
                if (values == null || values.Length < 5) return value;
                value.Enabled = values[0] == "1";
                uint modifiers;
                Keys hotkey;
                if (uint.TryParse(values[1], out modifiers) && Array.IndexOf(ModifierValues, modifiers) >= 0 &&
                    Enum.TryParse(values[2], out hotkey) && ValidKeys.Contains(hotkey))
                {
                    value.Modifiers = modifiers;
                    value.Key = hotkey;
                }
                value.InputId = values[3] == "-" ? "" : values[3];
                value.InputName = values[4];
                value.DarkTheme = values.Length >= 6 && values[5] == "escuro";
                value.SoundEnabled = values.Length < 7 || values[6] != "silencio";
                return value;
            }
        }

        public void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                string[] values = { Enabled ? "1" : "0", Modifiers.ToString(CultureInfo.InvariantCulture),
                    Key.ToString(), string.IsNullOrEmpty(InputId) ? "-" : InputId,
                    string.IsNullOrEmpty(InputName) ? "Microfone padrão do Windows" : InputName,
                    DarkTheme ? "escuro" : "claro",
                    SoundEnabled ? "som" : "silencio" };
                key.SetValue("Preferencias", values, RegistryValueKind.MultiString);
            }
        }

        private static List<Keys> GetKeys()
        {
            var keys = new List<Keys>();
            for (int i = (int)Keys.A; i <= (int)Keys.Z; i++) keys.Add((Keys)i);
            for (int i = (int)Keys.F1; i <= (int)Keys.F11; i++) keys.Add((Keys)i);
            return keys;
        }
    }

    internal sealed class VoiceShortcut : NativeWindow, IDisposable
    {
        private readonly Action pressed;
        private int registered;
        private uint modifiers;
        private Keys key;

        public VoiceShortcut(Action pressed)
        {
            this.pressed = pressed;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
        }

        public bool Apply(ReminderPreferences value, Action persist)
        {
            if (value.Enabled && registered != 0 && value.Modifiers == modifiers && value.Key == key)
            {
                persist();
                return true;
            }

            int next = value.Enabled ? (registered == 1 ? 2 : 1) : 0;
            if (next != 0 && !RegisterHotKey(Handle, next, value.Modifiers | 0x4000, (uint)value.Key))
                return false;

            try { persist(); }
            catch
            {
                if (next != 0) UnregisterHotKey(Handle, next);
                throw;
            }
            if (registered != 0) UnregisterHotKey(Handle, registered);
            registered = next;
            modifiers = value.Modifiers;
            key = value.Key;
            return true;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312 && registered != 0 && message.WParam.ToInt32() == registered) pressed();
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (registered != 0) UnregisterHotKey(Handle, registered);
            registered = 0;
            DestroyHandle();
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
