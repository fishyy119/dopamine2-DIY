using CommonServiceLocator;
using Digimezzo.Foundation.Core.IO;
using Digimezzo.Foundation.Core.Logging;
using Dopamine.Core.Prism;
using Dopamine.Data.Repositories;
using Dopamine.Services.Entities;
using Dopamine.Services.Folders;
using Dopamine.Services.Playlist;
using Dopamine.ViewModels.FullPlayer.Collection;
using Dopamine.Views.Common.Base;
using Prism.Commands;
using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Dopamine.Views.FullPlayer.Collection
{
    public partial class CollectionPlaylists : TracksViewBase
    {
        private IPlaylistService playlistService;
        private IFolderRepository foldersService;

        public DelegateCommand ViewPlaylistInExplorerCommand { get; set; }
        public DelegateCommand OpenInM3UManagerCommand { get; set; }

        public CollectionPlaylists()
        {
            InitializeComponent();

            // We need a parameterless constructor to be able to use this UserControl in other UserControls without dependency injection.
            // So for now there is no better solution than to find the EventAggregator by using the ServiceLocator.
            this.playlistService = ServiceLocator.Current.GetInstance<IPlaylistService>();
            this.foldersService = ServiceLocator.Current.GetInstance<IFolderRepository>();

            // Commands
            this.ViewPlaylistInExplorerCommand = new DelegateCommand(() => this.ViewPlaylistInExplorer(this.ListBoxPlaylists));
            this.OpenInM3UManagerCommand = new DelegateCommand(async () => await this.OpenInM3UManagerAsync(this.ListBoxPlaylists));

            this.ViewInExplorerCommand = new DelegateCommand(() => this.ViewInExplorer(this.ListBoxTracks));
            this.JumpToPlayingTrackCommand = new DelegateCommand(() => this.ScrollToPlayingTrackAsync(this.ListBoxTracks));

            // PubSub Events
            this.eventAggregator.GetEvent<ScrollToPlayingTrack>().Subscribe(async (_) => await this.ScrollToPlayingTrackAsync(this.ListBoxTracks));
        }

        protected override Task PlayPlaylistAsync(PlaylistViewModel playlist)
        {
            if (this.DataContext is CollectionPlaylistsViewModel viewModel)
            {
                return viewModel.PlayPlaylistAsync(playlist, false);
            }

            return base.PlayPlaylistAsync(playlist);
        }

        private async void ListBoxPlaylists_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            await this.ActionHandler(sender, e.OriginalSource as DependencyObject, true);
        }

        private async void ListBoxPlaylists_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                await this.ActionHandler(sender, e.OriginalSource as DependencyObject, true);
            }
        }

        private async void ListBoxTracks_KeyUp(object sender, KeyEventArgs e)
        {
            await this.KeyUpHandlerAsync(sender, e);
        }

        private async void ListBoxTracks_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            await this.ActionHandler(sender, e.OriginalSource as DependencyObject, true);
        }

        private async void ListBoxTracks_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                await this.ActionHandler(sender, e.OriginalSource as DependencyObject, true);
            }
        }

        private void PlaylistsButton_Click(object sender, RoutedEventArgs e)
        {
            this.ListBoxPlaylists.SelectedItem = null;
        }

        private void ListBoxPlaylists_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (this.ListBoxPlaylists.SelectedItem != null)
                {
                    this.ViewPlaylistInExplorer(this.ListBoxPlaylists);
                }
            }
        }

        private void ViewPlaylistInExplorer(Object sender)
        {
            try
            {
                // Cast sender to ListBox
                ListBox lb = (ListBox)sender;

                if (lb.SelectedItem != null)
                {
                    PlaylistViewModel playlist = lb.SelectedItem as PlaylistViewModel;

                    Actions.TryViewInExplorer(playlist.Path);
                }
            }
            catch (Exception ex)
            {
                LogClient.Error("Could not view playlist in Windows Explorer. Exception: {0}", ex.Message);
            }
        }

        private async System.Threading.Tasks.Task OpenInM3UManagerAsync(Object sender)
        {
            try
            {
                // 获取选中项
                ListBox lb = (ListBox)sender;
                if (lb.SelectedItem is PlaylistViewModel playlist)
                {
                    // 工具路径（相对路径）
                    string exePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tools", "M3U Manager.exe");

                    // 参数：-d (目录) -s (选中的文件名) -l (库根目录列表)
                    string directory = (System.IO.Path.GetDirectoryName(playlist.Path) ?? "").Trim().Replace('\\', '/');
                    string name = (System.IO.Path.GetFileNameWithoutExtension(playlist.Path) ?? "").Trim();

                    var argumentBuilder = new StringBuilder($"-d \"{directory}\" -s \"{name}\"");

                    var folders = await this.foldersService.GetFoldersAsync();
                    var libraryRoots = folders
                        .Select((folder) => folder.Path.Trim().Replace('\\', '/'))
                        .Where((path) => !string.IsNullOrWhiteSpace(path))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    if (libraryRoots.Count > 0)
                    {
                        argumentBuilder.Append(" -l ");
                        argumentBuilder.Append(string.Join(" ", libraryRoots.Select((path) => $"\"{path}\"")));
                    }

                    string arguments = argumentBuilder.ToString();

                    // 启动进程
                    var processStartInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = arguments,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = System.IO.Path.GetDirectoryName(exePath)
                    };

                    System.Diagnostics.Process.Start(processStartInfo);
                }
            }
            catch (Exception ex)
            {
                LogClient.Error("Could not open playlist in M3U Manager. Exception: {0}", ex.Message);
            }
        }

    }
}
