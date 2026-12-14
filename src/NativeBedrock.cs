using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;

namespace FlenxLauncher
{
    internal sealed class NativeBedrock
    {
        private const string Executable = "Minecraft.Windows.exe";
        private readonly string root;
        private readonly int session;

        internal NativeBedrock(string dataFolder)
        {
            root = Path.Combine(dataFolder, "instances");
            using (Process launcher = Process.GetCurrentProcess())
                session = launcher.SessionId;
        }

        private string InstanceFolder(int number)
        {
            return Path.Combine(root, number.ToString(CultureInfo.InvariantCulture));
        }

        internal Process Find(int number, Installation installation)
        {
            if (installation == null)
                return null;

            string prefix = (number == 1 ? installation.Path : InstanceFolder(number)) + Path.DirectorySeparatorChar;
            Process match = null;
            foreach (Process candidate in Process.GetProcessesByName("Minecraft.Windows"))
            {
                try
                {
                    if (match == null && candidate.SessionId == session && !candidate.HasExited &&
                        candidate.MainModule.FileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        match = candidate;
                        continue;
                    }
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }

                candidate.Dispose();
            }
            return match;
        }

        internal Process StartCopy(int number, Installation installation, string extracted)
        {
            using (var gate = new Mutex(false, "Local\\FlenxLauncher.Bedrock." + number))
            {
                try
                {
                    if (!gate.WaitOne(TimeSpan.FromMinutes(3)))
                        throw new TimeoutException("Outra janela do FlenxLauncher ainda está preparando esta cópia.");
                }
                catch (AbandonedMutexException)
                {
                    // A past build may have stopped before publishing its staged files.
                }

                try
                {
                    Process existing = Find(number, installation);
                    if (existing != null)
                        return existing;

                    string instance = InstanceFolder(number);
                    string game = Prepare(instance, installation, extracted);
                    var start = new ProcessStartInfo(Path.Combine(game, Executable))
                    {
                        WorkingDirectory = game,
                        UseShellExecute = false
                    };
                    start.EnvironmentVariables["APPDATA"] = Directory.CreateDirectory(Path.Combine(instance, "roaming")).FullName;
                    start.EnvironmentVariables["LOCALAPPDATA"] = Directory.CreateDirectory(Path.Combine(instance, "local")).FullName;
                    string temp = Directory.CreateDirectory(Path.Combine(instance, "temp")).FullName;
                    start.EnvironmentVariables["TEMP"] = start.EnvironmentVariables["TMP"] = temp;
                    return Process.Start(start);
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
        }

        private static string Prepare(string instance, Installation installation, string extracted)
        {
            Version version;
            if (!Version.TryParse(installation.Version, out version))
                throw new InvalidDataException("O Windows retornou uma versão do jogo inválida.");

            string destination = Path.Combine(instance, version.ToString());
            if (File.Exists(Path.Combine(destination, Executable)) &&
                File.Exists(Path.Combine(destination, "MicrosoftGame.Config")))
                return destination;

            if (Directory.Exists(destination))
                throw new InvalidDataException("A cópia desta versão está incompleta. Abra a pasta da instância para verificar os arquivos.");

            string source = installation.Path;
            if (!String.IsNullOrEmpty(extracted) &&
                String.Equals(Path.GetFileName(extracted), "Minecraft Bedrock " + installation.Version, StringComparison.OrdinalIgnoreCase) &&
                Matches(source, extracted, Executable) && Matches(source, extracted, "MicrosoftGame.Config"))
                source = extracted;

            string staged = Path.Combine(instance, ".preparando-" + Guid.NewGuid().ToString("N"));
            string robocopy = Path.Combine(Environment.SystemDirectory, "robocopy.exe");
            string args = Quote(source) + " " + Quote(staged) +
                " /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:8 /XJ /NP /NFL /NDL";
            var start = new ProcessStartInfo(robocopy, args) { UseShellExecute = false, CreateNoWindow = true };
            try
            {
                Directory.CreateDirectory(instance);
                using (Process copy = Process.Start(start))
                {
                    copy.WaitForExit();
                    if (copy.ExitCode >= 8 || !File.Exists(Path.Combine(staged, Executable)) ||
                        !File.Exists(Path.Combine(staged, "MicrosoftGame.Config")))
                        throw new IOException("O Windows não conseguiu copiar o pacote do Bedrock. Confira o acesso ao jogo e o espaço em disco.");
                }
                Directory.Move(staged, destination);
                return destination;
            }
            finally
            {
                // Only remove the staging directory created for this attempt.
                if (Directory.Exists(staged))
                {
                    try { Directory.Delete(staged, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static bool Matches(string installed, string extracted, string name)
        {
            try
            {
                using (var hash = SHA256.Create())
                using (FileStream original = File.OpenRead(Path.Combine(installed, name)))
                using (FileStream copy = File.OpenRead(Path.Combine(extracted, name)))
                    return original.Length == copy.Length && hash.ComputeHash(original).SequenceEqual(hash.ComputeHash(copy));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static string Quote(string path)
        {
            return "\"" + path.TrimEnd(Path.DirectorySeparatorChar) + "\"";
        }

        internal static void Focus(Process game)
        {
            IntPtr window = game.MainWindowHandle;
            if (window == IntPtr.Zero)
                return;
            if (IsIconic(window))
                ShowWindowAsync(window, 9);
            SetForegroundWindow(window);
        }

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);
    }
}
