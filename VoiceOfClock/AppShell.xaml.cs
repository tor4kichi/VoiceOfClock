using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Helpers;
using I18NPortable;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Linq;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Services;
using Windows.Networking.Connectivity;
using Windows.Services.Store;

namespace VoiceOfClock;

public sealed partial class AppShell : UserControl
{
    public static readonly DependencyProperty IsConfirmStoreUpdateDialogLoadedProperty =
        DependencyProperty.Register(nameof(IsConfirmStoreUpdateDialogLoaded), typeof(bool), typeof(AppShell), new PropertyMetadata(false));

    public static readonly DependencyProperty IsStoreUpdateErrorDialogLoadedProperty =
        DependencyProperty.Register(nameof(IsStoreUpdateErrorDialogLoaded), typeof(bool), typeof(AppShell), new PropertyMetadata(false));

    public static readonly DependencyProperty IsConfirmClosingDialogLoadedProperty =
        DependencyProperty.Register(nameof(IsConfirmClosingDialogLoaded), typeof(bool), typeof(AppShell), new PropertyMetadata(false));

    //public IStoreLisenceService StoreLisenceService { get; }
    private readonly ApplicationSettings _applicationSettings;
    private IStoreAppUpdateService? _storeAppUpdateService;
    private StoreAppUpdateInfo? _availableStoreUpdate;
    private bool _confirmingStoreUpdate;
    private bool _checkingForStoreUpdate;

    public AppShell()
    {
        InitializeComponent();
        _applicationSettings = Ioc.Default.GetRequiredService<ApplicationSettings>();
        TextBlock_AppTitle.Text = SystemInformation.Instance.ApplicationName;

        //StoreLisenceService = Ioc.Default.GetRequiredService<IStoreLisenceService>();
        
        //if (PurchaseItemsConstants.IsTrialLimitationEnabled)
        //{
        //    StoreLisenceService.IsTrial.Throttle(TimeSpan.FromSeconds(1)).Subscribe(x =>
        //    {
        //        DispatcherQueue.TryEnqueue(() =>
        //        {
        //            NVI_PurchaceLisence.Visibility = x ? Visibility.Visible : Visibility.Collapsed;
        //        });
        //    });
        //}
        //else
        {
            NVI_PurchaceLisence.Visibility = Visibility.Collapsed;
        }
    }

    public UIElement TitleBarDraggableArea => AppTitleBarDraggableArea;
    public bool IsPageLoaded => ContentFrame.Content is not null;
    public bool DontShowCloseConfirmDialog => CheckBox_DontShowAgain.IsChecked ?? false;

    public bool IsConfirmStoreUpdateDialogLoaded
    {
        get => (bool)GetValue(IsConfirmStoreUpdateDialogLoadedProperty);
        set => SetValue(IsConfirmStoreUpdateDialogLoadedProperty, value);
    }

    public bool IsStoreUpdateErrorDialogLoaded
    {
        get => (bool)GetValue(IsStoreUpdateErrorDialogLoadedProperty);
        set => SetValue(IsStoreUpdateErrorDialogLoadedProperty, value);
    }

    public bool IsConfirmClosingDialogLoaded
    {
        get => (bool)GetValue(IsConfirmClosingDialogLoadedProperty);
        set => SetValue(IsConfirmClosingDialogLoadedProperty, value);
    }

    public void Initialize(Type pageType)
    {
        Navigate(pageType, null);
    }

    public void Navigate(Type pageType, object? argument)
    {
        ContentFrame.Navigate(pageType, argument);
    }

