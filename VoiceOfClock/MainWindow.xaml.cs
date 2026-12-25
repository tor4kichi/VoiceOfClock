using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Helpers;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Services;

namespace VoiceOfClock;

public sealed partial class MainWindow : Window
{
    private readonly ApplicationSettings _applicationSettings;
    private readonly TaskCompletionSource<AppShell> _appShellReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private AppShell? _appShell;
    private Type? _pendingPageType;
    private bool _initializationStarted;
    private bool _closingConfirmed;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        _applicationSettings = Ioc.Default.GetRequiredService<ApplicationSettings>();
        Title = SystemInformation.Instance.ApplicationName;
        ExtendsContentIntoTitleBar = true;
        ApplyContentTheme((FrameworkElement)Content!);

        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }
        else if (DesktopAcrylicController.IsSupported())
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }

        Activated += MainWindow_Activated;
        AppWindow.Closing += AppWindow_Closing;
    }

    private void ApplyContentTheme(FrameworkElement root)
    {
        root.RequestedTheme = _applicationSettings.Theme switch
        {
            Core.Models.ApplicationTheme.Default => ElementTheme.Default,
            Core.Models.ApplicationTheme.Dark => ElementTheme.Dark,
            Core.Models.ApplicationTheme.Light => ElementTheme.Light,
        };
        root.ActualThemeChanged += (_, _) => UpdateTitleBarTheme(root);
        UpdateTitleBarTheme(root);
    }

    private void UpdateTitleBarTheme(FrameworkElement root)
    {
        AppWindow.TitleBar.PreferredTheme = root.ActualTheme switch
        {
            ElementTheme.Dark => TitleBarTheme.Dark,
            ElementTheme.Light => TitleBarTheme.Light,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    private async void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (!_initializationStarted || args.WindowActivationState == WindowActivationState.Deactivated)
        {
            return;
        }

        var minimumNextCheckTicks = DateTimeOffset.UtcNow.UtcDateTime.Ticks - TimeSpan.FromDays(1).Ticks;
        if (_applicationSettings.LastStoreAppUpdateCheckUtcTicks > minimumNextCheckTicks)
        {
            return;
        }

        await CheckForStoreUpdateAsync(showResult: false);
    }

    public async Task LoadInitialPageAsync(Type? pageType = null)
    {
        var appShell = new AppShell();
        var initialPageType = _pendingPageType ?? pageType ?? typeof(Views.OneShotTimerPage);
        _appShell = appShell;
        ApplyContentTheme(appShell);
        Content = appShell;
        SetTitleBar(appShell.TitleBarDraggableArea);
        _appShellReady.TrySetResult(appShell);
        _initializationStarted = true;
        appShell.Initialize(initialPageType);

        //_ = appShell.StoreLisenceService.EnsureInitializeAsync();
        _ = appShell.CheckForStoreUpdateAsync(showResult: false);
    }

    public bool IsPageLoaded => _appShell?.IsPageLoaded ?? false;

    public void NavigateFirstPage()
    {
        Navigate(typeof(Views.OneShotTimerPage), null);
    }

    public void Navigate(Type pageType, object? argument)
    {
        if (_appShell is null)
        {
            _pendingPageType = pageType;
            return;
        }

        _appShell.Navigate(pageType, argument);
    }

    public void RequestExit()
    {
        CloseConfirmed();
    }

    public Task CheckForStoreUpdateAsync(bool showResult)
    {
        return _appShell?.CheckForStoreUpdateAsync(showResult)
            ?? throw new InvalidOperationException("The main window content has not been initialized.");
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        var appSettings = Ioc.Default.GetRequiredService<ApplicationSettings>();

        if (_closingConfirmed)
        {
            return;
        }

        if (appSettings.AllowResidentExecution && !App.Current.IsExitRequested)
        {
            args.Cancel = true;
            App.Current.HideMainWindow();
            return;
        }

        if (!SomeTimerIsActive() || appSettings.DontShowWindowCloseConfirmDialog)
        {
            App.Current.PrepareForExit();
            return;
        }

        args.Cancel = true;
        _ = ConfirmExitAsync(appSettings);
    }

    private async Task ConfirmExitAsync(ApplicationSettings appSettings)
    {
        if (_confirmingClose)
        {
            return;
        }

        _confirmingClose = true;
        try
        {
            var appShell = await _appShellReady.Task;
            var result = await appShell.ShowCloseConfirmationAsync();
            if (result == ContentDialogResult.Primary)
            {
                appSettings.DontShowWindowCloseConfirmDialog = appShell.DontShowCloseConfirmDialog;
                CloseConfirmed();
            }
            else
            {
                App.Current.CancelExitRequest();
            }
        }
        finally
        {
            _confirmingClose = false;
        }
    }

    private void CloseConfirmed()
    {
        _closingConfirmed = true;
        App.Current.PrepareForExit();
        Close();
    }

    private static bool SomeTimerIsActive()
    {
        return Ioc.Default.GetRequiredService<IMessenger>().Send<ActiveTimerCollectionRequestMessage>().Responses.Any();
    }
}
