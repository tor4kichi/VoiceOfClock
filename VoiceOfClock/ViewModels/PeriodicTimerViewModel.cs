using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using I18NPortable;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Core.Models.Timers;

namespace VoiceOfClock.ViewModels;

public partial class PeriodicTimerViewModel : ObservableObject
{
    public PeriodicTimerEntity Entity { get; }
    private readonly PeriodicTimerLifetimeManager _periodicTimerLifetimeManager;
    public ICommand DeleteCommand { get; }

    public PeriodicTimerViewModel(PeriodicTimerEntity entity, PeriodicTimerLifetimeManager periodicTimerLifetimeManager, ICommand deleteCommand, DayOfWeek firstDayOfWeek)
    {
        Entity = entity;
        _periodicTimerLifetimeManager = periodicTimerLifetimeManager;
        DeleteCommand = deleteCommand;

        IsEnabled = Entity.IsEnabled;
        IntervalTime = Entity.IntervalTime;
        StartTime = Entity.StartTime;
        EndTime = Entity.EndTime;
        Title = Entity.Title;
        
        EnabledDayOfWeeks = firstDayOfWeek.ToWeek()
            .Select(x => new EnabledDayOfWeekViewModel(x) { IsEnabled = entity.EnabledDayOfWeeks.Contains(x) }).ToArray();

        CulcNextTime();
        NowPlayingNotifyAudio = _periodicTimerLifetimeManager.GetNowPlayingAudio(Entity);
    }

    public void RefrectValues()
    {
        IsEnabled = Entity.IsEnabled;
        IntervalTime = Entity.IntervalTime;
        StartTime = Entity.StartTime;
        EndTime = Entity.EndTime;
        Title = Entity.Title;        
        foreach (var dayOfWeekVM in EnabledDayOfWeeks)
        {
            dayOfWeekVM.IsEnabled = Entity.EnabledDayOfWeeks.Contains(dayOfWeekVM.DayOfWeek);
        }
    }

    public bool IsRemovable => !_periodicTimerLifetimeManager.IsInstantPeriodicTimer(Entity);

    [ObservableProperty]
    public partial bool IsEditting { get; set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {        
        if (!IsRemovable) { return; }
        Entity.IsEnabled = value;
        _periodicTimerLifetimeManager.UpdatePeriodicTimer(Entity);
    }


    [ObservableProperty]
    public partial TimeSpan IntervalTime { get; set; }

    [ObservableProperty]
    public partial TimeSpan StartTime { get; set; }

    [ObservableProperty]
    public partial TimeSpan EndTime { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }


    public EnabledDayOfWeekViewModel[] EnabledDayOfWeeks { get; }

    [ObservableProperty]
    public partial bool IsInsidePeriod { get; set; }


    [ObservableProperty]
    public partial DateTime NextTime { get; set; }

    [ObservableProperty]
    public partial DateTime StartDateTime { get; set; }

    [ObservableProperty]
    public partial TimeSpan ElapsedTime { get; set; }

    public void CulcNextTime(DateTime? now = null)
    {        
        if (IsInsidePeriod = PeriodicTimerLifetimeManager.TimerIsInsidePeriod(Entity))
        {
            (StartDateTime, ElapsedTime, NextTime) = PeriodicTimerLifetimeManager.InsidePeriodCulcNextTime(Entity, now ?? DateTime.Now);
        }
        else
        {
            NextTime = PeriodicTimerLifetimeManager.OutsideCulcNextTime(Entity);
            ElapsedTime = TimeSpan.Zero;
        }
    }    

    public void UpdateElapsedTime()
    {        
        if (IsInsidePeriod = PeriodicTimerLifetimeManager.TimerIsInsidePeriod(Entity))
        {
            ElapsedTime = (DateTime.Now - StartDateTime).TrimMilliSeconds();
        }
        else
        {
            ElapsedTime = TimeSpan.Zero;
        }
    }


    public string LocalizeTime(TimeSpan timeSpan)
    {
        return "Time_Hours_Minutes".Translate(timeSpan.Minutes, timeSpan.Hours);
    }

    public string LocalizeIntervalTime(TimeSpan timeSpan)
    {
        return "IntervalTime_PerVariableTime".Translate(TimeTranslationHelper.TranslateTimeSpan(timeSpan));
    }


    [ObservableProperty]
    public partial bool NowPlayingNotifyAudio { get; set; }

    [RelayCommand]
    void StopPlayingSound()
    {
        _periodicTimerLifetimeManager.StopNotifyAudio(Entity);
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
