using CommunityToolkit.Mvvm.Messaging;
using I18NPortable;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Contracts.Services;
using VoiceOfClock.Core.Models.Timers;
using VoiceOfClock.ViewModels;

namespace VoiceOfClock.Services;

// ドメイン知識を持たせない
// トースト通知のワークのみに専念する
public sealed class ToastNotificationService : Core.Contracts.Services.IToastNotificationService, Contracts.Services.IToastActivationAware
{
    private readonly IMessenger _messenger;

    public ToastNotificationService(IMessenger messenger)
    {
        _messenger = messenger;
    }

    private readonly ConcurrentDictionary<Guid, uint> _notificationsMap = new();
    void Core.Contracts.Services.IToastNotificationService.ShowAlarmToastNotification(AlarmTimerEntity entity, DateTime targetTime)
    {
        var stopToastArgs = new Dictionary<string, string>
        {
            { TimersToastNotificationConstants.ArgumentKey_Action, TimersToastNotificationConstants.ArgumentValue_Alarm },
            { TimersToastNotificationConstants.ArgumentKey_SnoozeStop, string.Empty },
            { TimersToastNotificationConstants.ArgumentKey_TimerId, entity.Id.ToString() }
        };

        var againToastArgs = new Dictionary<string, string>
        {
            { TimersToastNotificationConstants.ArgumentKey_Action, TimersToastNotificationConstants.ArgumentValue_Alarm },
            { TimersToastNotificationConstants.ArgumentKey_SnoozeAgain, string.Empty },
            { TimersToastNotificationConstants.ArgumentKey_TimerId, entity.Id.ToString() }
        };

        string timeText = entity.TimeZoneId is not null && entity.TimeZoneId != TimeZoneInfo.Local.Id
            ? $"{targetTime.ToShortTimeString()} {TimeZoneInfo.FindSystemTimeZoneById(entity.TimeZoneId).StandardName}"
            : targetTime.ToShortTimeString()
            ;

        var builder = new AppNotificationBuilder();
        if (TimeSpan.Zero < entity.Snooze)
        {
            AddArguments(builder, againToastArgs);

            string defaultSelectComboBoxId = entity.Snooze.Value.ToString();
            var snoozeComboBox = new AppNotificationComboBox(TimersToastNotificationConstants.PropsKey_SnoozeTimeComboBox_Id);
            foreach (var snoozeTime in AlarmTimerConstants.SnoozeTimes)
            {
                snoozeComboBox.AddItem(
                    snoozeTime.ToString(),
                    "AlarmTimer_SnoozeWithMinutes".Translate(snoozeTime.TotalMinutes));
            }
            snoozeComboBox.SetSelectedItem(defaultSelectComboBoxId);

            builder.AddText("AlarmTimer_ToastNotificationTitle".Translate())
                .AddText($"{entity.Title}\n{timeText}\n\n{"AlarmTimer_ToastNotificationSnoozeTimeDescription".Translate()}")
                .AddComboBox(snoozeComboBox)
                .AddButton(CreateButton("AlarmTimer_Snooze".Translate(), againToastArgs))
                .AddButton(CreateButton("Close".Translate(), stopToastArgs))
                .MuteAudio()
                .SetScenario(AppNotificationScenario.Alarm);
        }
        else
        {
            AddArguments(builder, stopToastArgs);

            builder.AddText("AlarmTimer_ToastNotificationTitle".Translate())
                .AddText($"{entity.Title}\n{timeText}")
                .AddButton(CreateButton("Close".Translate(), stopToastArgs))
                .MuteAudio()
                .SetScenario(AppNotificationScenario.Alarm);
        }

        ShowNotification(entity, builder);
    }

    void Core.Contracts.Services.IToastNotificationService.ShowOneShotTimerToastNotification(OneShotTimerEntity entity)
    {
        var args = new Dictionary<string, string>
        {
            { TimersToastNotificationConstants.ArgumentKey_Action, TimersToastNotificationConstants.ArgumentValue_OneShot },
            { TimersToastNotificationConstants.ArgumentKey_Confirmed, string.Empty },
            { TimersToastNotificationConstants.ArgumentKey_TimerId, entity.Id.ToString() }
        };

        var builder = new AppNotificationBuilder();
        AddArguments(builder, args);

        builder.MuteAudio()
            .AddText("OneShotTimer_ToastNotificationTitle".Translate())
            .AddText($"{entity.Title}\n{"Time_Elapsed".Translate(entity.Time.TranslateTimeSpan())}")
            .SetScenario(AppNotificationScenario.Reminder)
            .AddButton(CreateButton("Close".Translate(), args));

        ShowNotification(entity, builder);
    }


    private static void AddArguments(AppNotificationBuilder builder, IEnumerable<KeyValuePair<string, string>> arguments)
    {
        foreach (var argument in arguments)
        {
            builder.AddArgument(argument.Key, argument.Value);
        }
    }

    private static AppNotificationButton CreateButton(string label, IEnumerable<KeyValuePair<string, string>> arguments)
    {
        var button = new AppNotificationButton(label);
        foreach (var argument in arguments)
        {
            button.AddArgument(argument.Key, argument.Value);
        }

        return button;
    }

    private void ShowNotification(ITimerAware timer, AppNotificationBuilder builder)
    {
        var notification = builder.BuildNotification();
        AppNotificationManager.Default.Show(notification);
        _notificationsMap.TryAdd(timer.Id, notification.Id);
    }


    bool Contracts.Services.IToastActivationAware.ProcessToastActivation(
        IDictionary<string, string> args,
        IDictionary<string, string> props)
    {
        if (args.TryGetValue(TimersToastNotificationConstants.ArgumentKey_TimerId, out string? timerId)
            && Guid.TryParse(timerId, out Guid timerGuid))
        {
            _notificationsMap.TryRemove(timerGuid, out _);
        }

        var userInput = props.ToDictionary(pair => pair.Key, pair => (object)pair.Value);
        var e = new ToastNotificationActivatedEventArgs(new Dictionary<string, string>(args), userInput);
        _messenger.Send(new ToastNotificationActivatedMessage(e));
        return e.IsHandled;
    }

    public async Task HideNotifyAsync(ITimerAware timer)
    {
        if (_notificationsMap.TryRemove(timer.Id, out uint notificationId))
        {
            await AppNotificationManager.Default.RemoveByIdAsync(notificationId);
        }
    }
}

