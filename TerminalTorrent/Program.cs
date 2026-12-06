using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TerminalTorrent.Session;
using TerminalTorrent.Tui;

namespace TerminalTorrent;

internal static class Program
{
    private static async Task Main()
    {
        string downloadPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "TerminalTorrent");

        await using Session session = new(downloadPath);

        await session.StartAsync(CancellationToken.None);

        try
        {
            TerminalTorrentTui.Run();
        }
        finally
        {
            await session.StopAsync();
        }
    }
}
