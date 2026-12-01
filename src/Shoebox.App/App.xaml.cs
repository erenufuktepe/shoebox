using System.Windows;
using System.Windows.Threading;
using Shoebox.App.Services;
using Shoebox.App.Thumbnails;
using Shoebox.App.ViewModels;
using Shoebox.Core;
using Shoebox.Core.Copying;
using Shoebox.Core.Places;
using Shoebox.Core.Settings;

namespace Shoebox.App;

public partial class App : Application
{
    private const int ThumbnailSize = 128;
    private const int ThumbnailsKept = 2000;

    private MainViewModel? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) AppLog.Error(ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error(args.Exception);
            args.SetObserved();
        };
        ShoeboxLog.Info += AppLog.Info;
        AppLog.Info("Shoebox started.");

        var store = new SettingsStore(SettingsStore.DefaultPath);
        var settings = store.Load();
        var service = Task.Run(() => new ShoeboxService(
            GeoNamesPlaceLookup.LoadEmbedded(settings.Options.PlaceRadiusKm),
            new Sha256FileHasher(settings.Options.BufferBytes),
            TimeProvider.System));

        _main = new MainViewModel(service, store, settings, new WpfDialogs(), new ThumbnailCache(ThumbnailSize, ThumbnailsKept));
        MainWindow = new MainWindow { DataContext = _main };
        MainWindow.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error(e.Exception);
        e.Handled = true;
        _main?.Messages.Error($"Something went wrong: {e.Exception.Message} (details in {AppLog.Folder})");
    }
}
