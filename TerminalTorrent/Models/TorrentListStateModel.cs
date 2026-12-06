using System;
using System.Collections.Generic;

namespace TerminalTorrent.Models;

internal sealed class TorrentListStateModel
{
    private IReadOnlyList<TorrentListItemModel> _torrents = Array.Empty<TorrentListItemModel>();
    private string _selectedInfoHash = string.Empty;

    public IReadOnlyList<TorrentListItemModel> Torrents => _torrents;

    public int SelectedIndex { get; private set; }

    public int TorrentCount => _torrents.Count;

    public TorrentDetailsTab SelectedDetailsTab { get; private set; }

    public TorrentListItemModel SelectedTorrent =>
        _torrents.Count == 0 ? null : _torrents[SelectedIndex];

    public void ApplySnapshot(IReadOnlyList<TorrentListItemModel> torrents)
    {
        _torrents = torrents ?? Array.Empty<TorrentListItemModel>();

        if (_torrents.Count == 0)
        {
            SelectedIndex = 0;
            _selectedInfoHash = string.Empty;
            return;
        }

        if (!string.IsNullOrEmpty(_selectedInfoHash))
        {
            for (int index = 0; index < _torrents.Count; index++)
            {
                if (string.Equals(_torrents[index].InfoHash, _selectedInfoHash, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedIndex = index;
                    return;
                }
            }
        }

        SelectedIndex = Math.Clamp(SelectedIndex, 0, _torrents.Count - 1);
        _selectedInfoHash = _torrents[SelectedIndex].InfoHash;
    }

    public void MoveSelection(int offset)
    {
        if (_torrents.Count == 0)
        {
            SelectedIndex = 0;
            _selectedInfoHash = string.Empty;
            return;
        }

        SelectedIndex = Math.Clamp(SelectedIndex + offset, 0, _torrents.Count - 1);
        _selectedInfoHash = _torrents[SelectedIndex].InfoHash;
    }

    public void SelectDetailsTab(TorrentDetailsTab tab)
    {
        SelectedDetailsTab = tab;
    }

    public void MoveDetailsTab(int offset)
    {
        int tabCount = Enum.GetValues<TorrentDetailsTab>().Length;
        int selectedIndex = (int)SelectedDetailsTab;
        int nextIndex = Math.Clamp(selectedIndex + offset, 0, tabCount - 1);

        SelectedDetailsTab = (TorrentDetailsTab)nextIndex;
    }
}
