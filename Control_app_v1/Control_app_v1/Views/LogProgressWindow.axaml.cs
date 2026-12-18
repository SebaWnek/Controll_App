using Avalonia.Controls;

namespace Control_app_v1.Views;

public partial class LogProgressWindow : Window
{
    private readonly int _total;
    private int _downloadedCount;
    private DateTime _lastProgressAt = DateTime.UtcNow;

    public LogProgressWindow() : this(1)
    {
    }

    public LogProgressWindow(int total)
    {
        if (total <= 0)
            throw new ArgumentOutOfRangeException(nameof(total));

        _total = total;
        InitializeComponent();
        DownloadProgressBar.Maximum = total;
        UpdateProgressText();
    }

    public int DownloadedCount => _downloadedCount;
    public DateTime LastProgressAt => _lastProgressAt;

    public void AddDownloaded(int count)
    {
        _downloadedCount += count;
        _lastProgressAt = DateTime.UtcNow;
        DownloadProgressBar.Value = Math.Min(_downloadedCount, _total);
        UpdateProgressText();
    }

    public void StartIdleTimer() => _lastProgressAt = DateTime.UtcNow;

    private void UpdateProgressText() =>
        DownloadProgressText.Text = $"{_downloadedCount} / {_total} entries downloaded";
}
