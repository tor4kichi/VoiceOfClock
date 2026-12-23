using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using I18NPortable;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using System;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Input;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Core.Models.Timers;

namespace VoiceOfClock.ViewModels;

public sealed partial class AlarmTimerViewModel : ObservableObject
{
    public AlarmTimerEntity Entity { get; }
    
    private readonly AlarmTimerLifetimeManager _alarmTimerLifetimeManager;
    public ICommand DeleteCommand { get; }  

    public AlarmTimerViewModel(
        AlarmTimerEntity entity,
        DayOfWeek firstDayOfWeek,
        AlarmTimerLifetimeManager alarmTimerLifetimeManager,
        bool isDisplayTimeZone,
        ICommand deleteCommand
        )
    {
        Entity = entity;
        _alarmTimerLifetimeManager = alarmTimerLifetimeManager;
        IsDisplayTimeZone = isDisplayTimeZone;
        DeleteCommand = deleteCommand;
        Title = Entity.Title;
        TimeOfDay = Entity.TimeOfDay;
        SoundSourceType = Entity.SoundSourceType;
        SoundContent = Entity.SoundContent;
        Snooze = Entity.Snooze;
        IsEnabled = entity.IsEnabled;
        TimeZone = entity.TimeZoneId != null ? TimeZoneInfo.FindSystemTimeZoneById(entity.TimeZoneId) : null;
        EnabledDayOfWeeks = firstDayOfWeek.ToWeek()
            .Select(x => new EnabledDayOfWeekViewModel(x) { IsEnabled = entity.EnabledDayOfWeeks.Contains(x) }).ToArray();

        CulcTargetTime();
        NowPlayingNotifyAudio = _alarmTimerLifetimeManager.GetNowPlayingAudio(Entity);
    }

    public Guid EntityId => Entity.Id;

    private void Save()
    {
        _alarmTimerLifetimeManager.UpdateAlarmTimer(Entity);
    }


    [ObservableProperty]
    public partial bool IsEditting { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }


    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {
        Entity.IsEnabled = value;
        Save();        
    }

    [ObservableProperty]
    public partial TimeOnly TimeOfDay { get; set; }

    public EnabledDayOfWeekViewModel[] EnabledDayOfWeeks { get; }

    [ObservableProperty]
    public partial TimeSpan? Snooze { get; set; }

    
    public Visibility IsVisibleSnooze(TimeSpan? snooze)
    {
        return (snooze != null && TimeSpan.Zero < snooze) ? Visibility.Visible : Visibility.Collapsed;
    }

    [ObservableProperty]
    public partial SoundSourceType SoundSourceType { get; set; }

    [ObservableProperty]
    public partial string SoundContent { get; set; }

    [ObservableProperty]
    public partial DateTime TargetTime { get; set; }

    public void CulcTargetTime()
    {
        if (TimeZone != null
            && !TimeZoneInfo.Local.Equals(TimeZone)
            )
        {
            TargetTime = TimeHelpers.CulcNextTimeWithTimeZone(
                utcNow: DateTimeOffset.Now.DateTime,
                startTimeInTargetTZ: Entity.TimeOfDay.ToTimeSpan(),
                enabledDayOfWeeks: Entity.EnabledDayOfWeeks,
                localTZ: TimeZoneInfo.Local,
                targetTZ: TimeZone
                );
        }
        else
        {
            TargetTime = TimeHelpers.CulcNextTime(DateTime.Now, Entity.TimeOfDay.ToTimeSpan(), Entity.EnabledDayOfWeeks);
        }
    }

    [ObservableProperty]
    public partial TimeZoneInfo? TimeZone { get; set; }

    [ObservableProperty]
    public partial bool IsDisplayTimeZone { get; set; }


    public void RefrectValues()
    {
        Title = Entity.Title;
        IsEnabled = Entity.IsEnabled;
        TimeOfDay = Entity.TimeOfDay;
        SoundSourceType = Entity.SoundSourceType;
        SoundContent = Entity.SoundContent;
        Snooze = Entity.Snooze;
        foreach (var dayOfWeekVM in EnabledDayOfWeeks)
        {
            dayOfWeekVM.IsEnabled = Entity.EnabledDayOfWeeks.Contains(dayOfWeekVM.DayOfWeek);
        }
        TimeZone = Entity.TimeZoneId != null ? TimeZoneInfo.FindSystemTimeZoneById(Entity.TimeZoneId) : null;

        CulcTargetTime();        
    }


    public void RefrectBackValues()
    {
        Entity.Title = Title;
        Entity.IsEnabled = IsEnabled;
        Entity.TimeOfDay = TimeOfDay;
        Entity.SoundSourceType = SoundSourceType;
        Entity.SoundContent = SoundContent;
        Entity.Snooze = Snooze;
        Entity.EnabledDayOfWeeks = EnabledDayOfWeeks.Where(x => x.IsEnabled).Select(x => x.DayOfWeek).ToArray();
        Entity.TimeZoneId = TimeZone?.Id ?? Entity.TimeZoneId;

        Save();
    }

    public string LocalizeTime(TimeOnly timeSpan)
    {
        return "Time_Hours_Minutes".Translate(timeSpan.Minute, timeSpan.Hour);
    }

    public string LocalizeIntervalTime(TimeSpan? maybeTimeSpan)
    {
        if (maybeTimeSpan is null)
        {
            return string.Empty;
        }

        var timeSpan = maybeTimeSpan.Value;
        bool hasHour = timeSpan.Hours >= 1;
        bool hasMinutes = timeSpan.Minutes >= 1;
        bool hasSeconds = timeSpan.Seconds >= 1;
        if (hasHour && hasMinutes && hasSeconds)
        {
            return "IntervalTime_PerHoursAndMinutesAndSeconds".Translate(timeSpan.Seconds, timeSpan.Minutes, timeSpan.Hours);
        }
        else if (hasHour && hasMinutes && !hasSeconds)
        {
            return "IntervalTime_PerHoursAndMinutes".Translate(timeSpan.Minutes, timeSpan.Hours);
        }
        else if (hasMinutes && hasSeconds && !hasHour)
        {
            return "IntervalTime_PerMinutesAndSeconds".Translate(timeSpan.Seconds, timeSpan.Minutes);
        }
        else if (hasHour && hasSeconds && !hasMinutes)
        {
            return "IntervalTime_PerHoursAndSeconds".Translate(timeSpan.Seconds, timeSpan.Hours);
        }
        else if (hasHour && !hasMinutes && !hasSeconds)
        {
            return "IntervalTime_PerHours".Translate(timeSpan.Hours);
        }
        else if (hasMinutes && !hasHour && !hasSeconds)
        {
            return "IntervalTime_PerMinutes".Translate(timeSpan.Minutes);
        }
        else if (hasSeconds && !hasHour && !hasMinutes)
        {
            return "IntervalTime_PerSeconds".Translate(timeSpan.Seconds);
        }
        else
        {
            return "IntervalTime_PerSeconds".Translate(timeSpan.Seconds);
        }
    }



    [ObservableProperty]
    public partial bool NowPlayingNotifyAudio { get; set; }

    [RelayCommand]
    public async Task DismissNotification()
    {
        await _alarmTimerLifetimeManager.TimerCheckedAsync(Entity);
    }

    [RelayCommand]
    public async Task SnoozeNotification()
    {        
        TargetTime = await _alarmTimerLifetimeManager.SetSnoozeAsync(Entity);
    }

    internal void OnNotifyAudioStarting()
    {
        NowPlayingNotifyAudio = true;
    }

    internal void OnNotifyAudioEnded()
    {
        NowPlayingNotifyAudio = false;
    }
}
