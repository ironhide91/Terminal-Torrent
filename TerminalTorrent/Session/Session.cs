using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using csdl;
using csdl.Alerts;
using csdl.Enums;
using TerminalTorrent.Models;

namespace TerminalTorrent.Session;

internal sealed class Session : IAsyncDisposable
{
    private static readonly TimeSpan StatusUpdateInterval = TimeSpan.FromSeconds(1);
    private const int AlertBufferCapacity = 4096;

    private readonly object _syncRoot = new();
    private readonly TorrentClientConfig _config;
    private readonly string _downloadPath;
    private readonly Channel<TorrentActivityEventModel> _incomingAlerts;
    private readonly Channel<TorrentActivityEventModel> _alerts;
    private readonly Channel<IReadOnlyList<TorrentListItemModel>> _torrentSnapshots;

    private TorrentClient _client;
    private CancellationTokenSource _monitorCancellation;
    private Task _monitorTask;
    private bool _started;
    private bool _stopped;

    public Session(string downloadPath, TorrentClientConfig config = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadPath);

        _downloadPath = Path.GetFullPath(downloadPath);
        _config = new TorrentClientConfig
        {
            UserAgent = config?.UserAgent,
            Fingerprint = config?.Fingerprint,
            PrivateMode = config?.PrivateMode ?? false,
            BlockSeeding = config?.BlockSeeding ?? false,
            ForceEncryption = config?.ForceEncryption ?? false,
            MaxConnections = config?.MaxConnections ?? 200,
            AlertCategories = (config?.AlertCategories ?? AlertCategories.None) |
                AlertCategories.Error |
                AlertCategories.Peer |
                AlertCategories.Tracker |
                AlertCategories.Storage |
                AlertCategories.Connect |
                AlertCategories.Status |
                AlertCategories.PerformanceWarning
        };

        _incomingAlerts = Channel.CreateBounded<TorrentActivityEventModel>(
            new BoundedChannelOptions(AlertBufferCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

        _alerts = Channel.CreateBounded<TorrentActivityEventModel>(
            new BoundedChannelOptions(AlertBufferCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = true
            });

        _torrentSnapshots = Channel.CreateBounded<IReadOnlyList<TorrentListItemModel>>(
            new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = true
            });
    }

    public ChannelReader<TorrentActivityEventModel> Alerts => _alerts.Reader;

    public ChannelReader<IReadOnlyList<TorrentListItemModel>> TorrentSnapshots => _torrentSnapshots.Reader;

    public bool IsRunning
    {
        get
        {
            lock (_syncRoot)
            {
                return _client != null && !_stopped;
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_stopped, this);

            if (_started)
            {
                throw new InvalidOperationException("The session has already been started.");
            }

            TorrentClient client = new(_config)
            {
                DefaultDownloadPath = _downloadPath
            };

            client.IncludeUnmappedEvents = true;
            client.AlertRaised += OnAlertRaised;

            _client = client;
            _monitorCancellation = new CancellationTokenSource();
            _started = true;
            _monitorTask = MonitorAsync(_monitorCancellation.Token);
        }

        return Task.CompletedTask;
    }

    public string AddTorrent(string torrentFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(torrentFilePath);

        lock (_syncRoot)
        {
            TorrentClient client = GetClient();
            TorrentInfo torrent = new(torrentFilePath);
            TorrentManager manager = client.AttachTorrent(torrent);

            return manager.InfoHash;
        }
    }

    public string AddMagnet(string magnetUri)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(magnetUri);

