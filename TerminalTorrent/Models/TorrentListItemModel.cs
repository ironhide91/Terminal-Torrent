namespace TerminalTorrent.Models;

internal sealed class TorrentListItemModel
{
    public string InfoHash { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public long TotalSize { get; init; }

    public long BytesDownloaded { get; init; }

    public double Progress { get; init; }

    public long DownloadSpeed { get; init; }

    public long UploadSpeed { get; init; }

    public string Eta { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public int Seeds { get; init; }

    public int Peers { get; init; }
}
