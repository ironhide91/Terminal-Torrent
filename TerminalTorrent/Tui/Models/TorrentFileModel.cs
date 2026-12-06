using System;
using System.Collections.Generic;

namespace TerminalTorrent.Tui.Models;

internal sealed class TorrentFileModel
{
    public string Path { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public long Size { get; init; }

    public double Progress { get; init; }

    public int Priority { get; set; }

    public bool IsDirectory { get; init; }

    public IReadOnlyList<TorrentFileModel> Children { get; init; } = Array.Empty<TorrentFileModel>();
}
