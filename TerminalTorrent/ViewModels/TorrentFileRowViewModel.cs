using System.Globalization;
using TerminalTorrent.Models;

namespace TerminalTorrent.ViewModels;

internal sealed class TorrentFileRowViewModel
{
    public TorrentFileRowViewModel(TorrentFileModel file, int depth)
    {
        File = file;
        Depth = depth;
    }

    public TorrentFileModel File { get; }

    public int Depth { get; }

    public string DisplayName => $"{new string(' ', Depth * 3)}{(File.IsDirectory ? "▸ " : "• ")}{File.Name}";

    public string SizeLabel => FormatBytes(File.Size);

    public string PriorityLabel => File.IsDirectory ? "—" : File.Priority.ToString();

    private static string FormatBytes(long value)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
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
