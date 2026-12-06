using System;
using System.Collections.Generic;

namespace TerminalTorrent.Tui.Models;

internal sealed class TorrentTabModel
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<string> TrackerUrls { get; init; } = Array.Empty<string>();

    public bool IsSelected { get; set; }
}
