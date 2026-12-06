using System;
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

    public static async Task RunAsync(Session session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        TorrentListStateModel state = new();

        await AnsiConsole.Live(Render(state, 0))
            .StartAsync(async context =>
            {
                bool running = true;
                int alertCount = 0;

                while (running && !cancellationToken.IsCancellationRequested)
                {
                    while (session.TorrentSnapshots.TryRead(out var snapshot))
                    {
                        state.ApplySnapshot(snapshot);
                    }

                    while (session.Alerts.TryRead(out _))
                    {
                        alertCount++;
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
                                    state.MoveSelection(-1);
                                    break;
                                case ConsoleKey.DownArrow:
                                case ConsoleKey.J:
                                    state.MoveSelection(1);
                                    break;
                                case ConsoleKey.Q:
                                case ConsoleKey.Escape:
                                    running = false;
                                    break;
                            }
                        }
                    }

                    context.UpdateTarget(Render(state, alertCount));

                    if (running)
                    {
                        await Task.Delay(RenderInterval, cancellationToken);
                    }
                }
            });
    }

    private static IRenderable Render(TorrentListStateModel state, int alertCount)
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
            "[grey]↑/↓ or j/k[/] Navigate  [grey]q[/] Quit");

        return new Rows(header, table, footer);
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
