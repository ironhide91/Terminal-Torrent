using System.Globalization;
using TerminalTorrent.Models;

namespace TerminalTorrent.ViewModels;

internal sealed class TorrentRowViewModel
{
    private readonly TorrentListItemModel _model;

    public TorrentRowViewModel(TorrentListItemModel model)
    {
        _model = model;
    }

    public string InfoHash => _model.InfoHash;

    public string Name => _model.Name;

    public string Status => _model.Status;

    public string Eta => _model.Eta;

    public double ProgressValue => _model.Progress * 100;

    public string ProgressLabel => $"{_model.Progress:P1}";

    public string SizeLabel => FormatBytes(_model.TotalSize);

    public string DownloadedLabel => FormatBytes(_model.BytesDownloaded);

    public string DownloadLabel => $"{FormatBytes(_model.DownloadSpeed)}/s";

    public string UploadLabel => $"{FormatBytes(_model.UploadSpeed)}/s";

    public string PeerLabel => $"{_model.Seeds} / {_model.Peers}";

    public long DownloadSpeed => _model.DownloadSpeed;

    private static string FormatBytes(long value)
    {
        if (value < 0)
        {
            return "—";
        }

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
