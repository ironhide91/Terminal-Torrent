using Spectre.Console;

namespace TerminalTorrent;

internal static class Program
{
    private static void Main()
    {
        AnsiConsole.MarkupLine("[bold cyan]Terminal Torrent[/]");
        AnsiConsole.MarkupLine("BitTorrent, right in your terminal.");
    }
}
