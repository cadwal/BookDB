using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BookDB.Contracts;
using BookDB.Mobile.Connection;
using BookDB.Mobile.Diagnostics;
using BookDB.Mobile.Identity;
using BookDB.Mobile.Pairing;
using BookDB.Mobile.Platform;
using BookDB.Mobile.Staging;
using BookDB.Mobile.Upload;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;

namespace BookDB.Mobile;

public partial class App : Application
{
    /// <summary>Set by the platform head before Avalonia starts, so the shared app can reach app-private
    /// storage and the barcode scanner.</summary>
    public static IMobilePlatform? Platform { get; set; }

    /// <summary>Set by the headless UI-test harness so app init loads the theme, resources and
    /// <see cref="ViewLocator"/> but stops short of composing the live shell, which needs a platform head.
    /// The tests build the screens they are rendering themselves.</summary>
    public static bool HeadlessTestMode { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (HeadlessTestMode)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        if (ApplicationLifetime is IActivityApplicationLifetime activities)
        {
            var shell = BuildShell();
            activities.MainViewFactory = MainViewFactory(shell);
            shell.StartConnectionHeartbeat();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Android can start a second activity while the first is alive (the app opened from its installer,
    /// then from its icon), and a view the first still holds cannot be shown by the second. So each activity gets
    /// its own view, over the one shell that keeps the page the user was on.</summary>
    public static Func<Control> MainViewFactory(MainViewModel shell) => () => new MainView { DataContext = shell };

    private static MainViewModel BuildShell()
    {
        var platform = Platform ?? throw new InvalidOperationException("App.Platform must be set by the head before startup.");

        // Lives as long as the process, so its file is closed by the process ending, not by anything here.
        var diagnostics = new CompanionDiagnostics(platform.AppDataDirectory, SettingsViewModel.CurrentAppVersion);
        var log = diagnostics.Logger;
        var identityStore = new FileIdentityStore(platform.AppDataDirectory);
        var channelFactory = new CompanionChannelFactory();
        var coordinator = new PairingCoordinator(channelFactory, identityStore, log);
        var connection = new ConnectionService(
            identityStore, channelFactory, new UdpDesktopLocator(log: log), log);
        var scanner = platform.CreateBarcodeScanner();
        var documentScanner = platform.CreateDocumentScanner();
        var captureProbe = platform.CreateCaptureAvailabilityProbe();
        var deviceSettings = platform.CreateDeviceSettings();
        var sharer = platform.CreateFileSharer();
        var packagedFiles = platform.CreatePackagedFiles();
        var staging = new FileStagingStore(platform.AppDataDirectory);
        var uploads = new UploadService(staging, connection);

        return new MainViewModel(identityStore, connection, new PageFactories
        {
            Pairing = navigator => new PairingViewModel(scanner, coordinator, deviceSettings, diagnostics, navigator),
            Hub = navigator => new HubViewModel(navigator, staging),
            Settings = navigator => new SettingsViewModel(connection, identityStore, navigator, diagnostics, sharer, packagedFiles),
            Browse = Browsing,
            Scan = Wizard,
            Batch = Tray,
        });

        PageViewModel Browsing(INavigator navigator) => BrowsingBy(navigator, author: null);

        PageViewModel BrowsingBy(INavigator navigator, PersonRef? author)
        {
            // The screen has nothing to show until the computer answers, so it starts asking on the way in.
            var page = new BrowseViewModel(
                connection, scanner, deviceSettings, (bookId, title) => OpenDetail(navigator, bookId, title),
                author: author);
            page.LoadCommand.Execute(null);
            return page;
        }

        void OpenDetail(INavigator navigator, int bookId, string title)
        {
            var page = new BookDetailViewModel(
                connection, bookId, title, person => navigator.NavigateTo(BrowsingBy(navigator, person)));
            page.LoadCommand.Execute(null);
            navigator.NavigateTo(page);
        }

        PageViewModel Wizard(INavigator navigator) => new IsbnScanViewModel(
            scanner, connection, staging, deviceSettings,
            (isbn, lookupAnswer) => navigator.NavigateTo(Builder(navigator, isbn, lookupAnswer: lookupAnswer)));

        PageViewModel Builder(
            INavigator navigator, string isbn, StagedBook? editing = null, string? lookupAnswer = null) =>
            new BookBuilderViewModel(isbn, documentScanner, captureProbe, connection, (book, action) =>
            {
                staging.Save(book);

                // Next book replaces the builder rather than stacking another screen per book; the other two
                // end the run — one straight into the sending, one at the tray it waits in.
                navigator.Replace(action switch
                {
                    StageAction.NextBook => Wizard(navigator),
                    StageAction.SendNow => Sending(navigator),
                    _ => Tray(navigator),
                });
            },
            editing,
            lookupAnswer);

        PageViewModel Tray(INavigator navigator) => new BatchTrayViewModel(
            staging, connection, navigator, item => Reopen(navigator, item), () => navigator.NavigateTo(Sending(navigator)));

        PageViewModel Sending(INavigator navigator)
        {
            // The screen starts working as soon as it is on: arriving here is the decision to send.
            var page = new UploadViewModel(staging, uploads, navigator);
            page.RunCommand.Execute(null);
            return page;
        }

        // Re-opening a staged book reads its covers back off disk, which is where they have been since it
        // was staged — the tray only ever holds thumbnails.
        PageViewModel Reopen(INavigator navigator, StagedItem item) => Builder(
            navigator,
            item.Isbn,
            new StagedBook
            {
                ClientItemId = item.ClientItemId,
                Isbn = item.Isbn,
                Images = [.. item.ImageTypes
                    .Select(type => (Type: type, Jpeg: staging.ReadImage(item.ClientItemId, type)))
                    .Where(image => image.Jpeg is not null)
                    .Select(image => new StagedImage { Type = image.Type, Jpeg = image.Jpeg! })],
            });
    }
}