        lock (_syncRoot)
        {
            TorrentManager manager = GetClient().AttachMagnet(magnetUri);
            return manager.InfoHash;
        }
    }

    public void Pause(string infoHash)
    {
        lock (_syncRoot)
        {
            FindManager(GetClient(), infoHash).Stop();
        }
    }

    public void Resume(string infoHash)
    {
        lock (_syncRoot)
        {
            FindManager(GetClient(), infoHash).Start();
        }
    }

    public void Remove(string infoHash)
    {
        lock (_syncRoot)
        {
            TorrentClient client = GetClient();
            TorrentManager manager = FindManager(client, infoHash);

            client.DetachTorrent(manager);
        }
    }

    public IReadOnlyList<TorrentFileModel> GetTorrentFiles(string infoHash)
    {
        lock (_syncRoot)
        {
            TorrentManager manager = FindManager(GetClient(), infoHash);
            return BuildFileTree(manager.Files);
        }
    }

    public void SetFilePriority(string infoHash, int fileIndex, TorrentFilePriority priority)
    {
        FileDownloadPriority enginePriority = priority switch
        {
            TorrentFilePriority.DoNotDownload => FileDownloadPriority.DoNotDownload,
            TorrentFilePriority.Low => FileDownloadPriority.Low,
            TorrentFilePriority.Normal => FileDownloadPriority.Normal,
            TorrentFilePriority.High => FileDownloadPriority.High,
            _ => throw new ArgumentOutOfRangeException(nameof(priority))
        };

        lock (_syncRoot)
        {
            TorrentManager manager = FindManager(GetClient(), infoHash);
            TorrentManager.TorrentManagerFile file = manager.Files.FirstOrDefault(
                item => item.Info.Index == fileIndex);

            if (file == null)
            {
                throw new KeyNotFoundException($"File index '{fileIndex}' was not found in torrent '{infoHash}'.");
            }

            file.Priority = enginePriority;
        }
    }

    public async Task StopAsync()
    {
        Task monitorTask;
        CancellationTokenSource monitorCancellation;
        TorrentClient client;

        lock (_syncRoot)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            monitorCancellation = _monitorCancellation;
            monitorTask = _monitorTask;
            client = _client;

            monitorCancellation?.Cancel();
            _client = null;
        }

        if (monitorTask != null)
        {
            try
            {
                await monitorTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (client != null)
        {
            client.AlertRaised -= OnAlertRaised;
            client.Dispose();
        }

        monitorCancellation?.Dispose();

        _incomingAlerts.Writer.TryComplete();
        _alerts.Writer.TryComplete();
        _torrentSnapshots.Writer.TryComplete();
    }

    public ValueTask DisposeAsync()
    {
        return new ValueTask(StopAsync());
    }

    private async Task MonitorAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(StatusUpdateInterval);

        PublishTorrentSnapshot();

        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            while (_incomingAlerts.Reader.TryRead(out TorrentActivityEventModel alert))
            {
                _alerts.Writer.TryWrite(alert);
            }

            PublishTorrentSnapshot();
        }
    }

    private void PublishTorrentSnapshot()
    {
        IReadOnlyList<TorrentListItemModel> snapshot;

        lock (_syncRoot)
        {
            if (_client == null || _stopped)
            {
                return;
            }

            snapshot = _client.ActiveTorrents
                .Select(CreateTorrentListItem)
                .ToArray();
        }

        _torrentSnapshots.Writer.TryWrite(snapshot);
    }

    private static IReadOnlyList<TorrentFileModel> BuildFileTree(
        IReadOnlyList<TorrentManager.TorrentManagerFile> files)
    {
        Dictionary<string, FileNodeBuilder> roots = new(StringComparer.OrdinalIgnoreCase);

        foreach (TorrentManager.TorrentManagerFile managerFile in files)
        {
            TorrentFileInfo info = managerFile.Info;
            string[] segments = info.Path
                .Replace('\\', '/')
                .Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (segments.Length == 0)
            {
                continue;
            }

            Dictionary<string, FileNodeBuilder> siblings = roots;
            string currentPath = string.Empty;

            for (int index = 0; index < segments.Length - 1; index++)
            {
                string segment = segments[index];
                currentPath = currentPath.Length == 0 ? segment : $"{currentPath}/{segment}";

                if (!siblings.TryGetValue(segment, out FileNodeBuilder directory))
                {
                    directory = new FileNodeBuilder(segment, currentPath, true);
                    siblings.Add(segment, directory);
                }

                directory.Size += info.FileSize;
                siblings = directory.Children;
            }

            string fileName = segments[^1];
            currentPath = currentPath.Length == 0 ? fileName : $"{currentPath}/{fileName}";

            FileNodeBuilder fileNode = new(fileName, currentPath, false)
            {
                Index = info.Index,
                Size = info.FileSize,
                Priority = (TorrentFilePriority)(int)managerFile.Priority,
                IsPadFile = info.IsPadFile
            };

            siblings[fileName] = fileNode;
        }

        return roots.Values
            .OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase)
            .Select(BuildFileModel)
            .ToArray();
    }

    private static TorrentFileModel BuildFileModel(FileNodeBuilder node)
    {
        return new TorrentFileModel
        {
            Index = node.Index,
            Path = node.Path,
            Name = node.Name,
            Size = node.Size,
            Priority = node.Priority,
            IsDirectory = node.IsDirectory,
            IsPadFile = node.IsPadFile,
            Children = node.Children.Values
                .OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
                .Select(BuildFileModel)
                .ToArray()
        };
    }

    private sealed class FileNodeBuilder
    {
        public FileNodeBuilder(string name, string path, bool isDirectory)
        {
            Name = name;
            Path = path;
            IsDirectory = isDirectory;
        }

        public string Name { get; }

        public string Path { get; }

        public bool IsDirectory { get; }

        public int Index { get; init; } = -1;

        public long Size { get; set; }

        public TorrentFilePriority Priority { get; init; } = TorrentFilePriority.Normal;

        public bool IsPadFile { get; init; }

        public Dictionary<string, FileNodeBuilder> Children { get; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    private static TorrentListItemModel CreateTorrentListItem(TorrentManager manager)
    {
        TorrentStatus status = manager.GetCurrentStatus();
        TorrentMetadata metadata = manager.Info?.Metadata;

        long totalSize = metadata?.TotalSize ?? 0;
        string name = metadata?.Name ?? "Fetching metadata";
        string eta = GetEta(totalSize, status.BytesDownloaded, status.DownloadRate, status.Progress);

        return new TorrentListItemModel
        {
            InfoHash = manager.InfoHash,
            Name = name,
            TotalSize = totalSize,
            BytesDownloaded = status.BytesDownloaded,
            Progress = status.Progress,
            DownloadSpeed = status.DownloadRate,
            UploadSpeed = status.UploadRate,
            Eta = eta,
            Status = status.State.ToString(),
            Seeds = status.SeedCount,
            Peers = status.PeerCount
        };
    }

    private static string GetEta(long totalSize, long bytesDownloaded, long downloadRate, float progress)
    {
        if (progress >= 1 || totalSize <= 0 || downloadRate <= 0)
        {
            return "—";
        }

        long remainingBytes = Math.Max(0, totalSize - bytesDownloaded);
        TimeSpan eta = TimeSpan.FromSeconds((double)remainingBytes / downloadRate);

        if (eta.TotalDays >= 1)
        {
            return $"{(int)eta.TotalDays}d {eta.Hours:D2}h";
        }

        if (eta.TotalHours >= 1)
        {
            return $"{(int)eta.TotalHours}h {eta.Minutes:D2}m";
        }

        return $"{(int)eta.TotalMinutes}m {eta.Seconds:D2}s";
    }

    private static TorrentManager FindManager(TorrentClient client, string infoHash)
    {
        TorrentManager manager = client.ActiveTorrents.FirstOrDefault(
            torrent => string.Equals(torrent.InfoHash, infoHash, StringComparison.OrdinalIgnoreCase));

        return manager ?? throw new KeyNotFoundException($"Torrent '{infoHash}' is not attached to this session.");
    }

    private TorrentClient GetClient()
    {
        ObjectDisposedException.ThrowIf(_stopped || _client == null, this);
        return _client;
    }

    private static string GetAlertCategories(int category)
    {
        IEnumerable<AlertCategories> categories = Enum.GetValues(typeof(AlertCategories))
            .Cast<AlertCategories>()
            .Where(value =>
                value != AlertCategories.None &&
                value != AlertCategories.All &&
                (category & (int)value) != 0);

        string result = string.Join(", ", categories);

        return result.Length == 0 ? "Uncategorized" : result;
    }

    private void OnAlertRaised(object sender, SessionAlert alert)
    {
        string infoHash = alert switch
        {
            TorrentStatusAlert statusAlert => statusAlert.Subject.InfoHash,
            PeerAlert peerAlert => peerAlert.Subject.InfoHash,
            MetadataReceivedAlert metadataAlert => metadataAlert.Subject.InfoHash,
            TorrentRemovedAlert removedAlert => removedAlert.Subject.InfoHash,
            _ => string.Empty
        };

        string message = alert switch
        {
            TorrentStatusAlert statusAlert =>
                $"{statusAlert.OldState} → {statusAlert.NewState}: {statusAlert.Message}",
            PeerAlert peerAlert =>
                $"{peerAlert.AlertType} ({peerAlert.Address}): {peerAlert.Message}",
            PerformanceWarningAlert warningAlert =>
                $"{warningAlert.WarningCode}: {warningAlert.Message}",
            _ => alert.Message
        };

        _incomingAlerts.Writer.TryWrite(new TorrentActivityEventModel
        {
            Timestamp = alert.Timestamp,
            Type = alert.Type.ToString(),
            InfoHash = infoHash,
            Category = GetAlertCategories(alert.Category),
            Message = message ?? string.Empty
        });
    }
}
