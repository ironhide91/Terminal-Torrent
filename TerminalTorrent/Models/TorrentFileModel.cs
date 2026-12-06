using System;
using System.Collections.Generic;

namespace TerminalTorrent.Models;

internal sealed class TorrentFileModel
{
    public int Index { get; init; } = -1;

    public string Path { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public long Size { get; init; }

    public double Progress { get; init; }

    public TorrentFilePriority Priority { get; set; } = TorrentFilePriority.Normal;

    public bool IsDirectory { get; init; }

    public bool IsPadFile { get; init; }

    public IReadOnlyList<TorrentFileModel> Children { get; init; } = Array.Empty<TorrentFileModel>();
}
