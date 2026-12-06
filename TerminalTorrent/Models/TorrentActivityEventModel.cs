namespace TerminalTorrent.Models;

internal sealed class TorrentActivityEventModel
{
    public System.DateTimeOffset Timestamp { get; init; }

    public string Type { get; init; } = string.Empty;

    public string InfoHash { get; init; } = string.Empty;

    public string Category { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;
}
