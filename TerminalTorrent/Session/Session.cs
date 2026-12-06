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
    private readonly Channel<SessionAlert> _incomingAlerts;
    private readonly Channel<SessionAlert> _alerts;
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
        _config = config ?? new TorrentClientConfig();

        _incomingAlerts = Channel.CreateBounded<SessionAlert>(
            new BoundedChannelOptions(AlertBufferCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

        _alerts = Channel.CreateBounded<SessionAlert>(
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

    public ChannelReader<SessionAlert> Alerts => _alerts.Reader;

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
            while (_incomingAlerts.Reader.TryRead(out SessionAlert alert))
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

    private void OnAlertRaised(object sender, SessionAlert alert)
    {
        _incomingAlerts.Writer.TryWrite(alert);
    }
}
