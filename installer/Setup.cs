using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class Setup : Form
{
    private readonly Button install = new Button();
    private readonly ProgressBar progress = new ProgressBar();
    private readonly Label status = new Label();
    private readonly TextBox destination = new TextBox();
    private readonly CheckBox shortcut = new CheckBox();
    private string installed;

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        if (args.Length == 2 && args[0] == "--verify-install")
        {
            try { Extract(args[1], new Progress<int>()); return 0; }
            catch (Exception error) { File.WriteAllText(args[1] + ".error.txt", error.ToString()); return 1; }
        }
        if (args.Length == 2 && args[0] == "--verify-package")
        {
            try
            {
                using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
                {
                    string[] required = { "FlenxLauncher.exe", "Game/Minecraft.Windows.exe", "Game/MicrosoftGame.Config" };
                    foreach (string name in required)
                        if (zip.GetEntry(name) == null) throw new InvalidDataException("Arquivo ausente: " + name);
                    long bytes = 0;
                    foreach (var entry in zip.Entries)
                    using (var stream = entry.Open())
                    {
                        byte[] buffer = new byte[1048576];
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) bytes += read;
                    }
                    File.WriteAllText(args[1], zip.Entries.Count + " arquivos verificados. " + bytes + " bytes descomprimidos.");
                }
                return 0;
            }
            catch (Exception error) { File.WriteAllText(args[1], error.ToString()); return 1; }
        }
        Application.Run(new Setup());
        return 0;
    }

    internal Setup()
    {
        Text = "Instalar FlenxLauncher";
        ClientSize = new Size(660, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(20, 19, 22);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI", 10);
        var brand = new Label { Text = "FLENX", Font = new Font("Segoe UI", 28, FontStyle.Bold), ForeColor = Color.FromArgb(255, 186, 120), AutoSize = true, Location = new Point(30, 22) };
        var title = new Label { Text = "Launcher + Minecraft Bedrock 1.26.7003.0", AutoSize = true, Location = new Point(32, 88) };
        var note = new Label { Text = "Os arquivos do jogo estão incluídos. A conexão usa sua conta Microsoft.\nXbox, Gaming Services e a licença precisam estar disponíveis no Windows.", Location = new Point(32, 125), Size = new Size(590, 56) };
        var pathLabel = new Label { Text = "Pasta de instalação", AutoSize = true, Location = new Point(32, 194) };
        destination.SetBounds(32, 219, 590, 29);
        destination.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FlenxLauncher");
        shortcut.Text = "Criar atalho na área de trabalho";
        shortcut.Checked = true;
        shortcut.SetBounds(32, 260, 500, 25);
        progress.SetBounds(32, 300, 590, 12);
        status.SetBounds(32, 325, 590, 42);
        status.Text = "O instalador cria uma pasta própria para esta versão.";
        install.Text = "Instalar";
        install.SetBounds(451, 378, 171, 40);
        install.BackColor = Color.FromArgb(255, 186, 120);
        install.ForeColor = Color.FromArgb(30, 20, 12);
        install.FlatStyle = FlatStyle.Flat;
        install.Click += async delegate
        {
            if (installed != null) { Process.Start(new ProcessStartInfo(Path.Combine(installed, "FlenxLauncher.exe")) { UseShellExecute = true }); Close(); return; }
            await Install();
        };
        Controls.AddRange(new Control[] { brand, title, note, pathLabel, destination, shortcut, progress, status, install });
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (!install.Enabled) e.Cancel = true;
        };
    }

    private async Task Install()
    {
        string stage = null;
        install.Enabled = destination.Enabled = shortcut.Enabled = false;
        try
        {
            string parent = Path.GetFullPath(destination.Text.Trim());
            Directory.CreateDirectory(parent);
            stage = Path.Combine(parent, ".install-" + Guid.NewGuid().ToString("N"));
            string version = Path.Combine(parent, "1.0-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            var report = new Progress<int>(percent => { progress.Value = percent; status.Text = "Instalando os arquivos… " + percent + "%"; });
            string stagedRoot = stage;
            await Task.Run(() => Extract(stagedRoot, report));
            Directory.Move(stage, version);
            stage = null;
            installed = version;
            if (shortcut.Checked)
                CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FlenxLauncher.lnk"), version);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            CreateShortcut(Path.Combine(programs, "FlenxLauncher.lnk"), version);
            status.Text = "Instalação concluída. Desempenho → Aplicar preset leve ajusta os gráficos após a primeira abertura do jogo.";
            install.Text = "Abrir launcher";
        }
        catch (Exception error)
        {
            status.Text = installed == null ? "Falha na instalação. " + error.GetBaseException().Message :
                "Arquivos instalados em " + installed + ". Falha ao criar atalho.";
        }
        finally
        {
            if (stage != null && Directory.Exists(stage))
            {
                try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            install.Enabled = true;
            destination.Enabled = shortcut.Enabled = installed == null;
        }
    }

    private static void Extract(string stage, IProgress<int> report)
    {
        Directory.CreateDirectory(stage);
        string root = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
        using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
        using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
        {
            long total = 0, done = 0;
            foreach (var entry in zip.Entries) total += entry.Length;
            int previous = -1;
            foreach (var entry in zip.Entries)
            {
                string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Caminho inválido.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var input = entry.Open())
                using (var output = File.Create(target))
                {
                    byte[] buffer = new byte[1048576];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, count);
                        done += count;
                        int percent = (int)(done * 100 / total);
                        if (percent != previous) { report.Report(percent); previous = percent; }
                    }
                }
            }
        }
    }

    private static void CreateShortcut(string path, string folder)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(type);
        dynamic link = shell.CreateShortcut(path);
        try
        {
            link.TargetPath = Path.Combine(folder, "FlenxLauncher.exe");
            link.WorkingDirectory = folder;
            link.Description = "FlenxLauncher";
            link.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }
}
