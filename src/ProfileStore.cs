using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FlenxLauncher
{
    internal sealed class ProfileState
    {
        internal readonly List<string> Names = new List<string>();
        internal string Selected;
    }

    internal sealed class ProfileStore
    {
        private const string SharedDirectory = "FlenxLauncher-Perfis";
        private readonly string events;
        private readonly string config;
        private readonly string sessionProfile;

        internal ProfileStore(string localPath)
        {
            events = Path.Combine(localPath, "profiles");
            config = Path.Combine(localPath, "sync-folder.txt");
            sessionProfile = Path.Combine(localPath, "session-profile.txt");
        }

        internal string ReadSessionProfile(int instance = 1)
        {
            string path = SessionProfilePath(instance);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : String.Empty;
        }

        internal string SetSessionProfile(string gamertag, int instance = 1)
        {
            string name = ValidateName(gamertag);
            WriteAtomic(SessionProfilePath(instance), name, true);
            return name;
        }

        private string SessionProfilePath(int instance)
        {
            if (instance == 1)
                return sessionProfile;

            return Path.Combine(Path.GetDirectoryName(sessionProfile), "instance-" + instance + "-profile.txt");
        }

        internal string ReadFolder()
        {
            return File.Exists(config) ? File.ReadAllText(config, Encoding.UTF8).Trim() : String.Empty;
        }

        internal void SetFolder(string folder)
        {
            WriteAtomic(config, folder, true);
        }

        internal ProfileState Read()
        {
            var state = new ProfileState();
            foreach (string path in EventFiles(events))
            {
                string[] fields = ReadEvent(path).Split('\n');
                string operation = fields[0];
                string name = fields[1];
                string existing = Find(state, name);
                if (operation == "add" && existing == null)
                {
                    state.Names.Add(name);
                    if (state.Names.Count == 1 && state.Selected == null)
                        state.Selected = name;
                }
                else if (operation == "select" && existing != null)
                {
                    state.Selected = existing;
                }
                else if (operation == "remove" && existing != null)
                {
                    state.Names.Remove(existing);
                    if (state.Selected == existing)
                        state.Selected = null;
                }
            }
            state.Names.Sort(StringComparer.OrdinalIgnoreCase);
            return state;
        }

        internal void Change(string operation, string candidate)
        {
            string name = ValidateName(candidate);
            ProfileState state = Read();
            string current = Find(state, name);
            if (operation == "add" && current != null)
                throw new InvalidOperationException("Este gamertag já está salvo.");
            if (operation != "add" && current == null)
                throw new InvalidOperationException("Este perfil já foi removido.");

            string[] files = EventFiles(events);
            long time = DateTime.UtcNow.Ticks;
            if (files.Length > 0)
            {
                string last = Path.GetFileName(files[files.Length - 1]);
                long previous = Int64.Parse(last.Substring(0, 19), CultureInfo.InvariantCulture);
                time = Math.Max(time, previous + 1);
            }
            string file = time.ToString("D19", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".event";
            WriteAtomic(Path.Combine(events, file), operation + "\n" + (current ?? name), false);
        }

        internal void Sync(string folder)
        {
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("A pasta compartilhada não está disponível.");

            string remote = Path.Combine(folder, SharedDirectory);
            CopyEvents(remote, events);
            CopyEvents(events, remote);
        }

        private static void CopyEvents(string source, string destination)
        {
            foreach (string path in EventFiles(source))
            {
                string target = Path.Combine(destination, Path.GetFileName(path));
                if (!File.Exists(target))
                    WriteAtomic(target, ReadEvent(path), false);
            }
        }

        private static string[] EventFiles(string folder)
        {
            if (!Directory.Exists(folder))
                return new string[0];

            return Directory.GetFiles(folder, "*.event")
                .Where(path => IsEventName(Path.GetFileNameWithoutExtension(path)))
                .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                .ToArray();
        }

        private static bool IsEventName(string file)
        {
            long time;
            Guid id;
            return file.Length == 52 && file[19] == '-' &&
                Int64.TryParse(file.Substring(0, 19), NumberStyles.None, CultureInfo.InvariantCulture, out time) &&
                time > 0 && time <= DateTime.MaxValue.Ticks && Guid.TryParseExact(file.Substring(20), "N", out id);
        }

        private static string ReadEvent(string path)
        {
            if (new FileInfo(path).Length > 512)
                throw new InvalidDataException("Arquivo de perfil inválido: " + Path.GetFileName(path));

            string content = File.ReadAllText(path, Encoding.UTF8);
            string[] fields = content.Split('\n');
            if (fields.Length != 2 || (fields[0] != "add" && fields[0] != "select" && fields[0] != "remove") ||
                ValidateName(fields[1]) != fields[1])
                throw new InvalidDataException("Arquivo de perfil inválido: " + Path.GetFileName(path));

            return content;
        }

        private static string Find(ProfileState state, string name)
        {
            return state.Names.Find(item => String.Equals(item, name, StringComparison.OrdinalIgnoreCase));
        }

        private static string ValidateName(string candidate)
        {
            string name = candidate.Trim().Normalize(NormalizationForm.FormC);
            if (name.Length == 0 || name.Length > 32 || name.Any(Char.IsControl) || name.Contains("@"))
                throw new InvalidOperationException("Digite um gamertag Xbox válido, sem usar o e-mail da conta.");

            return name;
        }

        private static void WriteAtomic(string path, string content, bool replace)
        {
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                try
                {
                    File.Move(temp, path);
                }
                catch (IOException)
                {
                    if (!File.Exists(path))
                        throw;
                    if (replace)
                        File.Replace(temp, path, null);
                }
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
