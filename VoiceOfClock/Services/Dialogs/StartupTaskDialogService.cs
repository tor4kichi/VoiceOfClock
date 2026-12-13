using System;
using System.Threading.Tasks;
using I18NPortable;
using Microsoft.UI.Xaml.Controls;
using VoiceOfClock.Contracts.Services;
using Windows.ApplicationModel;

namespace VoiceOfClock.Services.Dialogs;

public sealed class StartupTaskDialogService : IStartupTaskDialogService
{
    private const string StartupTaskId = "VoiceOfClockStartup";

    public async Task ShowAsync()
    {
        StartupTask? startupTask = await GetStartupTaskAsync();
        if (startupTask is not null)
        {
            await ShowEnablePromptAsync(startupTask);
        }
    }

    public async Task<bool?> IsEnabledAsync()
    {
        StartupTask? startupTask = await GetStartupTaskAsync();
        return startupTask is null ? null : IsEnabled(startupTask.State);
    }

    public async Task<bool?> ToggleAsync()
    {
        StartupTask? startupTask = await GetStartupTaskAsync();
        if (startupTask is null)
        {
            return null;
        }

        if (startupTask.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy)
        {
            if (startupTask.State == StartupTaskState.EnabledByPolicy)
            {
                await ShowMessageAsync("StartupTaskDialog_CannotUnregister_Title", "StartupTaskDialog_CannotUnregister_Message".Translate());
                return true;
            }

            var dialog = new ContentDialog
            {
                Title = "StartupTaskDialog_Unregister_Title".Translate(),
                Content = "StartupTaskDialog_Unregister_Description".Translate(),
                PrimaryButtonText = "StartupTaskSetting_Unregister".Translate(),
                SecondaryButtonText = "Cancel".Translate(),
                DefaultButton = ContentDialogButton.Primary,
            };
            App.Current.InitializeDialog(dialog);

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return true;
            }

            try
            {
                startupTask.Disable();
                await ShowMessageAsync("StartupTaskDialog_Unregistered_Title", "StartupTaskDialog_Unregistered_Message".Translate());
                return false;
            }
            catch (Exception exception)
            {
                await ShowMessageAsync(
                    "StartupTaskDialog_Failed_Title",
                    "StartupTaskDialog_Failed_Message".Translate(exception.Message));
                return true;
            }
        }

        return await ShowEnablePromptAsync(startupTask);
    }

    private static async Task<StartupTask?> GetStartupTaskAsync()
    {
        try
        {
            return await StartupTask.GetAsync(StartupTaskId);
        }
        catch (Exception exception)
        {
            await ShowMessageAsync(
                "StartupTaskDialog_Failed_Title",
                "StartupTaskDialog_Failed_Message".Translate(exception.Message));
            return null;
        }
    }

    private static bool IsEnabled(StartupTaskState state)
    {
        return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
    }

    private static async Task<bool?> ShowEnablePromptAsync(StartupTask startupTask)
    {
        if (IsEnabled(startupTask.State))
        {
            await ShowMessageAsync("StartupTaskDialog_AlreadyEnabled_Title", "StartupTaskDialog_AlreadyEnabled_Message".Translate());
            return true;
        }

        if (startupTask.State == StartupTaskState.DisabledByUser)
        {
            await ShowMessageAsync("StartupTaskDialog_DisabledByUser_Title", "StartupTaskDialog_DisabledByUser_Message".Translate(), openSettings: true);
            return false;
        }

        if (startupTask.State == StartupTaskState.DisabledByPolicy)
        {
            await ShowMessageAsync("StartupTaskDialog_DisabledByPolicy_Title", "StartupTaskDialog_DisabledByPolicy_Message".Translate());
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = "StartupTaskDialog_Title".Translate(),
            Content = "StartupTaskDialog_Description".Translate(),
            PrimaryButtonText = "StartupTaskDialog_EnableButton".Translate(),
            SecondaryButtonText = "Cancel".Translate(),
            DefaultButton = ContentDialogButton.Primary,
        };
        App.Current.InitializeDialog(dialog);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return false;
        }

        try
        {
            StartupTaskState state = await startupTask.RequestEnableAsync();
            switch (state)
            {
                case StartupTaskState.Enabled:
                case StartupTaskState.EnabledByPolicy:
                    await ShowMessageAsync("StartupTaskDialog_Enabled_Title", "StartupTaskDialog_Enabled_Message".Translate());
                    return true;
                case StartupTaskState.DisabledByUser:
                    await ShowMessageAsync("StartupTaskDialog_DisabledByUser_Title", "StartupTaskDialog_DisabledByUser_Message".Translate(), openSettings: true);
                    return false;
                case StartupTaskState.DisabledByPolicy:
                    await ShowMessageAsync("StartupTaskDialog_DisabledByPolicy_Title", "StartupTaskDialog_DisabledByPolicy_Message".Translate());
                    return false;
                default:
                    await ShowMessageAsync("StartupTaskDialog_NotEnabled_Title", "StartupTaskDialog_NotEnabled_Message".Translate());
                    return false;
            }
        }
        catch (Exception exception)
        {
            await ShowMessageAsync(
                "StartupTaskDialog_Failed_Title",
                "StartupTaskDialog_Failed_Message".Translate(exception.Message));
            return null;
        }
    }

    private static async Task ShowMessageAsync(string titleKey, string message, bool openSettings = false)
    {
        var dialog = new ContentDialog
        {
            Title = titleKey.Translate(),
            Content = message,
            PrimaryButtonText = "Close".Translate(),
            SecondaryButtonText = openSettings ? "StartupTaskDialog_OpenSettings".Translate() : null,
            DefaultButton = ContentDialogButton.Primary,
        };
        App.Current.InitializeDialog(dialog);

        ContentDialogResult result = await dialog.ShowAsync();
        if (openSettings && result == ContentDialogResult.Secondary)
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
        }
    }
}