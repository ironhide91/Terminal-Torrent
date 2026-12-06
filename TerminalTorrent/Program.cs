using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TerminalTorrent.Session;
using TerminalTorrent.Tui;

namespace TerminalTorrent;

internal static class Program
{
    private const string TorrentDirectory = @"C:\Users\alex\bt\tui";

    private static async Task Main()
    {
        Directory.CreateDirectory(TorrentDirectory);

        await using Session session = new(TorrentDirectory);

        await session.StartAsync(CancellationToken.None);

        try
        {
            LoadTorrentFiles(session);

            await TerminalTorrentTui.RunAsync(session);
        }
        finally
        {
            await session.StopAsync();
        }
    }

    private static void LoadTorrentFiles(Session session)
    {
        foreach (string torrentFilePath in Directory.EnumerateFiles(
            TorrentDirectory,
            "*.torrent",
            SearchOption.TopDirectoryOnly))
        {
            try
            {
                session.AddTorrent(torrentFilePath);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(
                    $"Could not load '{Path.GetFileName(torrentFilePath)}': {exception.Message}");
            }
        }
    }
}
