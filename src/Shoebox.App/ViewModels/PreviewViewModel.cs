using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shoebox.App.Services;
using Shoebox.App.Thumbnails;
using Shoebox.Core.Reporting;
using Shoebox.Core.Session;

namespace Shoebox.App.ViewModels;

public sealed partial class PreviewViewModel(IDialogs dialogs, MessageBarViewModel messages, ThumbnailCache thumbnails)
    : ObservableObject
{
    private IReadOnlyList<ItemViewModel> _selectedItems = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSession), nameof(NotDownloadedText), nameof(HasNotDownloaded), nameof(ScanText))]
    private PreviewSession? _session;

    [ObservableProperty]
    private ICollectionView? _events;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoveTargets))]
    [NotifyCanExecuteChangedFor(nameof(RenamePlaceCommand))]
    private EventViewModel? _selectedEvent;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    private EventViewModel? _moveTarget;

    [ObservableProperty]
    private string? _summary;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenamePlaceCommand), nameof(MoveCommand), nameof(SetPlaceCommand), nameof(MarkAsScreenshotCommand))]
    private bool _isLocked;

    private IReadOnlyList<EventViewModel> _all = [];

    public bool HasSession => Session is not null;

    public bool HasNotDownloaded => Session?.NotDownloaded.Count > 0;

    public string NotDownloadedText => Session is null ? "" :
        $"Not downloaded yet: {Format.Count(Session.NotDownloaded.Count)} — right-click the folder → \"Always keep on this device\", then scan again.";

    public string ScanText
    {
        get
        {
            if (Session is null) return "";
            var byExtension = IgnoredFiles.ByExtension(Session.Ignored);
            return $"Scanned: {Format.Count(Session.Scanned)}   " +
                $"Ignored (not a photo or video): {Format.Count(Session.Ignored.Count)}" +
                (byExtension.Length == 0 ? "" : $" ({byExtension})") + "   " +
                $"Metadata unreadable: {Format.Count(Session.MetadataUnreadable)}";
        }
    }

    public IReadOnlyList<EventViewModel> MoveTargets =>
        _all.Where(e => !e.IsScreenshots && e != SelectedEvent).ToList();

    public string SelectionText => $"Selected: {Format.Count(_selectedItems.Count)}";

    public IReadOnlyList<ItemViewModel> SelectedItems
    {
        get => _selectedItems;
        set
        {
            _selectedItems = value;
            OnPropertyChanged(nameof(SelectionText));
            MoveCommand.NotifyCanExecuteChanged();
            SetPlaceCommand.NotifyCanExecuteChanged();
            MarkAsScreenshotCommand.NotifyCanExecuteChanged();
        }
    }

    public void Load(PreviewSession session)
    {
        thumbnails.Clear();
        Session = session;
        Rebuild(selectKey: null);
    }

    public void Clear()
    {
        thumbnails.Clear();
        Session = null;
        _all = [];
        Events = null;
        SelectedEvent = null;
        Summary = null;
    }

    [RelayCommand(CanExecute = nameof(CanRenamePlace))]
    private void RenamePlace()
    {
        var e = SelectedEvent!;
        var label = dialogs.Prompt("Rename place", "Place name (for example \"Istanbul, Türkiye\"):", e.PlaceLabel);
        if (string.IsNullOrWhiteSpace(label)) return;
        Edit(() => Session!.RenamePlace(e.Id!.Value, label.Trim()), e.Key);
    }

    private bool CanRenamePlace() => !IsLocked && SelectedEvent is { CanRename: true };

    [RelayCommand(CanExecute = nameof(CanMove))]
    private void Move()
    {
        var target = MoveTarget!;
        var paths = SelectedPaths();
        if (SelectedEvent!.IsScreenshots)
            Edit(() => Session!.MoveOutOfScreenshots(paths, target.Id!.Value), SelectedEvent.Key);
        else
            Edit(() => Session!.MoveItems(paths, target.Id!.Value), SelectedEvent.Key);
    }

    private bool CanMove() => HasSelection() && MoveTarget is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetPlace()
    {
        var label = dialogs.Prompt("Set place", "Place for the selected items (a new event):", null);
        if (string.IsNullOrWhiteSpace(label)) return;
        var paths = SelectedPaths();
        Guid? created = null;
        Edit(() => created = Session!.AssignPlace(paths, label.Trim()), SelectedEvent?.Key);
        if (created is { } id) Select(id.ToString());
    }

    [RelayCommand(CanExecute = nameof(CanMarkAsScreenshot))]
    private void MarkAsScreenshot()
    {
        var paths = SelectedPaths();
        Edit(() => Session!.MoveToScreenshots(paths), SelectedEvent?.Key);
    }

    private bool CanMarkAsScreenshot() => HasSelection() && SelectedEvent is { IsScreenshots: false };

    private bool HasSelection() => !IsLocked && Session is not null && _selectedItems.Count > 0;

    private List<string> SelectedPaths() => _selectedItems.Select(i => i.Path).ToList();

    private void Edit(Action change, string? selectKey)
    {
        try
        {
            change();
            messages.Clear();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            messages.Error(e.Message);
            return;
        }
        Rebuild(selectKey);
    }

    private void Rebuild(string? selectKey)
    {
        var session = Session!;
        var events = session.Result.Events.Select(e => EventViewModel.ForEvent(e, session, thumbnails));
        var screenshots = session.Result.ScreenshotsByYear
            .Select(p => EventViewModel.ForScreenshots(p.Key, p.Value, session, thumbnails));
        _all = events.Concat(screenshots).OrderBy(e => e.Year).ThenBy(e => e.IsScreenshots).ToList();

        var view = new ListCollectionView(_all.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(EventViewModel.Year)));
        Events = view;
        Summary = BuildSummary(session);
        MoveTarget = null;
        Select(selectKey);
        OnPropertyChanged(nameof(MoveTargets));
    }

    private void Select(string? key) =>
        SelectedEvent = _all.FirstOrDefault(e => e.Key == key) ?? _all.FirstOrDefault();

    private string BuildSummary(PreviewSession session)
    {
        var items = _all.SelectMany(e => e.Items).ToList();
        var onDrive = items.Count(i => i.IsOnDrive);
        var toCopy = items.Where(i => !i.IsOnDrive).Sum(i => i.Size);
        var cap = session.Options.CapBytes;
        return $"To copy: {Format.Count(items.Count - onDrive)} files · {Format.Bytes(toCopy)}   " +
            $"Already on drive: {Format.Count(onDrive)}   " +
            $"This run: {Format.Bytes(Math.Min(toCopy, cap))} of {Format.Bytes(cap)} cap";
    }
}
