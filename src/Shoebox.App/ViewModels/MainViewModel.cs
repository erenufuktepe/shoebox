using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shoebox.App.Services;
using Shoebox.App.Thumbnails;
using Shoebox.Core;
using Shoebox.Core.Copying;
using Shoebox.Core.Planning;
using Shoebox.Core.Reporting;
using Shoebox.Core.Settings;

namespace Shoebox.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly Task<ShoeboxService> _service;
    private readonly SettingsStore _store;
    private readonly IDialogs _dialogs;
    private ShoeboxSettings _settings;
    private CancellationTokenSource? _running;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    private string? _source;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(VerifyDriveCommand))]
    private string? _target;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(CopyCommand), nameof(VerifyDriveCommand), nameof(CancelCommand),
        nameof(BrowseSourceCommand), nameof(BrowseTargetCommand))]
    private bool _isBusy;

    public MainViewModel(
        Task<ShoeboxService> service, SettingsStore store, ShoeboxSettings settings, IDialogs dialogs, ThumbnailCache thumbnails)
    {
        _service = service;
        _store = store;
        _settings = settings;
        _dialogs = dialogs;
        _source = settings.Source;
        _target = settings.Target;
        Preview = new PreviewViewModel(dialogs, Messages, thumbnails);
        Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewViewModel.Session)) CopyCommand.NotifyCanExecuteChanged();
        };
    }

    public MessageBarViewModel Messages { get; } = new();

    public ProgressViewModel Progress { get; } = new();

    public PreviewViewModel Preview { get; }

    partial void OnIsBusyChanged(bool value) => Preview.IsLocked = value;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void BrowseSource()
    {
        var picked = _dialogs.PickFolder("Choose the iCloud Photos folder", Source);
        if (picked is not null) Source = picked;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void BrowseTarget()
    {
        var picked = _dialogs.PickFolder("Choose the folder on the external drive", Target);
        if (picked is not null) Target = picked;
    }

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task Scan() => RunAsync("Scanning…", async ct =>
    {
        var service = await _service;
        var status = new Progress<string>(Progress.SetStatus);
        var session = await service.ScanAsync(Source!, Target!, _settings.Options, status, ct);
        Preview.Load(session);
        _settings = _settings with { Source = session.Source, Target = session.Target };
        var settings = _settings;
        await Task.Run(() => _store.Save(settings), CancellationToken.None);
    });

    private bool CanScan() => IsIdle() && !string.IsNullOrWhiteSpace(Source) && !string.IsNullOrWhiteSpace(Target);

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private Task Copy() => RunAsync("Planning…", async ct =>
    {
        var service = await _service;
        var session = Preview.Session!;
        var (plan, warning) = await service.PlanAsync(session, ct);
        if (plan.Jobs.Count == 0)
        {
            Messages.Info("Nothing to copy: everything downloaded is already on the drive.");
            return;
        }
        if (!_dialogs.Confirm("Copy to the drive", CopyConfirmation.Text(plan, warning, session.Target)))
            return;

        Progress.SetStatus("Copying…");
        var started = DateTime.Now;
        var summary = await service.CopyAsync(plan, session, new Progress<CopyProgress>(Progress.Report), ct);
        Preview.Clear();
        Messages.Info("Copy finished. Scan again to see what is left.");
        _dialogs.ShowReport("Copy finished", RunReport.Format(summary), LatestReport(session.Target, started));
    });

    private bool CanCopy() => IsIdle() && Preview.Session is not null;

    [RelayCommand(CanExecute = nameof(CanVerifyDrive))]
    private Task VerifyDrive() => RunAsync("Verifying the drive…", async ct =>
    {
        var service = await _service;
        var target = Target!;
        var bad = await service.VerifyDriveAsync(target, new Progress<CopyProgress>(Progress.Report), ct);
        _dialogs.ShowReport("Verify drive", VerifyText(bad.Select(f => f.RelativePath).ToList()), null);
    });

    private bool CanVerifyDrive() => IsIdle() && !string.IsNullOrWhiteSpace(Target);

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _running?.Cancel();

    [RelayCommand]
    private void About() => _dialogs.ShowAbout();

    private bool IsIdle() => !IsBusy;

    private async Task RunAsync(string status, Func<CancellationToken, Task> work)
    {
        using var running = new CancellationTokenSource();
        _running = running;
        IsBusy = true;
        Messages.Clear();
        Progress.Start(status);
        try
        {
            await work(running.Token);
        }
        catch (OperationCanceledException)
        {
            Messages.Info("Cancelled");
        }
        catch (Exception e)
        {
            AppLog.Error(e);
            Messages.Error(e.Message);
        }
        finally
        {
            _running = null;
            Progress.Stop();
            IsBusy = false;
        }
    }

    private static string VerifyText(IReadOnlyList<string> bad)
    {
        if (bad.Count == 0)
            return "Every file Shoebox copied to this drive still matches its checksum.";

        return $"{Format.Count(bad.Count)} file(s) on the drive no longer match what Shoebox copied." + Environment.NewLine +
            "They are left on the drive (Shoebox never deletes on the drive) and will be copied again " +
            "as \"name (2)\" on the next run. You can delete the bad ones by hand." + Environment.NewLine +
            Environment.NewLine + string.Join(Environment.NewLine, bad);
    }

    private static string? LatestReport(string target, DateTime since)
    {
        var folder = Path.Combine(target, ".shoebox", "runs");
        if (!Directory.Exists(folder)) return null;
        return new DirectoryInfo(folder).EnumerateFiles("*.txt")
            .Where(f => f.LastWriteTime >= since.AddSeconds(-2))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => f.FullName)
            .FirstOrDefault();
    }
}
