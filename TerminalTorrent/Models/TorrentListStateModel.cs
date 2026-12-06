using System;
using System.Collections.Generic;

namespace TerminalTorrent.Models;

internal sealed class TorrentListStateModel
{
    private IReadOnlyList<TorrentListItemModel> _torrents = Array.Empty<TorrentListItemModel>();

    public IReadOnlyList<TorrentListItemModel> Torrents => _torrents;

    public int SelectedIndex { get; private set; }

    public int TorrentCount => _torrents.Count;

    public TorrentListItemModel SelectedTorrent =>
        _torrents.Count == 0 ? null : _torrents[SelectedIndex];

    public void ApplySnapshot(IReadOnlyList<TorrentListItemModel> torrents)
    {
        _torrents = torrents ?? Array.Empty<TorrentListItemModel>();

        if (_torrents.Count == 0)
        {
            SelectedIndex = 0;
            return;
        }

        SelectedIndex = Math.Clamp(SelectedIndex, 0, _torrents.Count - 1);
    }

    public void MoveSelection(int offset)
    {
        if (_torrents.Count == 0)
        {
            SelectedIndex = 0;
            return;
        }

        SelectedIndex = Math.Clamp(SelectedIndex + offset, 0, _torrents.Count - 1);
    }
}
