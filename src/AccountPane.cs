using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace FlenxLauncher
{
    internal sealed partial class LauncherWindow
    {
        private ProfileStore profileStore;
        private ProfileState profiles = new ProfileState();
        private string syncFolder = String.Empty;
        private ListBox profileList;
        private TextBox profileName;
        private Button useProfile;
        private Button removeProfile;
        private Button addProfile;
        private Button chooseSync;
        private Button syncNow;
        private Button disableSync;
        private DispatcherTimer profileTimer;
        private bool profileBusy;

        internal Task InitialProfiles { get; private set; }

        private void SetupProfiles(string profilePath)
        {
            string path = profilePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlenxLauncher");
            profileStore = new ProfileStore(path);
            profileList = Control<ListBox>("ProfilesList");
            profileName = Control<TextBox>("ProfileName");
            profileList.SelectionChanged += delegate { SetProfileButtons(); };
            profileName.KeyDown += async delegate(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Enter)
                {
                    args.Handled = true;
                    await AddProfile();
                }
            };

            addProfile = Control<Button>("AddProfile");
            addProfile.Click += async delegate { await AddProfile(); };
            useProfile = Control<Button>("UseProfile");
            useProfile.Click += async delegate { await ChangeProfile("select", profileList.SelectedItem as string); };
            removeProfile = Control<Button>("RemoveProfile");
            removeProfile.Click += async delegate { await ChangeProfile("remove", profileList.SelectedItem as string); };
            chooseSync = Control<Button>("ChooseSync");
            chooseSync.Click += async delegate { await ChooseSyncFolder(); };
            syncNow = Control<Button>("SyncNow");
            syncNow.Click += async delegate { await UpdateProfiles(); };
            disableSync = Control<Button>("DisableSync");
            disableSync.Click += async delegate { await ConfigureSync(String.Empty); };

            SetProfileButtons();
            InitialProfiles = View.Dispatcher.InvokeAsync(new Func<Task>(LoadProfiles), DispatcherPriority.Loaded).Task.Unwrap();
            profileTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            profileTimer.Tick += async delegate { await UpdateProfiles(); };
            View.Closed += delegate { profileTimer.Stop(); };
            profileTimer.Start();
        }

        private async Task LoadProfiles()
        {
            profileBusy = true;
            SetProfileButtons();
            try
            {
                syncFolder = await Task.Run(new Func<string>(profileStore.ReadFolder));
                await RefreshProfiles(null);
            }
            catch (Exception error)
            {
                SyncMessage(error.GetBaseException().Message);
            }
            finally
            {
                profileBusy = false;
                SetProfileButtons();
            }
        }

        private Task AddProfile()
        {
            return ChangeProfile("add", profileName.Text);
        }

        private async Task ChangeProfile(string operation, string name)
        {
            if (profileBusy || name == null)
                return;

            profileBusy = true;
            SetProfileButtons();
            try
            {
                await Task.Run(delegate { profileStore.Change(operation, name); });
                if (operation == "add")
                    profileName.Clear();

                await RefreshProfiles(operation == "remove" ? null : name.Trim());
                if (operation == "select" && String.Equals(profiles.Selected, name, StringComparison.OrdinalIgnoreCase))
                    Activate(Installation.XboxApp, "Xbox", "No Xbox, saia da sessão atual e entre com “" + name + "”. Depois, reabra o Bedrock.");
                else if (operation == "select")
                    feedback.Text = "O perfil escolhido mudou durante a sincronização. Confira a lista e tente novamente.";
                else
                    feedback.Text = operation == "add" ? "Perfil salvo no FlenxLauncher." : "Perfil removido da lista do FlenxLauncher.";
            }
            catch (Exception error)
            {
                feedback.Text = error.GetBaseException().Message;
            }
            finally
            {
                profileBusy = false;
                SetProfileButtons();
            }
        }

        private async Task ChooseSyncFolder()
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = "Escolha a mesma pasta do OneDrive ou de outro serviço de sincronização em cada PC.";
                dialog.SelectedPath = syncFolder;
                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                    await ConfigureSync(dialog.SelectedPath);
            }
        }

        private async Task ConfigureSync(string folder)
        {
            if (profileBusy)
                return;

            profileBusy = true;
            SetProfileButtons();
            try
            {
                await Task.Run(delegate { profileStore.SetFolder(folder); });
                syncFolder = folder;
                await RefreshProfiles(profileList.SelectedItem as string);
            }
            catch (Exception error)
            {
                SyncMessage(error.GetBaseException().Message);
            }
            finally
            {
                profileBusy = false;
                SetProfileButtons();
            }
        }

        private async Task UpdateProfiles()
        {
            if (profileBusy || syncFolder.Length == 0)
                return;

            profileBusy = true;
            SetProfileButtons();
            try
            {
                await RefreshProfiles(profileList.SelectedItem as string);
            }
            catch (Exception error)
            {
                SyncMessage(error.GetBaseException().Message);
            }
            finally
            {
                profileBusy = false;
                SetProfileButtons();
            }
        }

        private async Task RefreshProfiles(string highlighted)
        {
            Control<TextBlock>("SyncLocation").Text = syncFolder.Length == 0
                ? "Escolha a mesma pasta compartilhada em cada PC para sincronizar os perfis e o perfil escolhido."
                : syncFolder;

            if (syncFolder.Length > 0)
            {
                SyncMessage("Sincronizando perfis…");
                try
                {
                    string folder = syncFolder;
                    await Task.Run(delegate { profileStore.Sync(folder); });
                    SyncMessage("Atualizado nesta pasta às " + DateTime.Now.ToString("HH:mm") + ".");
                }
                catch (Exception error)
                {
                    SyncMessage("Sincronização pendente. " + error.GetBaseException().Message);
                }
            }
            else
            {
                SyncMessage("Perfis salvos neste PC.");
            }

            profiles = await Task.Run(new Func<ProfileState>(profileStore.Read));
            RefreshInstanceProfiles();
            profileList.ItemsSource = profiles.Names;
            profileList.SelectedItem = profiles.Names.Find(item =>
                String.Equals(item, highlighted, StringComparison.OrdinalIgnoreCase)) ?? profiles.Selected;
            Control<TextBlock>("ChosenProfile").Text = profiles.Selected ?? "Nenhum perfil escolhido";
            Control<TextBlock>("EmptyProfiles").Visibility = profiles.Names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Control<WrapPanel>("SavedActions").Visibility = profiles.Names.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetProfileButtons()
        {
            bool selected = profileList.SelectedItem != null && !profileBusy;
            useProfile.IsEnabled = removeProfile.IsEnabled = selected;
            addProfile.IsEnabled = chooseSync.IsEnabled = !profileBusy;
            syncNow.IsEnabled = disableSync.IsEnabled = !profileBusy && syncFolder.Length > 0;
        }

        private void SyncMessage(string text)
        {
            Control<TextBlock>("SyncStatus").Text = text;
        }
    }
}
