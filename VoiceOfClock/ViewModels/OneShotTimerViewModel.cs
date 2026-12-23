using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Threading;
using System.Diagnostics;
using R3;
using System.Threading.Tasks;
using System.Windows.Input;
using VoiceOfClock.Core.Models.Timers;

namespace VoiceOfClock.ViewModels;

public sealed partial class OneShotTimerViewModel : ObservableObject, IDisposable
{
    public OneShotTimerEntity Entity { get; }

    private readonly CompositeDisposable _disposables = new();
    private readonly OneShotTimerLifetimeManager _oneShotTimerLifetimeManager;
    private readonly IMessenger _messenger;
    public ICommand DeleteCommand { get; }

    public OneShotTimerViewModel(OneShotTimerEntity entity, OneShotTimerLifetimeManager oneShotTimerLifetimeManager, IMessenger messenger, ICommand deleteCommand)
    {
        Entity = entity;
        _oneShotTimerLifetimeManager = oneShotTimerLifetimeManager;
        _messenger = messenger;
        DeleteCommand = deleteCommand;
        Time = Entity.Time;
        Title = Entity.Title;
        (IsRunning, EndTime, RemainingTime) = oneShotTimerLifetimeManager.GetTimerRunningInfo(Entity);
        IsTimerActive = IsRunning;
        NowPlayingNotifyAudio = _oneShotTimerLifetimeManager.GetNowPlayingAudio(Entity);
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RewindTimerCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleTimerStartAndStopCommand))]
    public partial TimeSpan Time { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]   
    public partial TimeSpan RemainingTime { get; set; }

    [ObservableProperty]
    public partial DateTime? EndTime { get; set; }

    [ObservableProperty]
    public partial bool IsEditting { get; set; }

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RewindTimerCommand))]
    public partial bool IsTimerActive { get; set; }


    public void RefrectValues()
    {
        Title = Entity.Title;
        Time = Entity.Time;
        RemainingTime = Entity.Time;
    }

    public void UpdateRemainingTime()
    {
        if (IsRunning is false) { return; }

        if (EndTime.HasValue)
        {
            var remainingTime = (EndTime.Value - DateTime.Now);
            if (remainingTime > TimeSpan.Zero)
            {
                RemainingTime = remainingTime;
            }
            else
            {
                RemainingTime = TimeSpan.Zero;
                EndTime = null;
                IsRunning = false;
            }
        }
        else
        {
            IsRunning = false;
        }
    }

    partial void OnRemainingTimeChanged(TimeSpan value)
    {
        IsTimerActive = value != Time;
    }

    public static string ConvertTime(TimeSpan time)
    {
        return time.TrimMilliSeconds().ToString("c");
    }

    public static string ConvertTime(TimeOnly? time)
    {
        return time?.ToString("T") ?? string.Empty;
    }

    public static string ConvertTime(DateTime? time)
    {
        return time?.ToString("T") ?? string.Empty;
    }

    public static double ConvertToDouble(TimeSpan time)
    {
        return time.TotalSeconds;
    }

    public static double ConvertToDouble(TimeOnly? time)
    {
        return time?.ToTimeSpan().TotalSeconds ?? 0.0d;
    }

#if DEBUG
    private readonly Stopwatch _sw = new ();
#endif
    [RelayCommand(CanExecute = nameof(CanToggleTimerStartAndStop))]
    void ToggleTimerStartAndStop()
    {
        if (IsRunning)
        {
            IsRunning = false;
            _oneShotTimerLifetimeManager.PauseTimer(Entity);            
#if DEBUG
            _sw.Stop();
#endif            
        }
        else
        {
#if DEBUG
            _sw.Start();
#endif
            _oneShotTimerLifetimeManager.StartTimer(Entity, RemainingTime);
            (IsTimerActive, EndTime, RemainingTime) = _oneShotTimerLifetimeManager.GetTimerRunningInfo(Entity);

            IsRunning = true;
        }
    }

    bool CanToggleTimerStartAndStop()
    {
        return !NowPlayingNotifyAudio && TimeSpan.Zero < Time;
    }


    [RelayCommand(CanExecute = nameof(CanExecuteRewindTimer))]
    void RewindTimer()
    {
        _oneShotTimerLifetimeManager.RewindTimer(Entity, IsRunning);
        (IsTimerActive, EndTime, RemainingTime) = _oneShotTimerLifetimeManager.GetTimerRunningInfo(Entity);
#if DEBUG
        _sw.Reset();
#endif
    }

    bool CanExecuteRewindTimer()
    {
        return IsTimerActive && !NowPlayingNotifyAudio;
    }

    //[RelayCommand]
    //void ShowWithCompactOverlay()
    //{

    //}

    //[RelayCommand]
    //void ShowWithFillWindow()
    //{

    //}

    //[RelayCommand]
    //void ShowWithDefault()
    //{

    //}

    public void Dispose()
    {
        _disposables.Dispose();
    }



    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RewindTimerCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleTimerStartAndStopCommand))]
    public partial bool NowPlayingNotifyAudio { get; set; }

    [RelayCommand]
    public async Task DismissNotification()
    {
        await _oneShotTimerLifetimeManager.StopNotifyAudioAsync(Entity);
        RewindTimer();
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
