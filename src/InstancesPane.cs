using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

namespace FlenxLauncher
{
    internal sealed partial class LauncherWindow
    {
        private Button instanceLaunch;
        private Button instanceReconnect;
        private ComboBox instanceProfile;
        private ComboBox instanceNumber;
        private NativeBedrock nativeBedrock;
        private bool startingInstance;

        private int InstanceNumber { get { return instanceNumber.SelectedIndex + 1; } }

        private void SetupInstances(string localPath)
        {
            string path = localPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlenxLauncher");
            nativeBedrock = new NativeBedrock(path);
            instanceProfile = Control<ComboBox>("InstanceProfile");
            instanceNumber = Control<ComboBox>("InstanceNumber");
            instanceNumber.ItemsSource = new[] { "1 · Instalação oficial" }.Concat(
                Enumerable.Range(2, 7).Select(number => number + " · Cópia local"));
            instanceNumber.SelectedIndex = 0;
            instanceNumber.SelectionChanged += delegate
            {
                instanceProfile.Text = String.Empty;
                if (profileStore != null)
                    RefreshInstanceProfiles();
                RefreshInstanceStatus();
            };

            instanceLaunch = Control<Button>("InstanceLaunch");
            instanceLaunch.Click += async delegate { await OpenInstance(false); };
            instanceReconnect = Control<Button>("InstanceReconnect");
            instanceReconnect.Click += async delegate { await OpenInstance(true); };
            Bind("InstanceXbox", SaveInstanceGamertag);
            Bind("InstanceOpenXbox", OpenXbox);

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += delegate
            {
                if (Control<StackPanel>("InstancesPage").IsVisible)
                    RefreshInstanceStatus();
            };
            View.Closed += delegate { timer.Stop(); };
            timer.Start();
        }

        private void RefreshInstanceProfiles()
        {
            string draft = instanceProfile.Text;
            string saved = profileStore.ReadSessionProfile(InstanceNumber);
            instanceProfile.ItemsSource = profiles.Names;
            instanceProfile.Text = String.IsNullOrWhiteSpace(draft) ? saved : draft;
            ShowExpectedGamertag(saved);
        }

        private void ShowExpectedGamertag(string name)
        {
            Control<TextBlock>("InstanceProfileStatus").Text = String.IsNullOrEmpty(name)
                ? "Confira a conta ativa no menu do Bedrock."
                : "Gamertag salvo para esta janela: " + name + ". Confira a conta ativa no Bedrock.";
        }

        private void SaveInstanceGamertag()
        {
            try
            {
                string name = profileStore.SetSessionProfile(instanceProfile.Text, InstanceNumber);
                ShowExpectedGamertag(name);
                feedback.Text = "Gamertag salvo como referência no launcher.";
            }
            catch (Exception error)
            {
                feedback.Text = error.GetBaseException().Message;
            }
        }

        private async Task OpenInstance(bool reconnect)
        {
            if (startingInstance || current == null)
                return;

            int number = InstanceNumber;
            Installation installation = current;
            string extracted = extractPath;
            startingInstance = true;
            instanceNumber.IsEnabled = false;
            RefreshInstanceStatus();
            try
            {
                using (Process open = nativeBedrock.Find(number, installation))
                {
                    if (open != null)
                    {
                        if (!reconnect)
                        {
                            NativeBedrock.Focus(open);
                            return;
                        }

                        feedback.Text = "Fechando a janela " + number + " para aplicar a conta atual do Xbox…";
                        if (!open.CloseMainWindow())
                            throw new InvalidOperationException("O Bedrock ainda não está pronto para fechar.");
                        if (!await Task.Run(() => open.WaitForExit(30000)))
                            throw new TimeoutException("O Bedrock ainda está encerrando. Confira a janela e tente novamente.");
                    }
                }

                if (number == 1)
                {
                    OpenBedrock();
                    if (reconnect && lastActivationPid != 0)
                        feedback.Text = "Reabertura solicitada. Confira a conta do Xbox no menu do Bedrock.";
                    return;
                }

                feedback.Text = reconnect ? "Reabrindo a janela " + number + " com a conta atual do Xbox…" :
                    "Preparando a janela " + number + "… A primeira abertura copia os arquivos do jogo.";
                using (Process game = await Task.Run(() => nativeBedrock.StartCopy(number, installation, extracted)))
                {
                    Stopwatch wait = Stopwatch.StartNew();
                    while (wait.Elapsed < TimeSpan.FromSeconds(30))
                    {
                        game.Refresh();
                        if (game.HasExited)
                            throw new InvalidOperationException("O Bedrock encerrou antes de abrir a janela (código " + game.ExitCode + ").");

                        if (game.MainWindowHandle != IntPtr.Zero)
                        {
                            NativeBedrock.Focus(game);
                            feedback.Text = "Janela " + number + " aberta. Confira o gamertag no menu do Bedrock.";
                            return;
                        }

                        await Task.Delay(250);
                    }
                }
                feedback.Text = "O processo iniciou e a janela ainda não apareceu.";
            }
            catch (Exception error)
            {
                feedback.Text = "Falha ao abrir a janela " + number + ". " + error.GetBaseException().Message;
            }
            finally
            {
                startingInstance = false;
                instanceNumber.IsEnabled = true;
                RefreshInstanceStatus();
            }
        }

        private void RefreshInstanceStatus()
        {
            bool running;
            using (Process game = nativeBedrock.Find(InstanceNumber, current))
                running = game != null && game.MainWindowHandle != IntPtr.Zero;

            instanceLaunch.IsEnabled = !startingInstance && current != null;
            instanceReconnect.IsEnabled = instanceLaunch.IsEnabled && running;
            instanceLaunch.Content = startingInstance ? "Abrindo…" : running ? "Trazer janela para frente" : "Abrir janela";
            Control<TextBlock>("InstanceStatus").Text = current == null
                ? "Instale o Minecraft para Windows para abrir uma instância."
                : running ? "Janela aberta no usuário atual do Windows." : "As janelas abrem no mesmo usuário do Windows.";
        }
    }
}