    public async Task<ContentDialogResult> ShowCloseConfirmationAsync()
    {
        IsConfirmClosingDialogLoaded = true;
        CheckBox_DontShowAgain.IsChecked = false;
        App.Current.InitializeDialog(ContentDialog_ConfirmClosing);
        return await ContentDialog_ConfirmClosing.ShowAsync();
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
            MyNavigationView.IsPaneToggleButtonVisible = false;
            AppTitleBarInfoPanel.Margin = new Thickness(8, 0, 0, 0);
        }
        else
        {
            MyNavigationView.IsPaneToggleButtonVisible = true;
            AppTitleBarInfoPanel.Margin = new Thickness(52, 0, 0, 0);
        }
    }

    private void Button_ToggleNavigationMenu_Click(object sender, RoutedEventArgs e)
    {
        MyNavigationView.IsPaneOpen = !MyNavigationView.IsPaneOpen;
    }

    private async void MenuFlyoutItem_RestartApplication_Click(object sender, RoutedEventArgs e)
    {
        var failureReason = Microsoft.Windows.AppLifecycle.AppInstance.Restart(string.Empty);
        var dialog = new ContentDialog
        {
            Title = "RestartApp".Translate(),
            Content = string.Format("RestartApp_Failed".Translate(), failureReason),
            PrimaryButtonText = "Close".Translate(),
            DefaultButton = ContentDialogButton.Primary,
        };
        App.Current.InitializeDialog(dialog);
        await dialog.ShowAsync();
    }

    private void MenuFlyoutItem_ExitApplication_Click(object sender, RoutedEventArgs e)
    {
        App.Current.RequestExit();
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
                    await ShowStoreUpdateResultAsync("AppUpdate_ErrorTitle".Translate(), "AppUpdate_Offline".Translate());
                }
                return;
            }

            _storeAppUpdateService ??= Ioc.Default.GetRequiredService<IStoreAppUpdateService>();
            var availableUpdate = await _storeAppUpdateService.CheckForUpdateAsync();
            var runningVersion = SystemInformation.Instance.ApplicationVersion;
            var runningVersionNumber = new Version(runningVersion.Major, runningVersion.Minor, runningVersion.Build, runningVersion.Revision);
            _availableStoreUpdate = availableUpdate is not null && new Version(availableUpdate.Version).CompareTo(runningVersionNumber) > 0
                ? availableUpdate
                : null;
            _applicationSettings.LastStoreAppUpdateCheckUtcTicks = DateTimeOffset.UtcNow.UtcDateTime.Ticks;
            Button_StoreUpdate.Visibility = _availableStoreUpdate is null ? Visibility.Collapsed : Visibility.Visible;
            if (showResult && _availableStoreUpdate is null)
            {
                await ShowStoreUpdateResultAsync("AppUpdate_CheckCompletedTitle".Translate(), "AppUpdate_NoUpdatesAvailable".Translate());
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Failed to check for Microsoft Store app updates: {0}", exception);
            if (showResult)
            {
                await ShowStoreUpdateResultAsync("AppUpdate_ErrorTitle".Translate(), "AppUpdate_CheckFailed".Translate(exception.Message));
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
            IsConfirmStoreUpdateDialogLoaded = true;
            TextBlock_StoreUpdateVersion.Text = "AppUpdate_AvailableVersion".Translate(_availableStoreUpdate.Version);
            App.Current.InitializeDialog(ContentDialog_ConfirmStoreUpdate);
            if (await ContentDialog_ConfirmStoreUpdate.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            Button_StoreUpdate.IsEnabled = false;
            try
            {
                _storeAppUpdateService ??= Ioc.Default.GetRequiredService<IStoreAppUpdateService>();
                var result = await _storeAppUpdateService.InstallUpdateAsync();
                if (result is null)
                {
                    await CheckForStoreUpdateAsync(showResult: false);
                    if (_availableStoreUpdate is null)
                    {
                        await ShowStoreUpdateResultAsync("AppUpdate_ErrorTitle".Translate(), "AppUpdate_NoLongerAvailable".Translate());
                    }
                }
                else if (result == StorePackageUpdateState.Completed)
                {
                    _availableStoreUpdate = null;
                    Button_StoreUpdate.Visibility = Visibility.Collapsed;
                }
                else if (result != StorePackageUpdateState.Canceled)
                {
                    await ShowStoreUpdateResultAsync("AppUpdate_ErrorTitle".Translate(), "AppUpdate_InstallFailed".Translate(result.ToString()));
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Trace.TraceError("Failed to install Microsoft Store app updates: {0}", exception);
                await ShowStoreUpdateResultAsync("AppUpdate_ErrorTitle".Translate(), "AppUpdate_InstallFailed".Translate(exception.Message));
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
        IsStoreUpdateErrorDialogLoaded = true;
        ContentDialog_StoreUpdateError.Title = title;
        TextBlock_StoreUpdateError.Text = message;
        App.Current.InitializeDialog(ContentDialog_StoreUpdateError);
        await ContentDialog_StoreUpdateError.ShowAsync();
    }

    private async void NVI_PurchaceLisence_Tapped(object sender, TappedRoutedEventArgs e)
    {
        try
        {
            //await StoreLisenceService.RequestPurchaiceLisenceAsync("PurchaseDialog_TitleOnInteractFromUser".Translate());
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
