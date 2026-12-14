using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FlenxLauncher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--capture" || args[0] == "--verify"))
            {
                return RunCheck(args);
            }

            try
            {
                var app = new Application();
                return app.Run(new LauncherWindow(openStoreAfterSetup: args.Length == 1 && args[0] == "--setup").View);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.GetBaseException().Message, "FlenxLauncher", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        private static int RunCheck(string[] args)
        {
            if (args.Length < 2)
                return 2;

            var app = new Application();
            LauncherWindow launcher;
            try
            {
                string isolatedProfiles = args[0] == "--capture" && args.Length > 6 ? args[6] : null;
                launcher = new LauncherWindow(isolatedProfiles);
            }
            catch (Exception error)
            {
                File.WriteAllText(args[1] + ".erro.txt", error.ToString());
                return 1;
            }

            launcher.View.ContentRendered += async delegate
            {
                try
                {
                    await launcher.InitialScan;
                    await launcher.InitialProfiles;
                    if (args[0] == "--verify")
                    {
                        File.WriteAllText(args[1], launcher.Verify(args.Length > 2 ? args[2] : null));
                    }
                    else
                    {
                        string page = args.Length > 2 ? args[2] : "play";
                        int width = args.Length > 3 ? int.Parse(args[3]) : 1240;
                        int height = args.Length > 4 ? int.Parse(args[4]) : 770;
                        int dpi = args.Length > 5 ? int.Parse(args[5]) : 96;
                        launcher.ShowPage(page);
                        await launcher.Capture(args[1], width, height, dpi);
                    }
                    app.Shutdown(0);
                }
                catch (Exception error)
                {
                    File.WriteAllText(args[1] + ".erro.txt", error.ToString());
                    app.Shutdown(1);
                }
            };
            return app.Run(launcher.View);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private readonly Button playNav;
        private readonly Button accountNav;
        private readonly Button filesNav;
        private readonly Button instancesNav;
        private readonly Button refresh;
        private readonly Button launch;
        private readonly Button accountLaunch;
        private readonly Button xbox;
        private readonly Button install;
        private readonly Button extract;
        private readonly Button data;
        private readonly Button getBedrock;
        private readonly TextBlock feedback;
        private Installation current;
        private string extractPath;
        private string dataPath;
        private uint lastActivationPid;
        private Exception scanError;

        internal Window View { get; private set; }
        internal Task InitialScan { get; private set; }

        internal LauncherWindow(string profilePath = null, bool openStoreAfterSetup = false)
        {
            using (Stream markup = Resource("MainWindow.xaml"))
                View = (Window)XamlReader.Load(markup);

            var background = (ImageBrush)View.FindName("HeroArt");
            using (Stream image = Resource("assets.hero.png"))
            {
                var art = new BitmapImage();
                art.BeginInit();
                art.CacheOption = BitmapCacheOption.OnLoad;
                art.StreamSource = image;
                art.EndInit();
                art.Freeze();
                background.ImageSource = art;
            }

            playNav = Bind("NavPlay", delegate { ShowPage("play"); });
            accountNav = Bind("NavAccount", delegate { ShowPage("account"); });
            filesNav = Bind("NavFiles", delegate { ShowPage("files"); });
            instancesNav = Bind("NavInstances", delegate { ShowPage("instances"); });
            Bind("HeroAccount", delegate { ShowPage("account"); });
            Bind("HeroPerformance", delegate
            {
                ShowPage("files");
                View.Dispatcher.BeginInvoke(new Action(() => Control<Border>("PerformanceCard").BringIntoView()), DispatcherPriority.Loaded);
            });
            Bind("CardAccount", delegate { ShowPage("account"); });
            Bind("CardFiles", delegate { ShowPage("files"); });

            launch = Bind("LaunchButton", OpenBedrock);
            getBedrock = Control<Button>("GetBedrock");
            getBedrock.Click += async delegate { await InstallOfficialBedrock(); };
            accountLaunch = Bind("AccountLaunch", OpenBedrock);
            xbox = Bind("OpenXboxButton", OpenXbox);
            install = Bind("OpenInstall", delegate { OpenFolder(current == null ? null : current.Path); });
            extract = Bind("OpenExtract", delegate { OpenFolder(extractPath); });
            data = Bind("OpenData", delegate { OpenFolder(dataPath); });
            refresh = Control<Button>("RefreshButton");
            refresh.Click += async delegate { await Scan(); };
            Control<Button>("CheckBedrock").Click += async delegate { await Scan(); };
            SetupPerformance();
            feedback = Control<TextBlock>("Feedback");
            SetupInstances(profilePath);
            ShowPage("play");
            InitialScan = View.Dispatcher.InvokeAsync(new Func<Task>(Scan), DispatcherPriority.Loaded).Task.Unwrap();
            SetupProfiles(profilePath);
            if (openStoreAfterSetup)
            {
                View.ContentRendered += async delegate
                {
                    await InitialScan;
                    if (current == null && scanError == null)
                        await InstallOfficialBedrock();
                };
            }
        }

        private static Stream Resource(string name)
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (stream == null)
                throw new InvalidOperationException("Recurso ausente: " + name);

            return stream;
        }

        private T Control<T>(string name) where T : FrameworkElement
        {
            return (T)View.FindName(name);
        }

        private Button Bind(string name, Action action)
        {
            Button button = Control<Button>(name);
            button.Click += delegate { action(); };
            return button;
        }

        internal void ShowPage(string page)
        {
            bool play = page == "play";
            bool account = page == "account";
            bool files = page == "files";
            SelectPage("PlayPage", playNav, play);
            SelectPage("AccountPage", accountNav, account);
            SelectPage("FilesPage", filesNav, files);
            SelectPage("InstancesPage", instancesNav, page == "instances");
            if (page == "instances")
                RefreshInstanceStatus();
        }

        private void SelectPage(string name, Button nav, bool selected)
        {
            Control<StackPanel>(name).Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            nav.Tag = selected ? "Selected" : null;
        }

        private async Task Scan()
        {
            refresh.IsEnabled = false;
            scanError = null;
            feedback.Text = "Detectando o Minecraft para Windows…";
            try
            {
                current = await Task.Run(new Func<Installation>(Installation.Detect));
                UpdateFiles();
                bool ready = current != null;
                launch.IsEnabled = accountLaunch.IsEnabled = ready;
                launch.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
                getBedrock.Visibility = Control<Button>("CheckBedrock").Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
                RefreshInstanceStatus();
                install.IsEnabled = current != null && Directory.Exists(current.Path);
                Control<TextBlock>("InstallLabel").Text = ready ? "Bedrock instalado" : "Bedrock indisponível";
                Control<System.Windows.Shapes.Ellipse>("InstallIndicator").Fill =
                    (Brush)new BrushConverter().ConvertFromString(ready ? "#99D2A8" : "#FFBA78");
                Control<TextBlock>("RailVersion").Text = current == null ? "Pacote não encontrado" : current.Version;
                feedback.Text = ready ? String.Empty :
                    "O Bedrock precisa estar instalado e registrado no Windows para abrir.";
            }
            catch (Exception error)
            {
                scanError = error;
                feedback.Text = "Falha na detecção. " + error.GetBaseException().Message;
                Control<TextBlock>("InstallLabel").Text = "Falha na detecção";
                Control<TextBlock>("RailVersion").Text = "Versão indisponível";
                launch.IsEnabled = accountLaunch.IsEnabled = instanceLaunch.IsEnabled = instanceReconnect.IsEnabled = install.IsEnabled = false;
                Control<Button>("CheckBedrock").Visibility = Visibility.Visible;
                UpdateFiles();
            }
            finally
            {
                refresh.IsEnabled = true;
            }
        }

        private void UpdateFiles()
        {
            extractPath = null;
            string parent = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string localCopy = Path.Combine(parent, "Minecraft Bedrock " + (current == null ? "" : current.Version));
            if (File.Exists(Path.Combine(localCopy, "Minecraft.Windows.exe")))
                extractPath = localCopy;
            else
            {
                var copies = new DirectoryInfo(parent).GetDirectories("Minecraft Bedrock *");
                Version bestVersion = new Version(0, 0);
                foreach (DirectoryInfo copy in copies)
                {
                    Version version;
                    if (Version.TryParse(copy.Name.Substring("Minecraft Bedrock ".Length), out version)
                        && version > bestVersion && File.Exists(Path.Combine(copy.FullName, "Minecraft.Windows.exe")))
                    {
                        bestVersion = version;
                        extractPath = copy.FullName;
                    }
                }
            }

            string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minecraft Bedrock");
            string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Packages", Installation.Family, "LocalState", "games", "com.mojang");
            dataPath = Directory.Exists(roaming) ? roaming : Directory.Exists(legacy) ? legacy : null;

            Control<TextBlock>("ExtractPath").Text = extractPath ?? "Nenhuma cópia encontrada ao lado do launcher.";
            Control<TextBlock>("InstallPath").Text = current == null ? "Pacote não encontrado." : current.Path;
            Control<TextBlock>("DataPath").Text = dataPath ?? "A pasta aparece depois que o jogo cria os dados locais.";
            extract.IsEnabled = extractPath != null;
            data.IsEnabled = dataPath != null;
        }

        private void OpenBedrock()
        {
            if (current != null)
            {
                if (String.IsNullOrEmpty(current.AppId))
                {
                    try
                    {
                        var start = new ProcessStartInfo(System.IO.Path.Combine(current.Path, "Minecraft.Windows.exe"))
                        { WorkingDirectory = current.Path, UseShellExecute = false };
                        using (Process game = Process.Start(start))
                            lastActivationPid = (uint)game.Id;
                        feedback.Text = "Bedrock iniciado. Confira o login no menu do jogo.";
                    }
                    catch (Exception error) { feedback.Text = error.GetBaseException().Message; }
                    return;
                }
                Activate(current.AppId, "Minecraft para Windows", "Solicitação de abertura enviada ao Minecraft.");
            }
        }

        private void OpenBedrockStore()
        {
            try
            {
                try { Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?ProductId=9NBLGGH2JHXJ") { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception)
                {
                    Process.Start(new ProcessStartInfo("https://apps.microsoft.com/detail/9NBLGGH2JHXJ") { UseShellExecute = true });
                }
                feedback.Text = "Instale Minecraft para Windows pela Microsoft Store e clique em Verificar instalação.";
            }
            catch (Exception error)
            {
                feedback.Text = "Falha ao abrir a Microsoft Store. " + error.GetBaseException().Message;
            }
        }

        private async Task InstallOfficialBedrock()
        {
            if (!getBedrock.IsEnabled)
                return;
            getBedrock.IsEnabled = false;
            feedback.Text = "A Microsoft Store está preparando o download do Bedrock…";
            try
            {
                int exit = await Task.Run(delegate
                {
                    var start = new ProcessStartInfo("winget.exe", "install --id 9NBLGGH2JHXJ --exact --source msstore --accept-source-agreements --disable-interactivity")
                    { UseShellExecute = false, CreateNoWindow = true };
                    using (Process installer = Process.Start(start))
                    {
                        installer.WaitForExit();
                        return installer.ExitCode;
                    }
                });
                if (exit == 0)
                {
                    await Scan();
                    if (current != null)
                        return;
                }
                OpenBedrockStore();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                OpenBedrockStore();
            }
            finally
            {
                getBedrock.IsEnabled = true;
            }
        }

        private void OpenXbox()
        {
            Activate(Installation.XboxApp, "Xbox", "Conclua a entrada no app Xbox e confirme o gamertag no Bedrock.");
        }

        private void Activate(string appId, string name, string success)
        {
            lastActivationPid = 0;
            try
            {
                lastActivationPid = WindowsActivation.Open(appId);
                feedback.Text = success;
            }
            catch (Exception error)
            {
                feedback.Text = "Não foi possível abrir " + name + ". " + error.GetBaseException().Message;
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path))
                    throw new DirectoryNotFoundException("A pasta já não está disponível.");

                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                feedback.Text = String.Empty;
            }
            catch (Exception error)
            {
                feedback.Text = "Falha ao abrir a pasta. " + error.GetBaseException().Message;
            }
        }

        internal string Verify(string action)
        {
            if (current == null || !launch.IsEnabled || !extract.IsEnabled || !data.IsEnabled)
                throw new InvalidOperationException(feedback.Text + Environment.NewLine +
                    "Pacote: " + (current == null ? "ausente" : current.Version + " | " + current.Path + " | " + current.AppId) +
                    Environment.NewLine + "Cópia: " + extractPath + Environment.NewLine + "Dados: " + dataPath, scanError);

            RaiseNavigation(accountNav, "AccountPage");
            RaiseNavigation(instancesNav, "InstancesPage");
            RaiseNavigation(filesNav, "FilesPage");
            RaiseNavigation(playNav, "PlayPage");

            if (action == "xbox" || action == "bedrock")
            {
                Button target = action == "xbox" ? xbox : launch;
                target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (lastActivationPid == 0)
                    throw new InvalidOperationException(feedback.Text);
            }

            return "Versão: " + current.Version + Environment.NewLine +
                "AppID: " + current.AppId + Environment.NewLine +
                "Cópia: " + extractPath + Environment.NewLine +
                "Dados: " + dataPath + Environment.NewLine +
                "Navegação: Jogar, Conta, Instâncias, Arquivos OK" + Environment.NewLine +
                "PID de ativação: " + lastActivationPid;
        }

        private void RaiseNavigation(Button button, string page)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Control<StackPanel>(page).Visibility != Visibility.Visible)
                throw new InvalidOperationException("A navegação falhou: " + page);
        }

        internal async Task Capture(string path, int width, int height, int dpi)
        {
            var visual = (FrameworkElement)View.Content;
            View.MinWidth = View.MinHeight = 0;
            View.SizeToContent = SizeToContent.WidthAndHeight;
            visual.Width = width;
            visual.Height = height;
            await View.Dispatcher.InvokeAsync(View.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var image = new RenderTargetBitmap(width * dpi / 96, height * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            image.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (FileStream output = File.Create(path))
                encoder.Save(output);
        }
    }

    internal sealed class Installation
    {
        internal const string Family = "Microsoft.MinecraftUWP_8wekyb3d8bbwe";
        internal const string XboxApp = "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App";
        internal string Version { get; private set; }
        internal string Path { get; private set; }
        internal string AppId { get; private set; }

        internal static Installation Detect()
        {
            string bundled = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Game");
            if (File.Exists(System.IO.Path.Combine(bundled, "Minecraft.Windows.exe")))
            {
                var config = new System.Xml.XmlDocument();
                config.Load(System.IO.Path.Combine(bundled, "MicrosoftGame.Config"));
                return new Installation { Version = config.DocumentElement["Identity"].GetAttribute("Version"), Path = bundled, AppId = String.Empty };
            }
            const string script = @"$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$pkg = Get-AppxPackage -Name Microsoft.MinecraftUWP | Where-Object PackageFamilyName -eq 'Microsoft.MinecraftUWP_8wekyb3d8bbwe' | Sort-Object Version -Descending | Select-Object -First 1
if ($pkg) {
    $game = Get-StartApps | Where-Object { $_.AppID -like ($pkg.PackageFamilyName + '!*') } | Select-Object -First 1
    [Console]::WriteLine(('FLENX_PACKAGE|' + $pkg.Version + '|' + $pkg.InstallLocation + '|' + $game.AppID))
}";
            string command = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            string powershell = System.IO.Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(powershell, "-NoProfile -NonInteractive -EncodedCommand " + command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false)
            };
            using (Process proc = Process.Start(start))
            {
                Task<string> output = proc.StandardOutput.ReadToEndAsync();
                Task<string> errors = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(15000))
                {
                    proc.Kill();
                    throw new TimeoutException("O Windows demorou a responder.");
                }

                if (proc.ExitCode != 0)
                {
                    Debug.WriteLine(errors.GetAwaiter().GetResult());
                    throw new InvalidOperationException("O Windows não conseguiu consultar os aplicativos instalados.");
                }

                using (var lines = new StringReader(output.GetAwaiter().GetResult()))
                {
                    string line;
                    while ((line = lines.ReadLine()) != null)
                    {
                        if (!line.StartsWith("FLENX_PACKAGE|", StringComparison.Ordinal))
                            continue;

                        string[] fields = line.Split('|');
                        if (fields.Length == 4)
                            return new Installation { Version = fields[1], Path = fields[2], AppId = fields[3] };
                    }
                    return null;
                }
            }
        }
    }

    internal static class WindowsActivation
    {
        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IApplicationActivationManager
        {
            uint ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options);
        }

        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
        private class ApplicationActivationManager { }

        internal static uint Open(string appId)
        {
            var manager = (IApplicationActivationManager)new ApplicationActivationManager();
            try
            {
                return manager.ActivateApplication(appId, null, 0);
            }
            finally
            {
                Marshal.FinalReleaseComObject(manager);
            }
        }
    }
}



