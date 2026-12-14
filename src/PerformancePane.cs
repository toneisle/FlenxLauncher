using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

namespace FlenxLauncher
{
    internal sealed partial class LauncherWindow
    {
        private void SetupPerformance()
        {
            Bind("ApplyPerformance", delegate { SetPerformance(false); });
            Bind("RestorePerformance", delegate { SetPerformance(true); });
        }

        private void SetPerformance(bool restore)
        {
            try
            {
                if (Process.GetProcessesByName("Minecraft.Windows").Length > 0)
                    throw new InvalidOperationException("Feche as janelas do Bedrock antes de alterar os gráficos.");
                var targets = new List<string>();
                string modern = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minecraft Bedrock", "Users");
                if (Directory.Exists(modern))
                    targets.AddRange(Directory.GetDirectories(modern).Select(p => Path.Combine(p, "games", "com.mojang", "minecraftpe", "options.txt")));
                targets.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Packages", Installation.Family, "LocalState", "games", "com.mojang", "minecraftpe", "options.txt"));
                int changed = 0;
                var settings = new Dictionary<string, string>
                {
                    {"gfx_fancyskies", "0"}, {"gfx_toggleclouds", "0"}, {"gfx_smoothlighting", "0"},
                    {"gfx_transparentleaves", "0"}, {"gfx_bubble_particles", "0"}
                };
                foreach (string file in targets.Where(File.Exists))
                {
                    string backup = file + ".flenx-backup";
                    if (restore)
                    {
                        if (!File.Exists(backup)) continue;
                        File.Copy(backup, file, true);
                        changed++;
                        continue;
                    }
                    if (!File.Exists(backup)) File.Copy(file, backup);
                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        int colon = lines[i].IndexOf(':');
                        if (colon < 0) continue;
                        string key = lines[i].Substring(0, colon);
                        string replacement;
                        if (settings.TryGetValue(key, out replacement)) lines[i] = key + ":" + replacement;
                        int distance;
                        if (key == "gfx_viewdistance" && Int32.TryParse(lines[i].Substring(colon + 1), out distance))
                            lines[i] = key + ":" + Math.Min(distance, 128);
                    }
                    string staged = file + ".flenx-tmp";
                    File.WriteAllLines(staged, lines, new UTF8Encoding(false));
                    File.Replace(staged, file, null);
                    changed++;
                }
                feedback.Text = changed == 0 ? "Abra o Bedrock uma vez para criar as configurações locais." :
                    (restore ? "Configurações originais restauradas em " : "Preset leve aplicado em ") + changed + " perfil(is).";
            }
            catch (Exception error) { feedback.Text = error.GetBaseException().Message; }
        }
    }
}
