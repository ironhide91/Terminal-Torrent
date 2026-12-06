using System;
using System.Collections.Generic;
using System.Linq;

namespace TerminalTorrent.Models;

internal sealed class TorrentFileTreeStateModel
{
    private const int DefaultWindowSize = 12;

    private readonly HashSet<string> _expandedPaths = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<TorrentFileModel> _roots = Array.Empty<TorrentFileModel>();
    private IReadOnlyList<TorrentFileTreeItemModel> _visibleItems = Array.Empty<TorrentFileTreeItemModel>();

    public int SelectedIndex { get; private set; }

    public int ItemCount => _visibleItems.Count;

    public int RootCount => _roots.Count;

    public TorrentFileModel SelectedFile =>
        _visibleItems.Count == 0 ? null : _visibleItems[SelectedIndex].File;

    public IReadOnlyList<TorrentFileTreeItemModel> GetWindow(int windowSize = DefaultWindowSize)
    {
        if (_visibleItems.Count <= windowSize)
        {
            return _visibleItems;
        }

        int start = Math.Clamp(SelectedIndex - (windowSize / 2), 0, _visibleItems.Count - windowSize);
        return _visibleItems.Skip(start).Take(windowSize).ToArray();
    }

    public int GetWindowStartIndex(int windowSize = DefaultWindowSize)
    {
        if (_visibleItems.Count <= windowSize)
        {
            return 0;
        }

        return Math.Clamp(SelectedIndex - (windowSize / 2), 0, _visibleItems.Count - windowSize);
    }

    public bool IsExpanded(TorrentFileModel file)
    {
        return file != null && _expandedPaths.Contains(file.Path);
    }

    public void SetFiles(IReadOnlyList<TorrentFileModel> roots)
    {
        _roots = roots ?? Array.Empty<TorrentFileModel>();
        _expandedPaths.Clear();

        foreach (TorrentFileModel root in _roots)
        {
            if (root.IsDirectory)
            {
                _expandedPaths.Add(root.Path);
            }
        }

        SelectedIndex = 0;
        RebuildVisibleItems();
    }

    public void MoveSelection(int offset)
    {
        if (_visibleItems.Count == 0)
        {
            SelectedIndex = 0;
            return;
        }

        SelectedIndex = Math.Clamp(SelectedIndex + offset, 0, _visibleItems.Count - 1);
    }

    public void ToggleSelectedDirectory()
    {
        TorrentFileModel selected = SelectedFile;

        if (selected == null || !selected.IsDirectory)
        {
            return;
        }

        if (!_expandedPaths.Add(selected.Path))
        {
            _expandedPaths.Remove(selected.Path);
        }

        RebuildVisibleItems();
    }

    public void CollapseSelectedDirectory()
    {
        TorrentFileModel selected = SelectedFile;

        if (selected == null || !selected.IsDirectory || !_expandedPaths.Remove(selected.Path))
        {
            return;
        }

        RebuildVisibleItems();
    }

    public void ExpandSelectedDirectory()
    {
        TorrentFileModel selected = SelectedFile;

        if (selected == null || !selected.IsDirectory || !_expandedPaths.Add(selected.Path))
        {
            return;
        }

        RebuildVisibleItems();
    }

    private void RebuildVisibleItems()
    {
        List<TorrentFileTreeItemModel> items = new();
        AddVisibleItems(_roots, 0, items);
        _visibleItems = items;

        if (_visibleItems.Count == 0)
        {
            SelectedIndex = 0;
        }
        else
        {
            SelectedIndex = Math.Clamp(SelectedIndex, 0, _visibleItems.Count - 1);
        }
    }

    private void AddVisibleItems(
        IReadOnlyList<TorrentFileModel> files,
        int depth,
        ICollection<TorrentFileTreeItemModel> items)
    {
        foreach (TorrentFileModel file in files)
        {
            items.Add(new TorrentFileTreeItemModel(file, depth));

            if (file.IsDirectory && _expandedPaths.Contains(file.Path))
            {
                AddVisibleItems(file.Children, depth + 1, items);
            }
        }
    }
}

internal sealed class TorrentFileTreeItemModel
{
    public TorrentFileTreeItemModel(TorrentFileModel file, int depth)
    {
        File = file;
        Depth = depth;
    }

    public TorrentFileModel File { get; }

    public int Depth { get; }
}
