using CommunityToolkit.Mvvm.ComponentModel;
using Shoebox.Core.Copying;

namespace Shoebox.App.ViewModels;

public sealed partial class ProgressViewModel : ObservableObject
{
    private bool _active;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private string? _detail;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private bool _isIndeterminate;

    public void Start(string status)
    {
        _active = true;
        Status = status;
        Detail = null;
        Percent = 0;
        IsIndeterminate = true;
    }

    public void SetStatus(string status)
    {
        if (_active) Status = status;
    }

    public void Report(CopyProgress p)
    {
        if (!_active) return;
        IsIndeterminate = false;
        Percent = p.BytesTotal > 0 ? 100d * p.BytesDone / p.BytesTotal : 100d * p.FilesDone / Math.Max(1, p.FilesTotal);
        var left = p.BytesPerSecond > 0
            ? " · " + Format.Duration(TimeSpan.FromSeconds((p.BytesTotal - p.BytesDone) / p.BytesPerSecond)) + " left"
            : "";
        Detail = $"{Format.Count(p.FilesDone)} / {Format.Count(p.FilesTotal)} files · {Format.Rate(p.BytesPerSecond)}{left}";
    }

    public void Stop()
    {
        _active = false;
        Status = null;
        Detail = null;
        Percent = 0;
        IsIndeterminate = false;
    }
}
