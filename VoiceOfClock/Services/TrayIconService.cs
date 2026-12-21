using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using I18NPortable;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using VoiceOfClock.Contracts.Services;
using Windows.ApplicationModel;

namespace VoiceOfClock.Services;

public sealed class TrayIconService : ITrayIconService
{
    private readonly DispatcherQueue _dispatcherQueue;
    private TaskbarIcon? _taskbarIcon;
    private bool _disposed;

    public TrayIconService()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("A UI dispatcher queue is required for the tray icon.");
    }

    public event EventHandler? OpenWindowRequested;
    public event EventHandler? OpenAlarmRequested;
    public event EventHandler? OpenTimerRequested;
    public event EventHandler? OpenTimeSpeechRequested;
    public event EventHandler? OpenStopwatchRequested;
    public event EventHandler? ExitRequested;

    public void SetEnabled(bool enabled)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TrayIconService));
        }
        if (!_dispatcherQueue.HasThreadAccess)
        {
            throw new InvalidOperationException("The tray icon must be updated on the UI thread.");
        }

        if (enabled && _taskbarIcon is null)
        {
            CreateTaskbarIcon();
        }
        else if (!enabled && _taskbarIcon is not null)
        {
            DisposeTaskbarIcon();
        }
    }

    private void CreateTaskbarIcon()
    {
        var contextFlyout = new MenuFlyout();
        var openAlarmMenuItem = new MenuFlyoutItem
        {
            Text = "Tray_OpenAlarm".Translate(),
        };
        openAlarmMenuItem.Click += (_, _) => RaiseEventAfterCurrentDispatch(OpenAlarmRequested);
        contextFlyout.Items.Add(openAlarmMenuItem);

        var openTimerMenuItem = new MenuFlyoutItem
        {
            Text = "Tray_OpenTimer".Translate(),
        };
        openTimerMenuItem.Click += (_, _) => RaiseEventAfterCurrentDispatch(OpenTimerRequested);
        contextFlyout.Items.Add(openTimerMenuItem);

        var openTimeSpeechMenuItem = new MenuFlyoutItem
        {
            Text = "Tray_OpenTimeSpeech".Translate(),
        };
        openTimeSpeechMenuItem.Click += (_, _) => RaiseEventAfterCurrentDispatch(OpenTimeSpeechRequested);
        contextFlyout.Items.Add(openTimeSpeechMenuItem);

        var openStopwatchMenuItem = new MenuFlyoutItem
        {
            Text = "Tray_OpenStopwatch".Translate(),
        };
        openStopwatchMenuItem.Click += (_, _) => RaiseEventAfterCurrentDispatch(OpenStopwatchRequested);
        contextFlyout.Items.Add(openStopwatchMenuItem);
        contextFlyout.Items.Add(new MenuFlyoutSeparator());

        var exitMenuItem = new MenuFlyoutItem
        {
            Text = "Tray_ExitApplication".Translate(),
        };
        exitMenuItem.Click += (_, _) => RaiseEventAfterCurrentDispatch(ExitRequested);
        contextFlyout.Items.Add(exitMenuItem);

        var taskbarIcon = new TaskbarIcon
        {
            ContextFlyout = contextFlyout,
            ContextMenuMode = ContextMenuMode.SecondWindow,
            LeftClickCommand = new RelayCommand(() => OpenWindowRequested?.Invoke(this, EventArgs.Empty)),
            NoLeftClickDelay = true,
            IconSource = new GeneratedIconSource
            {
                BackgroundSource = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(
                    new Uri("ms-appx:///Assets/Square44x44Logo.altform-unplated_targetsize-32.png")),
                Size = 32,
            },
            ToolTipText = Package.Current.DisplayName,
        };
        taskbarIcon.ForceCreate(enablesEfficiencyMode: false);

        _taskbarIcon = taskbarIcon;
    }

    private void RaiseEventAfterCurrentDispatch(EventHandler? eventHandler)
    {
        if (!_dispatcherQueue.TryEnqueue(() => eventHandler?.Invoke(this, EventArgs.Empty)))
        {
            eventHandler?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DisposeTaskbarIcon()
    {
        _taskbarIcon?.Dispose();
        _taskbarIcon = null;
    }

    public void Dispose()
    {
        if (_disposed) { return; }
        DisposeTaskbarIcon();
        _disposed = true;
    }
}
