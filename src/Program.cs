using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Reminder
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string instanceName;
            using (var identity = WindowsIdentity.GetCurrent())
                instanceName = @"Local\Reminder." + identity.User.Value;

            using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Show"))
            using (var guideSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Guide"))
            using (var instance = new Mutex(false, instanceName))
            {
                bool postInstall = Array.Exists(args, arg => arg == "--post-install");
                bool ownsInstance;
                try { ownsInstance = instance.WaitOne(0); }
                catch (AbandonedMutexException) { ownsInstance = true; }
                if (!ownsInstance)
                {
                    if (postInstall) guideSignal.Set();
                    else if (!Array.Exists(args, arg => arg == "--background")) showSignal.Set();
                    return;
                }

                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Reminder", "Dados");
                    var store = new TaskStore(folder,
                        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Reminder", "CaminhoBanco", "") as string);
                    using (var app = new ReminderApplication(store, showSignal, guideSignal))
                    {
                        if (postInstall) app.OpenPostInstall();
                        else if (!Array.Exists(args, arg => arg == "--background")) app.Open();
                        Application.Run(app);
                    }
                }
                catch (Exception error)
                {
                    MessageBox.Show("O Reminder não pôde iniciar.\n\n" + error.Message,
                        "Reminder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
