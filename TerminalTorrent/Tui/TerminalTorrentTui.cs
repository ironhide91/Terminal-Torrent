using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spectre.Console;
using Spectre.Console.Rendering;
using TerminalTorrent.Models;
using TerminalTorrent.Session;

namespace TerminalTorrent.Tui;

internal static class TerminalTorrentTui
{
    private static readonly TimeSpan RenderInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan EmptyFileRefreshInterval = TimeSpan.FromSeconds(1);

    public static async Task RunAsync(Session session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        TorrentListStateModel state = new();
        TorrentFileTreeStateModel fileTree = new();
        List<TorrentActivityEventModel> activityEvents = new();

        await AnsiConsole.Live(Render(state, fileTree, activityEvents, 0))
            .StartAsync(async context =>
            {
                bool running = true;
                int alertCount = 0;
                string fileInfoHash = string.Empty;
                DateTime lastFileRefresh = DateTime.MinValue;

                while (running && !cancellationToken.IsCancellationRequested)
                {
                    while (session.TorrentSnapshots.TryRead(out var snapshot))
                    {
                        state.ApplySnapshot(snapshot);
                    }

                    while (session.Alerts.TryRead(out TorrentActivityEventModel activityEvent))
                    {
                        activityEvents.Add(activityEvent);
                        alertCount++;

                        if (activityEvents.Count > 200)
                        {
                            activityEvents.RemoveAt(0);
                        }
                    }

                    TorrentListItemModel selectedTorrent = state.SelectedTorrent;

                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files && selectedTorrent != null)
                    {
                        bool selectionChanged = !string.Equals(
                            fileInfoHash,
                            selectedTorrent.InfoHash,
                            StringComparison.OrdinalIgnoreCase);

                        bool metadataMayHaveArrived = fileTree.RootCount == 0 &&
                            DateTime.UtcNow - lastFileRefresh >= EmptyFileRefreshInterval;

                        if (selectionChanged || metadataMayHaveArrived)
                        {
                            fileTree.SetFiles(session.GetTorrentFiles(selectedTorrent.InfoHash));
                            fileInfoHash = selectedTorrent.InfoHash;
                            lastFileRefresh = DateTime.UtcNow;
                        }
                    }

                    if (!Console.IsInputRedirected)
                    {
                        while (Console.KeyAvailable)
                        {
                            ConsoleKeyInfo key = Console.ReadKey(true);

                            switch (key.Key)
                            {
                                case ConsoleKey.UpArrow:
                                case ConsoleKey.K:
                                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files)
                                    {
                                        fileTree.MoveSelection(-1);
                                    }
                                    else
                                    {
                                        state.MoveSelection(-1);
                                    }

                                    break;

                                case ConsoleKey.DownArrow:
                                case ConsoleKey.J:
                                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files)
                                    {
                                        fileTree.MoveSelection(1);
                                    }
                                    else
                                    {
                                        state.MoveSelection(1);
                                    }

                                    break;

                                case ConsoleKey.LeftArrow:
                                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files)
                                    {
                                        fileTree.CollapseSelectedDirectory();
                                    }
                                    else
                                    {
                                        state.MoveDetailsTab(-1);
                                    }

                                    break;

                                case ConsoleKey.RightArrow:
                                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files)
                                    {
                                        fileTree.ExpandSelectedDirectory();
                                    }
                                    else
                                    {
                                        state.MoveDetailsTab(1);
                                    }

                                    break;

                                case ConsoleKey.Enter:
                                case ConsoleKey.Spacebar:
                                    if (state.SelectedDetailsTab == TorrentDetailsTab.Files)
                                    {
                                        fileTree.ToggleSelectedDirectory();
                                    }

                                    break;

                                case ConsoleKey.D1:
                                case ConsoleKey.NumPad1:
                                    state.SelectDetailsTab(TorrentDetailsTab.Overview);
                                    break;

                                case ConsoleKey.D2:
                                case ConsoleKey.NumPad2:
                                    state.SelectDetailsTab(TorrentDetailsTab.Files);
                                    break;

                                case ConsoleKey.D3:
                                case ConsoleKey.NumPad3:
                                    state.SelectDetailsTab(TorrentDetailsTab.Peers);
                                    break;

                                case ConsoleKey.D4:
                                case ConsoleKey.NumPad4:
                                    state.SelectDetailsTab(TorrentDetailsTab.Trackers);
                                    break;

                                case ConsoleKey.D5:
                                case ConsoleKey.NumPad5:
                                    state.SelectDetailsTab(TorrentDetailsTab.Pieces);
                                    break;

                                case ConsoleKey.D6:
                                case ConsoleKey.NumPad6:
                                    state.SelectDetailsTab(TorrentDetailsTab.Activity);
                                    break;

                                case ConsoleKey.D:
                                    SetSelectedFilePriority(session, state, fileTree, TorrentFilePriority.DoNotDownload);
                                    break;

                                case ConsoleKey.L:
                                    SetSelectedFilePriority(session, state, fileTree, TorrentFilePriority.Low);
                                    break;

                                case ConsoleKey.N:
                                    SetSelectedFilePriority(session, state, fileTree, TorrentFilePriority.Normal);
                                    break;

                                case ConsoleKey.H:
                                    SetSelectedFilePriority(session, state, fileTree, TorrentFilePriority.High);
                                    break;

                                case ConsoleKey.Q:
                                case ConsoleKey.Escape:
                                    running = false;
                                    break;
                            }
                        }
                    }

                    context.UpdateTarget(Render(state, fileTree, activityEvents, alertCount));

                    if (running)
                    {
                        await Task.Delay(RenderInterval, cancellationToken);
                    }
                }
            });
    }

    private static void SetSelectedFilePriority(
        Session session,
        TorrentListStateModel state,
        TorrentFileTreeStateModel fileTree,
        TorrentFilePriority priority)
    {
        if (state.SelectedDetailsTab != TorrentDetailsTab.Files ||
            state.SelectedTorrent == null ||
            fileTree.SelectedFile == null ||
            fileTree.SelectedFile.IsDirectory)
        {
            return;
        }

        session.SetFilePriority(
            state.SelectedTorrent.InfoHash,
            fileTree.SelectedFile.Index,
            priority);

        fileTree.SetFiles(session.GetTorrentFiles(state.SelectedTorrent.InfoHash));
    }

    private static IRenderable Render(
        TorrentListStateModel state,
        TorrentFileTreeStateModel fileTree,
        IReadOnlyList<TorrentActivityEventModel> activityEvents,
        int alertCount)
    {
        Table table = new()
        {
            Border = TableBorder.Rounded,
            Expand = true,
            ShowRowSeparators = false
        };

        table.AddColumn(" ");
        table.AddColumn("Torrent");
        table.AddColumn(new TableColumn("Size") { Alignment = Justify.Right });
        table.AddColumn(new TableColumn("Progress") { Alignment = Justify.Right });
        table.AddColumn(new TableColumn("Download") { Alignment = Justify.Right });
        table.AddColumn(new TableColumn("Upload") { Alignment = Justify.Right });
        table.AddColumn(new TableColumn("Peers") { Alignment = Justify.Right });
        table.AddColumn(new TableColumn("ETA") { Alignment = Justify.Right });
        table.AddColumn("Status");

        if (state.TorrentCount == 0)
        {
            table.AddRow(
                new Markup(" "),
                new Markup("[grey]No torrents yet[/]"),
                new Markup("—"),
                new Markup("—"),
                new Markup("—"),
                new Markup("—"),
                new Markup("—"),
                new Markup("—"),
                new Markup("[grey]Idle[/]"));
        }
        else
        {
            for (int index = 0; index < state.Torrents.Count; index++)
            {
                TorrentListItemModel torrent = state.Torrents[index];
                bool selected = index == state.SelectedIndex;
                string marker = selected ? "[cyan]>[/]" : " ";
                string name = Markup.Escape(torrent.Name);
                string status = Markup.Escape(torrent.Status);

                table.AddRow(
                    new Markup(marker),
                    new Markup(selected ? $"[bold cyan]{name}[/]" : name),
                    new Markup(FormatBytes(torrent.TotalSize)),
                    new Markup($"{torrent.Progress:P1}"),
                    new Markup($"{FormatBytes(torrent.DownloadSpeed)}/s"),
                    new Markup($"{FormatBytes(torrent.UploadSpeed)}/s"),
                    new Markup($"{torrent.Seeds}/{torrent.Peers}"),
                    new Markup(Markup.Escape(torrent.Eta)),
                    new Markup(selected ? $"[cyan]{status}[/]" : status));
            }
        }

        Panel header = new(
            new Markup("[bold cyan]Terminal Torrent[/]  [grey]BitTorrent, right in your terminal.[/]"))
        {
            Border = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };

        string selection = state.SelectedTorrent == null
            ? "No torrent selected"
            : $"Selected: {Markup.Escape(state.SelectedTorrent.Name)}";

        Markup footer = new(
            $"[grey]{selection}[/]  [grey]│[/] [grey]{state.TorrentCount} torrents[/]  [grey]│[/] [grey]{alertCount} alerts[/]\n" +
            "[grey]↑/↓ or j/k[/] Navigate  [grey]←/→[/] Folders  [grey]1-6[/] Tabs  [grey]q[/] Quit");

        return new Rows(header, table, RenderDetails(state, fileTree, activityEvents), footer);
    }

    private static IRenderable RenderDetails(
        TorrentListStateModel state,
        TorrentFileTreeStateModel fileTree,
        IReadOnlyList<TorrentActivityEventModel> activityEvents)
    {
        string[] tabNames = { "Overview", "Files", "Peers", "Trackers", "Pieces", "Activity" };
        string tabs = string.Join(
            "  ",
            tabNames.Select((name, index) =>
                index == (int)state.SelectedDetailsTab
                    ? $"[bold cyan][[{index + 1} {name}]][/]"
                    : $"[grey][[{index + 1} {name}]][/]"
            ));

        IRenderable content = state.SelectedDetailsTab switch
        {
            TorrentDetailsTab.Overview => RenderOverview(state.SelectedTorrent),
            TorrentDetailsTab.Files => RenderFiles(fileTree),
            TorrentDetailsTab.Peers => RenderPeers(state.SelectedTorrent, activityEvents),
            TorrentDetailsTab.Trackers => RenderTrackers(activityEvents),
            TorrentDetailsTab.Pieces => RenderPlaceholder("Piece availability will appear here."),
            TorrentDetailsTab.Activity => RenderActivity(activityEvents),
            _ => RenderPlaceholder("Select a details tab.")
        };

        return new Panel(new Rows(new Markup(tabs), new Rule(), content))
        {
            Header = new PanelHeader("Torrent details"),
            Border = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };
    }

    private static IRenderable RenderOverview(TorrentListItemModel torrent)
    {
        if (torrent == null)
        {
            return RenderPlaceholder("Select a torrent to view its details.");
        }

        Table details = new()
        {
            Border = TableBorder.None,
            Expand = true,
            ShowHeaders = false
        };

        details.AddColumn("Property");
        details.AddColumn("Value");
        details.AddRow("Name", Markup.Escape(torrent.Name));
        details.AddRow("Info hash", Markup.Escape(torrent.InfoHash));
        details.AddRow("Size", FormatBytes(torrent.TotalSize));
        details.AddRow("Downloaded", FormatBytes(torrent.BytesDownloaded));
        details.AddRow("Progress", $"{torrent.Progress:P2}");
        details.AddRow("Download / Upload", $"{FormatBytes(torrent.DownloadSpeed)}/s  /  {FormatBytes(torrent.UploadSpeed)}/s");
        details.AddRow("Seeds / Peers", $"{torrent.Seeds} / {torrent.Peers}");
        details.AddRow("Status", Markup.Escape(torrent.Status));

        return details;
    }

    private static IRenderable RenderFiles(TorrentFileTreeStateModel fileTree)
    {
        if (fileTree.RootCount == 0)
        {
            return RenderPlaceholder("Waiting for torrent metadata or no files are available yet.");
        }

        Table files = new()
        {
            Border = TableBorder.None,
            Expand = true,
            ShowHeaders = true
        };

        files.AddColumn("Name");
        files.AddColumn(new TableColumn("Size") { Alignment = Justify.Right });
        files.AddColumn(new TableColumn("Priority") { Alignment = Justify.Right });

        IReadOnlyList<TorrentFileTreeItemModel> window = fileTree.GetWindow();
        int startIndex = fileTree.GetWindowStartIndex();

        for (int index = 0; index < window.Count; index++)
        {
            TorrentFileTreeItemModel item = window[index];
            TorrentFileModel file = item.File;
            bool selected = startIndex + index == fileTree.SelectedIndex;
            string indentation = new(' ', item.Depth * 2);
            string marker = file.IsDirectory
                ? fileTree.IsExpanded(file) ? "[-]" : "[+]"
                : file.IsPadFile ? "[pad]" : " •";
            string name = Markup.Escape($"{indentation}{marker} {file.Name}");
            string priority = file.IsDirectory ? "—" : GetPriorityLabel(file.Priority);
            string nameMarkup = selected ? $"[bold cyan]{name}[/]" : name;

            files.AddRow(
                new Markup(nameMarkup),
                new Markup(FormatBytes(file.Size)),
                new Markup(priority));
        }

        string range = $"Showing {startIndex + 1}-{startIndex + window.Count} of {fileTree.ItemCount}";
        Markup hint = new(
            $"[grey]{range}  │  ↑/↓ select  ←/→ collapse/expand  Enter toggle  D/L/N/H set priority[/]");

        return new Rows(files, hint);
    }

    private static IRenderable RenderPeers(
        TorrentListItemModel torrent,
        IReadOnlyList<TorrentActivityEventModel> activityEvents)
    {
        if (torrent == null)
        {
            return RenderPlaceholder("Select a torrent to view peer activity.");
        }

        TorrentActivityEventModel[] peerEvents = activityEvents
            .Where(item =>
                item.Type == "Peer" &&
                string.Equals(item.InfoHash, torrent.InfoHash, StringComparison.OrdinalIgnoreCase))
            .Reverse()
            .Take(8)
            .ToArray();

        if (peerEvents.Length == 0)
        {
            return RenderPlaceholder("No peer events recorded for this torrent yet.");
        }

        Table peers = new()
        {
            Border = TableBorder.None,
            Expand = true,
            ShowRowSeparators = true
        };

        peers.AddColumn("Time");
        peers.AddColumn("Peer event");

        foreach (TorrentActivityEventModel item in peerEvents)
        {
            peers.AddRow(
                item.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Markup.Escape(item.Message));
        }

        return new Rows(
            peers,
            new Markup("[grey]Recent peer events, not a snapshot of currently connected peers[/]"));
    }

    private static IRenderable RenderTrackers(IReadOnlyList<TorrentActivityEventModel> activityEvents)
    {
        TorrentActivityEventModel[] trackerEvents = activityEvents
            .Where(item => item.Category.Contains("Tracker", StringComparison.Ordinal))
            .Reverse()
            .Take(8)
            .ToArray();

        if (trackerEvents.Length == 0)
        {
            return RenderPlaceholder("No tracker events recorded yet.");
        }

        Table trackers = new()
        {
            Border = TableBorder.None,
            Expand = true,
            ShowRowSeparators = true
        };

        trackers.AddColumn("Time");
        trackers.AddColumn("Torrent");
        trackers.AddColumn("Tracker event");

        foreach (TorrentActivityEventModel item in trackerEvents)
        {
            string torrent = item.InfoHash.Length > 12
                ? item.InfoHash[..12]
                : item.InfoHash;

            trackers.AddRow(
                item.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Markup.Escape(torrent.Length == 0 ? "Session" : torrent),
                Markup.Escape(item.Message));
        }

        return new Rows(
            trackers,
            new Markup("[grey]Tracker alerts from the session; full tracker status is not exposed by csdl yet[/]"));
    }

    private static IRenderable RenderActivity(IReadOnlyList<TorrentActivityEventModel> activityEvents)
    {
        if (activityEvents.Count == 0)
        {
            return RenderPlaceholder("Waiting for torrent activity.");
        }

        Table activity = new()
        {
            Border = TableBorder.None,
            Expand = true,
            ShowRowSeparators = true
        };

        activity.AddColumn("Time");
        activity.AddColumn("Event");
        activity.AddColumn("Torrent");
        activity.AddColumn("Message");

        int startIndex = Math.Max(0, activityEvents.Count - 8);

        for (int index = activityEvents.Count - 1; index >= startIndex; index--)
        {
            TorrentActivityEventModel item = activityEvents[index];
            string torrent = item.InfoHash.Length > 12
                ? item.InfoHash[..12]
                : item.InfoHash;

            activity.AddRow(
                item.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Markup.Escape(item.Type),
                Markup.Escape(torrent.Length == 0 ? "Session" : torrent),
                Markup.Escape(item.Message));
        }

        return new Rows(
            activity,
            new Markup($"[grey]Showing latest {activityEvents.Count - startIndex} events  │  {activityEvents.Count} retained[/]"));
    }

    private static IRenderable RenderPlaceholder(string message)
    {
        return new Markup($"[grey]{Markup.Escape(message)}[/]");
    }

    private static string GetPriorityLabel(TorrentFilePriority priority)
    {
        return priority switch
        {
            TorrentFilePriority.DoNotDownload => "Do not download",
            TorrentFilePriority.Low => "Low",
            TorrentFilePriority.Normal => "Normal",
            TorrentFilePriority.High => "High",
            _ => "Unknown"
        };
    }

    private static string FormatBytes(long value)
    {
        if (value < 0)
        {
            return "—";
        }

        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double size = value;
        int unit = 0;

        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size.ToString(unit == 0 ? "0" : "0.0", CultureInfo.InvariantCulture)} {units[unit]}";
    }
}
