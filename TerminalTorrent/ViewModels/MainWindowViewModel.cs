using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Threading;
using TerminalTorrent.Models;

namespace TerminalTorrent.ViewModels;

internal sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly TerminalTorrent.Session.Session _session;
    private readonly DispatcherTimer _refreshTimer;
    private TorrentRowViewModel _selectedTorrent;
    private TorrentFileRowViewModel _selectedFile;
    private int _selectedTabIndex;
    private string _statusMessage = "Ready";
    private string _engineStatus = "Starting";
    private bool _started;

    public MainWindowViewModel(string downloadPath)
    {
        DownloadPath = downloadPath;
        Directory.CreateDirectory(downloadPath);

        _session = new TerminalTorrent.Session.Session(downloadPath);
        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _refreshTimer.Tick += OnRefreshTimerTick;
    }

    public event PropertyChangedEventHandler PropertyChanged;

    public ObservableCollection<TorrentRowViewModel> Torrents { get; } = new();

    public ObservableCollection<TorrentFileRowViewModel> Files { get; } = new();

    public ObservableCollection<TorrentActivityEventModel> ActivityEvents { get; } = new();

    public ObservableCollection<TorrentActivityEventModel> PeerEvents { get; } = new();

    public ObservableCollection<TorrentActivityEventModel> TrackerEvents { get; } = new();

    public string DownloadPath { get; }

    public TorrentRowViewModel SelectedTorrent
    {
        get => _selectedTorrent;
        set
        {
            if (ReferenceEquals(_selectedTorrent, value))
            {
                return;
            }

            string previousInfoHash = _selectedTorrent?.InfoHash;
            _selectedTorrent = value;
            OnPropertyChanged();

            if (!string.Equals(previousInfoHash, value?.InfoHash, StringComparison.OrdinalIgnoreCase))
            {
                RefreshFiles();
            }
        }
    }

    public TorrentFileRowViewModel SelectedFile
    {
        get => _selectedFile;
        set
        {
            _selectedFile = value;
            OnPropertyChanged();
        }
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            _selectedTabIndex = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public string EngineStatus
    {
        get => _engineStatus;
        private set
        {
            _engineStatus = value;
            OnPropertyChanged();
        }
    }

    public string TorrentCountLabel => $"{Torrents.Count} torrents";

    public string DownloadRateLabel
    {
        get
        {
            long total = Torrents.Sum(torrent => torrent.DownloadSpeed);
            return $"{FormatBytes(total)}/s down";
        }
    }

    public bool HasNoTorrents => Torrents.Count == 0;

    public async Task StartAsync()
    {
        if (_started)
        {
            return;
        }

        await _session.StartAsync();

        foreach (string torrentFilePath in Directory.EnumerateFiles(
            DownloadPath,
            "*.torrent",
            SearchOption.TopDirectoryOnly))
        {
            AddTorrent(torrentFilePath);
        }

        _started = true;
        EngineStatus = "Engine running";
        _refreshTimer.Start();
        Refresh();
    }

    public async Task StopAsync()
    {
        _refreshTimer.Stop();
        await _session.StopAsync();
        EngineStatus = "Stopped";
    }

    public void AddTorrent(string torrentFilePath)
    {
        try
        {
            _session.AddTorrent(torrentFilePath);
            StatusMessage = $"Added {Path.GetFileName(torrentFilePath)}";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not add {Path.GetFileName(torrentFilePath)}: {exception.Message}";
        }

        Refresh();
    }

    public void PauseSelected()
    {
        RunSelectedTorrentAction(
            torrent => _session.Pause(torrent.InfoHash),
            "Paused");
    }

    public void ResumeSelected()
    {
        RunSelectedTorrentAction(
            torrent => _session.Resume(torrent.InfoHash),
            "Resumed");
    }

    public void RemoveSelected()
    {
        if (SelectedTorrent == null)
        {
            return;
        }

        string infoHash = SelectedTorrent.InfoHash;

        try
        {
            _session.Remove(infoHash);
            StatusMessage = $"Removed {SelectedTorrent.Name}";
            SelectedTorrent = null;
            Refresh();
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    public void SetSelectedFilePriority(TorrentFilePriority priority)
    {
        if (SelectedTorrent == null || SelectedFile == null || SelectedFile.File.IsDirectory)
        {
            return;
        }

        try
        {
            _session.SetFilePriority(
                SelectedTorrent.InfoHash,
                SelectedFile.File.Index,
                priority);

            StatusMessage = $"Set {SelectedFile.File.Name} priority to {priority}";
            RefreshFiles();
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    private void RunSelectedTorrentAction(Action<TorrentRowViewModel> action, string verb)
    {
        if (SelectedTorrent == null)
        {
            return;
        }

        try
        {
            action(SelectedTorrent);
            StatusMessage = $"{verb} {SelectedTorrent.Name}";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    private void OnRefreshTimerTick(object sender, EventArgs eventArgs)
    {
        Refresh();
    }

    private void Refresh()
    {
        while (_session.TorrentSnapshots.TryRead(out var snapshot))
        {
            string selectedInfoHash = SelectedTorrent?.InfoHash;

            Torrents.Clear();

            foreach (TorrentListItemModel model in snapshot)
            {
                Torrents.Add(new TorrentRowViewModel(model));
            }

            TorrentRowViewModel selected = Torrents.FirstOrDefault(
                torrent => string.Equals(torrent.InfoHash, selectedInfoHash, StringComparison.OrdinalIgnoreCase));

            SelectedTorrent = selected ?? Torrents.FirstOrDefault();

            OnPropertyChanged(nameof(TorrentCountLabel));
            OnPropertyChanged(nameof(DownloadRateLabel));
            OnPropertyChanged(nameof(HasNoTorrents));
        }

        while (_session.Alerts.TryRead(out TorrentActivityEventModel alert))
        {
            ActivityEvents.Insert(0, alert);

            if (ActivityEvents.Count > 200)
            {
                ActivityEvents.RemoveAt(ActivityEvents.Count - 1);
            }

            if (alert.Type.Contains("Peer", StringComparison.OrdinalIgnoreCase) ||
                alert.Category.Contains("Peer", StringComparison.OrdinalIgnoreCase))
            {
                PeerEvents.Insert(0, alert);

                if (PeerEvents.Count > 100)
                {
                    PeerEvents.RemoveAt(PeerEvents.Count - 1);
                }
            }

            if (alert.Category.Contains("Tracker", StringComparison.OrdinalIgnoreCase))
            {
                TrackerEvents.Insert(0, alert);

                if (TrackerEvents.Count > 100)
                {
                    TrackerEvents.RemoveAt(TrackerEvents.Count - 1);
                }
            }
        }
    }

    private void RefreshFiles()
    {
        Files.Clear();
        SelectedFile = null;

        if (SelectedTorrent == null || !_session.IsRunning)
        {
            return;
        }

        try
        {
            AddFileRows(_session.GetTorrentFiles(SelectedTorrent.InfoHash), 0);
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    private void AddFileRows(System.Collections.Generic.IReadOnlyList<TorrentFileModel> files, int depth)
    {
        foreach (TorrentFileModel file in files)
        {
            Files.Add(new TorrentFileRowViewModel(file, depth));

            if (file.IsDirectory)
            {
                AddFileRows(file.Children, depth + 1);
            }
        }
    }

    private static string FormatBytes(long value)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = value;
        int unit = 0;

        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:0.0} {units[unit]}";
    }

    private void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
