using Spectre.Console;

namespace TerminalTorrent.Tui;

internal static class TerminalTorrentTui
{
    public static void Run()
    {
        AnsiConsole.MarkupLine("[bold cyan]Terminal Torrent[/]");
        AnsiConsole.MarkupLine("BitTorrent, right in your terminal.");
    }
}
