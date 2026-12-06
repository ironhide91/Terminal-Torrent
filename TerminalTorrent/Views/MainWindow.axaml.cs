using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TerminalTorrent.Models;
using TerminalTorrent.ViewModels;

namespace TerminalTorrent.Views;

internal sealed partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        string downloadPath = @"C:\Users\alex\bt\tui";
        _viewModel = new MainWindowViewModel(downloadPath);
        DataContext = _viewModel;

        Opened += OnOpened;
        Closed += OnClosed;
    }

    private async void OnOpened(object sender, EventArgs eventArgs)
    {
        await _viewModel.StartAsync();
    }

    private async void OnClosed(object sender, EventArgs eventArgs)
    {
        await _viewModel.StopAsync();
    }

    private async void AddTorrent_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        IReadOnlyList<IStorageFile> selectedFiles = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Add torrent files",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("Torrent files")
                    {
                        Patterns = ["*.torrent"]
                    }
                ]
            });

        foreach (IStorageFile file in selectedFiles)
        {
            _viewModel.AddTorrent(file.Path.LocalPath);
        }
    }

    private void Pause_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.PauseSelected();
    }

    private void Resume_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.ResumeSelected();
    }

    private void Remove_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.RemoveSelected();
    }

    private void PriorityNone_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.SetSelectedFilePriority(TorrentFilePriority.DoNotDownload);
    }

    private void PriorityLow_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.SetSelectedFilePriority(TorrentFilePriority.Low);
    }

    private void PriorityNormal_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.SetSelectedFilePriority(TorrentFilePriority.Normal);
    }

    private void PriorityHigh_OnClick(object sender, RoutedEventArgs eventArgs)
    {
        _viewModel.SetSelectedFilePriority(TorrentFilePriority.High);
    }
}
