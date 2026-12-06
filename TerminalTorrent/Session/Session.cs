using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using csdl;
using csdl.Alerts;

namespace TerminalTorrent.Session;

internal sealed class Session : IAsyncDisposable
{
    private const int AlertBufferCapacity = 4096;

    private readonly object _syncRoot = new();
    private readonly TorrentClientConfig _config;
    private readonly Channel<SessionAlert> _alerts;
    private readonly string _downloadPath;

    private TorrentClient _client;
    private bool _started;
    private bool _stopped;

    public Session(string downloadPath, TorrentClientConfig config = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadPath);

        _downloadPath = downloadPath;
        _config = config ?? new TorrentClientConfig();

        _alerts = Channel.CreateBounded<SessionAlert>(
            new BoundedChannelOptions(AlertBufferCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });
    }

    public ChannelReader<SessionAlert> Alerts => _alerts.Reader;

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
            _started = true;
        }

        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        lock (_syncRoot)
        {
            if (_stopped)
            {
                return Task.CompletedTask;
            }

            _stopped = true;

            if (_client != null)
            {
                _client.AlertRaised -= OnAlertRaised;
                _client.Dispose();
                _client = null;
            }

            _alerts.Writer.TryComplete();
        }

        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        return new ValueTask(StopAsync());
    }

    private void OnAlertRaised(object sender, SessionAlert alert)
    {
        _alerts.Writer.TryWrite(alert);
    }
}
