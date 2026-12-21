using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Helpers;
using CommunityToolkit.WinUI.UI.Helpers;
using DryIoc;
using I18NPortable;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Models;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Networking.Connectivity;
using Windows.Services.Store;
using WinRT;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VoiceOfClock;

/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class MainWindow : Window
{
    public IStoreLisenceService StoreLisenceService { get; }
    private readonly ApplicationSettings _applicationSettings;
    private readonly IStoreAppUpdateService _storeAppUpdateService;
    private StoreAppUpdateInfo? _availableStoreUpdate;
    private bool _confirmingStoreUpdate;
    private bool _checkingForStoreUpdate;
    private bool _closingConfirmed;
    private bool _confirmingClose;

    public MainWindow()
    {
        this.InitializeComponent();        
        _applicationSettings = Ioc.Default.GetRequiredService<ApplicationSettings>();
        var root = (FrameworkElement)this.Content!;
        root.RequestedTheme = _applicationSettings.Theme switch
        {
            Core.Models.ApplicationTheme.Default => ElementTheme.Default,
            Core.Models.ApplicationTheme.Dark => ElementTheme.Dark,
            Core.Models.ApplicationTheme.Light => ElementTheme.Light,
        };
        root.ActualThemeChanged += (_, _) => UpdateTitleBarTheme(root);
        UpdateTitleBarTheme(root);
        TextBlock_AppTitle.Text = SystemInformation.Instance.ApplicationName;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBarDraggableArea);

        Title = SystemInformation.Instance.ApplicationName;

        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }
        else if (DesktopAcrylicController.IsSupported())
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }

        StoreLisenceService = Ioc.Default.GetRequiredService<IStoreLisenceService>();
        _storeAppUpdateService = Ioc.Default.GetRequiredService<IStoreAppUpdateService>();
        if (PurchaseItemsConstants.IsTrialLimitationEnabled)
        {
            StoreLisenceService.IsTrial.Throttle(TimeSpan.FromSeconds(1)).Subscribe(x =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    NVI_PurchaceLisence.Visibility = x ? Visibility.Visible : Visibility.Collapsed;
                });
            });
        }
        else
        {
            NVI_PurchaceLisence.Visibility = Visibility.Collapsed;
        }

        _ = StoreLisenceService.EnsureInitializeAsync();
        _ = CheckForStoreUpdateAsync(showResult: false);

        Activated += MainWindow_Activated;
        AppWindow.Closing += AppWindow_Closing;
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
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            return;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var minimumNextCheckTicks = nowUtc.UtcDateTime.Ticks - TimeSpan.FromDays(1).Ticks;
        var lastCheckTicks = _applicationSettings.LastStoreAppUpdateCheckUtcTicks;
        if (lastCheckTicks > minimumNextCheckTicks)
        {
            return;
        }

        await CheckForStoreUpdateAsync(showResult: false);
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

        if (!SomeTimerIsActive())
        {
            App.Current.PrepareForExit();
            return;
        }
                
        if (appSettings.DontShowWindowCloseConfirmDialog)
        {
            App.Current.PrepareForExit();
            return;
        }

        args.Cancel = true;
        ConfirmExit(appSettings);
    }

    public void RequestExit()
    {
        CloseConfirmed();
    }

    private void ConfirmExit(ApplicationSettings appSettings)
    {
        if (_confirmingClose) { return; }
        _confirmingClose = true;

        _ = DispatcherQueue.EnqueueAsync(async () => 
        {
            try
            {
                CheckBox_DontShowAgain.IsChecked = false;
                var result = await ContentDialog_ConfirmClosing.ShowAsync();

                if (result == ContentDialogResult.Primary)
                {
                    appSettings.DontShowWindowCloseConfirmDialog = CheckBox_DontShowAgain.IsChecked ?? false;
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
        });
    }

    private void CloseConfirmed()
    {
        _closingConfirmed = true;
        App.Current.PrepareForExit();
        Close();
    }

    static private bool SomeTimerIsActive()
    {
        return Ioc.Default.GetRequiredService<IMessenger>().Send<ActiveTimerCollectionRequestMessage>().Responses.Any();
    }

    public bool IsPageLoaded => ContentFrame.Content != null;


    public void NavigateFirstPage()
    {
        Navigate(typeof(Views.OneShotTimerPage), null);
    }

    public void Navigate(Type pageType, object? argument)
    {
        ContentFrame.Navigate(pageType, argument);
    }

    private void NVI_Alerm_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Navigate(typeof(Views.AlarmTimerPage), null);
    }

    private void NVI_OneShotTimer_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Navigate(typeof(Views.OneShotTimerPage), null);
    }

    private void NVI_PeriodicTimer_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Navigate(typeof(Views.PeriodicTimerPage), null);
    }

    private void NVI_Stopwatch_Tapped(object sender, TappedRoutedEventArgs e)
    {
        App.Current.ShowStopwatchWindow();
    }


    private void NVI_Settings_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Navigate(typeof(Views.SettingsPage), null);
    }


    private void MyNavigationView_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        if (args.DisplayMode == NavigationViewDisplayMode.Expanded)
        {
            //Button_ToggleNavigationMenu.Visibility = Visibility.Collapsed;
            MyNavigationView.IsPaneToggleButtonVisible = false;
            AppTitleBarInfoPanel.Margin = new Thickness(8, 0, 0, 0);
        }
        else
        {
            //Button_ToggleNavigationMenu.Visibility = Visibility.Visible;
            MyNavigationView.IsPaneToggleButtonVisible = true;
            AppTitleBarInfoPanel.Margin = new Thickness(52, 0, 0, 0);
        }
    }


    private void Button_ToggleNavigationMenu_Click(object sender, RoutedEventArgs e)
    {
        MyNavigationView.IsPaneOpen = !MyNavigationView.IsPaneOpen;
    }

    private void MenuFlyoutItem_ExitApplication_Click(object sender, RoutedEventArgs e)
    {
        RequestExit();
    }

    public async Task CheckForStoreUpdateAsync(bool showResult)
    {
        if (_checkingForStoreUpdate)
        {
            return;
        }

        _checkingForStoreUpdate = true;
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.InternetAccess)
            {
                System.Diagnostics.Trace.TraceInformation("Skipped Microsoft Store update check because internet access is unavailable.");
                if (showResult)
                {
                    await ShowStoreUpdateResultAsync(
                        "AppUpdate_ErrorTitle".Translate(),
                        "AppUpdate_Offline".Translate());
                }
                return;
            }

            _availableStoreUpdate = await _storeAppUpdateService.CheckForUpdateAsync();
            _applicationSettings.LastStoreAppUpdateCheckUtcTicks = DateTimeOffset.UtcNow.UtcDateTime.Ticks;
            Button_StoreUpdate.Visibility = _availableStoreUpdate is null ? Visibility.Collapsed : Visibility.Visible;
            if (showResult && _availableStoreUpdate is null)
            {
                await ShowStoreUpdateResultAsync(
                    "AppUpdate_CheckCompletedTitle".Translate(),
                    "AppUpdate_NoUpdatesAvailable".Translate());
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Failed to check for Microsoft Store app updates: {0}", exception);
            if (showResult)
            {
                await ShowStoreUpdateResultAsync(
                    "AppUpdate_ErrorTitle".Translate(),
                    "AppUpdate_CheckFailed".Translate(exception.Message));
            }
        }
        finally
        {
            _checkingForStoreUpdate = false;
        }
    }

    private async void Button_StoreUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmingStoreUpdate || _availableStoreUpdate is null)
        {
            return;
        }

        _confirmingStoreUpdate = true;
        try
        {
            TextBlock_StoreUpdateVersion.Text = "AppUpdate_AvailableVersion".Translate(_availableStoreUpdate.Version);
            App.Current.InitializeDialog(ContentDialog_ConfirmStoreUpdate);
            if (await ContentDialog_ConfirmStoreUpdate.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            Button_StoreUpdate.IsEnabled = false;
            try
            {
                var result = await _storeAppUpdateService.InstallUpdateAsync();
                if (result is null)
                {
                    await CheckForStoreUpdateAsync(showResult: false);
                    if (_availableStoreUpdate is null)
                    {
                        await ShowStoreUpdateResultAsync(
                            "AppUpdate_ErrorTitle".Translate(),
                            "AppUpdate_NoLongerAvailable".Translate());
                    }
                }
                else if (result == StorePackageUpdateState.Completed)
                {
                    _availableStoreUpdate = null;
                    Button_StoreUpdate.Visibility = Visibility.Collapsed;
                }
                else if (result != StorePackageUpdateState.Canceled)
                {
                    await ShowStoreUpdateResultAsync(
                        "AppUpdate_ErrorTitle".Translate(),
                        "AppUpdate_InstallFailed".Translate(result.ToString()));
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Trace.TraceError("Failed to install Microsoft Store app update: {0}", exception);
                await ShowStoreUpdateResultAsync(
                    "AppUpdate_ErrorTitle".Translate(),
                    "AppUpdate_InstallFailed".Translate(exception.Message));
            }
            finally
            {
                Button_StoreUpdate.IsEnabled = true;
            }
        }
        finally
        {
            _confirmingStoreUpdate = false;
        }
    }

    private async Task ShowStoreUpdateResultAsync(string title, string message)
    {
        ContentDialog_StoreUpdateError.Title = title;
        TextBlock_StoreUpdateError.Text = message;
        App.Current.InitializeDialog(ContentDialog_StoreUpdateError);
        await ContentDialog_StoreUpdateError.ShowAsync();
    }

    private async void NVI_PurchaceLisence_Tapped(object sender, TappedRoutedEventArgs e)
    {
        try
        {            
            var (isSuccessed, error) = await StoreLisenceService.RequestPurchaiceLisenceAsync("PurchaseDialog_TitleOnInteractFromUser".Translate());
        }
        catch
        {

        }
    }

    private void NVI_AudioSoundSource_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Navigate(typeof(Views.AudioSoundSourcePage), null);
    }
}
