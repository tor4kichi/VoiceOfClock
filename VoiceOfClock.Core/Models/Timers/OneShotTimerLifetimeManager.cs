using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VoiceOfClock.Core.Contracts.Services;
using VoiceOfClock.Core.Contracts.Models;
using static VoiceOfClock.Core.Contracts.Services.ITimeTriggerServiceBase<System.Guid>;
using System.Diagnostics;
using System.Timers;

namespace VoiceOfClock.Core.Models.Timers;

public sealed class OneShotTimerLifetimeManager 
    : IApplicationLifeCycleAware   
    , IRecipient<ActiveTimerCollectionRequestMessage>
    , IRecipient<ToastNotificationActivatedMessage>
{ 
    private readonly ITimeTriggerService _timeTriggerService;
    private readonly Lazy<ISoundContentPlayerService> _soundContentPlayerService;
    private readonly IToastNotificationService _toastNotificationService;
    private readonly OneShotTimerRepository _oneShotTimerRepository;
    private readonly OneShotTimerRunningRepository _oneShotTimerRunningRepository;
    private readonly TimerSettings _timerSettings;
    private readonly IMessenger _messenger;

    private const string TimeTriggerGroupId = "OneShot";

    public OneShotTimerLifetimeManager(
        IMessenger messenger,
        ITimeTriggerService timeTriggerService,
        Lazy<ISoundContentPlayerService> soundContentPlayerService,
        IToastNotificationService toastNotificationService,
        OneShotTimerRepository oneShotTimerRepository,
        OneShotTimerRunningRepository oneShotTimerRunningRepository,
        TimerSettings timerSettings
        )
    {
        _messenger = messenger;
        _timeTriggerService = timeTriggerService;
        _soundContentPlayerService = soundContentPlayerService;
        _toastNotificationService = toastNotificationService;
        _oneShotTimerRepository = oneShotTimerRepository;
        _oneShotTimerRunningRepository = oneShotTimerRunningRepository;
        _timerSettings = timerSettings;
        _timeTriggerService.TimeTriggered += OnTimeTriggered;
        _timeTriggerService.TimePreparing += OnTimePreparing;
        _timerSettings.PropertyChanged += OnTimerSettingsPropertyChanged;

        InstantOneShotTimer = _oneShotTimerRepository.GetInstantTimer() ?? new OneShotTimerEntity()
        {
            Id = Guid.NewGuid(),
            SoundSourceType = SoundSourceType.System,
            SoundContent = WindowsNotificationSoundType.Default.ToString(),
            Time = TimeSpan.FromMinutes(3),                        
        };
    }

    public OneShotTimerEntity InstantOneShotTimer { get; } 

    public void SaveInstantOneShotTimer()
    {
        _oneShotTimerRepository.SaveInstantTimer(InstantOneShotTimer);
    }

    void IRecipient<ToastNotificationActivatedMessage>.Receive(ToastNotificationActivatedMessage message)
    {
        var e = message.Value;
        if (e.IsHandled) { return; }


        var args = e.Args;
        var props = e.Props;
        if (!IToastNotificationService.IsContainAction(args, TimersToastNotificationConstants.ArgumentValue_OneShot)) { return; }
        
        if (args.TryGetValue(TimersToastNotificationConstants.ArgumentKey_TimerId, out string? timerId))
        {
            Guid entityId = Guid.Parse(timerId);
            var entity = entityId == InstantOneShotTimer.Id ? InstantOneShotTimer : _oneShotTimerRepository.FindById(entityId);
            Guard.IsNotNull(entity);
            CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.CancelledByUser);
            _messenger.Send(new OneShotTimerCheckedMessage(entity));

            e.IsHandled = true;
        }
    }

    private void OnTimerSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TimerSettings.AudioFilePreparationLeadSeconds)) { return; }

        foreach (var entity in GetOneShotTimers().Append(InstantOneShotTimer))
        {
            if (_timeTriggerService.GetTimeTrigger(entity.Id) is { } triggerTime)
            {
                SetOneShotTimeTrigger(entity, triggerTime);
            }
        }
    }

    private async void OnTimePreparing(object? sender, TimeTriggeredEventArgs e)
    {
        if (e.GroupId != TimeTriggerGroupId) { return; }

        var entity = e.Id == InstantOneShotTimer.Id ? InstantOneShotTimer : _oneShotTimerRepository.FindById(e.Id);
        if (entity is null || entity.SoundSourceType != SoundSourceType.AudioFile) { return; }

        try
        {
            await _soundContentPlayerService.Value.PrepareSoundContentAsync(entity.SoundSourceType, entity.SoundContent);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to prepare one-shot timer audio for {entity.Id}: {ex}");
        }
    }

    private void OnTimeTriggered(object? sender, TimeTriggeredEventArgs e)
    {
        if (e.GroupId != TimeTriggerGroupId) { return; }
        
        var entity = e.Id == InstantOneShotTimer.Id ? InstantOneShotTimer : _oneShotTimerRepository.FindById(e.Id);
        Guard.IsNotNull(entity);
        if (DateTime.Now - e.TriggerTime < TimeSpan.FromSeconds(3))
        {
            _toastNotificationService.ShowOneShotTimerToastNotification(entity);
            PlayTimerSound(entity);
        }
        else
        {
            // TODO: アプリ終了後に時間経過を検知した場合の挙動
            // 鳴動している状態の表現が必要 #
            RewindTimer(entity, true);
        }
    }

    public async Task StopNotifyAudioAsync(OneShotTimerEntity entity)
    {
        CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.CancelledByUser);
        await _toastNotificationService.HideNotifyAsync(entity);
    }

    private void CancelTimerPlayingAudio(OneShotTimerEntity entity, NotifyAudioEndedReason endedReason)
    {
        if (_playCancelMap.Remove(entity.Id, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();

            _messenger.Send(new NotifyAudioEndedMessage(entity, endedReason));
        }
    }

    private readonly Dictionary<Guid, CancellationTokenSource> _playCancelMap = new();
    
    private async void PlayTimerSound(OneShotTimerEntity entity)
    {
        CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.CancelledFromNextNotify);
        CancellationTokenSource cts = new CancellationTokenSource();
        _playCancelMap.Add(entity.Id, cts);
        CancellationToken ct = cts.Token;
        
        try
        {
            _messenger.Send(new NotifyAudioStartingMessage(entity));
            await _soundContentPlayerService.Value.PlaySoundContentAsync(entity.SoundSourceType, entity.SoundContent, cancellationToken: ct);
            CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.Completed);
        }
        catch (OperationCanceledException) { }
        catch
        {
            CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.Unknown);
        }
    }

    public bool GetNowPlayingAudio(OneShotTimerEntity entity)
    {
        return _playCancelMap.ContainsKey(entity.Id);
    }

    void IApplicationLifeCycleAware.Initialize()
    {
        _messenger.RegisterAll(this);
    }

    void IApplicationLifeCycleAware.Resuming() { }

    void IApplicationLifeCycleAware.Suspending() { }

    
    void IRecipient<ActiveTimerCollectionRequestMessage>.Receive(ActiveTimerCollectionRequestMessage message)
    {
        if (TimerIsRunning(InstantOneShotTimer))
        {
            message.Reply(InstantOneShotTimer);
        }

        foreach (var timer in GetOneShotTimers())
        {            
            if (TimerIsRunning(timer))
            {
                message.Reply(timer);
            }
        }
    }

    public OneShotTimerEntity CreateTimer(string title, TimeSpan time, SoundSourceType soundSourceType, string soundParameter)
    {
        var entity = _oneShotTimerRepository.CreateItem(new OneShotTimerEntity() 
        {
            Title = title, 
            Time = time,
            SoundSourceType = soundSourceType,
            SoundContent = soundParameter,
            Order = int.MaxValue,            
        });

        // 並び順を確実に指定する
        foreach (var (timer, index) in _oneShotTimerRepository.ReadAllItems().OrderBy(x => x.Order).Select((x, i) => (x, i)))
        {
            timer.Order = index;
            _oneShotTimerRepository.UpdateItem(timer);
        }

        return entity;
    }

    public void DeleteTimer(OneShotTimerEntity entity)
    {
        if (entity.Id == InstantOneShotTimer.Id) { throw new InvalidOperationException(); }

        _oneShotTimerRepository.DeleteItem(entity.Id);
        _oneShotTimerRunningRepository.DeleteItem(entity.Id);

        _timeTriggerService.DeleteTimeTrigger(entity.Id, TimeTriggerGroupId);
    }

    public void UpdateTimer(OneShotTimerEntity entity)
    {
        if (entity.Id == InstantOneShotTimer.Id)
        {
            SaveInstantOneShotTimer();
        }
        else
        {
            _oneShotTimerRepository.UpdateItem(entity);
        }

        if (_oneShotTimerRunningRepository.FindById(entity.Id) is { }  runningEntity)
        {
            if (runningEntity.Time != entity.Time)
            {
                _oneShotTimerRunningRepository.DeleteItem(entity.Id);
            }
        }
    }

    public void UpdateRunningTimer(OneShotTimerEntity entity, TimeSpan remainingTime)
    {
        if (_oneShotTimerRunningRepository.FindById(entity.Id) is { } runningEntity)
        {
            runningEntity.Time = remainingTime;
            _oneShotTimerRunningRepository.UpdateItem(runningEntity);
        }
    }

    public List<OneShotTimerEntity> GetOneShotTimers()
    {
        return _oneShotTimerRepository.ReadAllItems();
    }

    public void StartTimer(OneShotTimerEntity entity, TimeSpan? lastRemainingTime = null)
    {
        var runningEntity = _oneShotTimerRunningRepository.FindById(entity.Id);
        TimeSpan timerDuration = lastRemainingTime ?? entity.Time;
        if (runningEntity == null)
        {
            _oneShotTimerRunningRepository.CreateItem(new OneShotTimerRunningEntity { Id = entity.Id, Time = timerDuration, IsRunning = true });
        }
        else
        {
            runningEntity.Time = timerDuration;
            runningEntity.IsRunning = true;
            _oneShotTimerRunningRepository.UpdateItem(runningEntity);
        }

        SetOneShotTimeTrigger(entity, DateTime.Now + timerDuration);
    }

    public void PauseTimer(OneShotTimerEntity entity)
    {
        if (_playCancelMap.Remove(entity.Id, out var cts))
        {
            cts.Cancel();
        }
        
        DateTime? triggerTime = _timeTriggerService.GetTimeTrigger(entity.Id);
        _timeTriggerService.DeleteTimeTrigger(entity.Id, TimeTriggerGroupId);

        if (triggerTime.HasValue)
        {
            TimeSpan remainingTime = triggerTime.Value - DateTime.Now;
            var runningEntity = _oneShotTimerRunningRepository.FindById(entity.Id);
            if (runningEntity == null)
            {
                _oneShotTimerRunningRepository.CreateItem(new OneShotTimerRunningEntity { Id = entity.Id, Time = remainingTime, IsRunning = false });
            }
            else
            {
                runningEntity.Time = remainingTime;
                runningEntity.IsRunning = false;
                _oneShotTimerRunningRepository.UpdateItem(runningEntity);
            }
        }       
    }
    
    public void RewindTimer(OneShotTimerEntity entity, bool isRunning)
    {       
        if (isRunning)
        {
            var runningEntity = _oneShotTimerRunningRepository.FindById(entity.Id)
                ?? new OneShotTimerRunningEntity() { Id = entity.Id };

            runningEntity.Time = entity.Time;
            runningEntity.IsRunning = true;
            _oneShotTimerRunningRepository.UpdateItem(runningEntity);
            SetOneShotTimeTrigger(entity, DateTime.Now + entity.Time);
        }

        else
        {
            _oneShotTimerRunningRepository.DeleteItem(entity.Id);
            _timeTriggerService.DeleteTimeTrigger(entity.Id, TimeTriggerGroupId);
        }

    }

    private void SetOneShotTimeTrigger(OneShotTimerEntity entity, DateTime triggerTime)
    {
        TimeSpan? preparationLeadTime = entity.SoundSourceType == SoundSourceType.AudioFile && _timerSettings.AudioFilePreparationLeadSeconds > 0
            ? TimeSpan.FromSeconds(_timerSettings.AudioFilePreparationLeadSeconds)
            : null;

        _timeTriggerService.SetTimeTrigger(entity.Id, triggerTime, TimeTriggerGroupId, preparationLeadTime);
    }



    public (bool IsRunning, DateTime? TargetTime, TimeSpan RemainingTime) GetTimerRunningInfo(OneShotTimerEntity entity)
    {
        //var runningInfo = _oneShotTimerRunningRepository.FindById(entity.Id);
        //if (runningInfo == null) { return (false, default, entity.Time); }
        if (_timeTriggerService.GetTimeTrigger(entity.Id) is { } running)
        {
            return (true, running, running - DateTime.Now);
        }
        else
        {
            return (false, default, entity.Time);
        }        
    }    

    public DateTime? GetTargetTime(OneShotTimerEntity entity)
    {
        return _timeTriggerService.GetTimeTrigger(entity.Id);
    }

    public bool TimerIsRunning(OneShotTimerEntity entity)
    {
        return _oneShotTimerRunningRepository.FindById(entity.Id)?.IsRunning ?? false;
    }

    public TimeSpan GetTimerRemainingTime(OneShotTimerEntity entity)
    {
        var runningEntity = _oneShotTimerRunningRepository.FindById(entity.Id);
        if (runningEntity is { IsRunning: false } && runningEntity.Time > TimeSpan.Zero)
        {
            return runningEntity.Time;
        }

        return entity.Time;
    }

    public int GetTimersCount()
    {
        return _oneShotTimerRepository.Count();
    }

}
