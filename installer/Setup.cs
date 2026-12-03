using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Forms;

[assembly: AssemblyTitle("Instalador do Reminder")]
[assembly: AssemblyProduct("Reminder")]

namespace ReminderInstaller
{
    internal static class Setup
    {
        private const string Product = "Reminder";
        private const string PackageName = "Reminder.msi";
        private const int Cancelled = 1602;
        private const int RebootRequired = 3010;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    string user = identity.User.Value;
                    bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                    if (args.Length == 2 && args[0] == "--account")
                    {
                        if (!elevated || user != args[1])
                        {
                            MessageBox.Show("A instalação é feita para a sua conta. Confirme a solicitação do Windows com a mesma conta que abriu o instalador.",
                                Product, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return 1603;
                        }
                        return Install();
                    }
                    if (args.Length != 0) return 87;
                    if (elevated)
                    {
                        int resultElevated = Install();
                        if (resultElevated == 0) ShowLaunchInstructions();
                        return resultElevated;
                    }

                    int result = RunElevated(user);
                    if (result == 0)
                    {
                        string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Programs", "Reminder", "Reminder.exe");
                        try { Process.Start(app, "--post-install"); }
                        catch (Win32Exception)
                        {
                            ShowLaunchInstructions();
                        }
                    }
                    return result;
                }
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode == 1223) return Cancelled;
                ShowFailure(error.Message);
                return 1603;
            }
            catch (Exception error)
            {
                ShowFailure(error.Message);
                return 1603;
            }
        }

        private static int RunElevated(string user)
        {
            var request = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = "--account " + user,
                Verb = "runas",
                UseShellExecute = true
            };
            using (var process = Process.Start(request))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static void ShowLaunchInstructions()
        {
            MessageBox.Show("O Reminder foi instalado. Abra-o pelo menu Iniciar para acessar o guia Como usar.",
                Product, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static int Install()
        {
            var directory = CreateStagingDirectory();
            string package = Path.Combine(directory.FullName, PackageName);
            string log = Path.Combine(directory.FullName, "instalacao.log");
            int result = 1603;
            try
            {
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(PackageName))
                {
                    if (resource == null) throw new InvalidDataException("O pacote MSI está ausente.");
                    using (var output = new FileStream(package, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        resource.CopyTo(output);
                }

                var request = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                    Arguments = "/i \"" + package + "\" /passive /norestart /L*v \"" + log + "\"",
                    WorkingDirectory = directory.FullName,
                    UseShellExecute = false
                };
                using (var process = Process.Start(request))
                {
                    process.WaitForExit();
                    result = process.ExitCode;
                }

                if (result == RebootRequired)
                    MessageBox.Show("O Reminder foi instalado. Reinicie o computador para concluir a atualização.",
                        Product, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (result != 0 && result != Cancelled)
                    ShowFailure("O Windows Installer retornou o código " + result + ".\n\nLog: " + log);
                return result;
            }
            finally
            {
                TryDelete(package);
                if (result == 0 || result == Cancelled || result == RebootRequired) TryDelete(log);
                try { directory.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static DirectoryInfo CreateStagingDirectory()
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);
            security.SetOwner(admins);
            AddAccess(security, admins, FileSystemRights.FullControl);
            AddAccess(security, system, FileSystemRights.FullControl);
            AddAccess(security, users, FileSystemRights.ReadAndExecute);
            return Directory.CreateDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Reminder-Instalacao-" + Guid.NewGuid().ToString("N")), security);
        }

        private static void AddAccess(DirectorySecurity security, SecurityIdentifier user, FileSystemRights rights)
        {
            security.AddAccessRule(new FileSystemAccessRule(user, rights, InheritanceFlags.ContainerInherit |
                InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void ShowFailure(string details)
        {
            MessageBox.Show("Não foi possível instalar o Reminder.\n\n" + details,
                Product, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
