using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Contracts.Services;
using static VoiceOfClock.Core.Contracts.Services.ITimeTriggerServiceBase<System.Guid>;

namespace VoiceOfClock.Core.Models.Timers;

public sealed partial class AlarmTimerLifetimeManager     
    : IApplicationLifeCycleAware
    , IRecipient<ActiveTimerCollectionRequestMessage>
    , IRecipient<ToastNotificationActivatedMessage>
{
    private readonly IMessenger _messenger;
    private readonly ILocalizationService _localizationService;
    private readonly Lazy<ISoundContentPlayerService> _soundContentPlayerService;
    private readonly ITimeTriggerService _timeTriggerService;
    private readonly TimerSettings _timerSettings;
    private readonly IToastNotificationService _toastNotificationService;
    private readonly AlarmTimerRepository _alarmTimerRepository;

    public const string TimeTriggerGroupId = "Alarm";
    
    public AlarmTimerLifetimeManager(    
        IMessenger messenger
        , ILocalizationService localizationService
        , Lazy<ISoundContentPlayerService> soundContentPlayerService       
        , ITimeTriggerService timeTriggerService
        , TimerSettings timerSettings
        , IToastNotificationService toastNotificationService
        , AlarmTimerRepository alarmTimerRepository
        )
    {
        _messenger = messenger;
        _localizationService = localizationService;
        _soundContentPlayerService = soundContentPlayerService;
        _timeTriggerService = timeTriggerService;
        _timerSettings = timerSettings;
        _toastNotificationService = toastNotificationService;
        _alarmTimerRepository = alarmTimerRepository;

        _timeTriggerService.TimeTriggered += OnTimeTriggered;
        _timeTriggerService.TimePreparing += OnTimePreparing;
        _timerSettings.PropertyChanged += OnTimerSettingsPropertyChanged;
    }

    void IRecipient<ToastNotificationActivatedMessage>.Receive(ToastNotificationActivatedMessage message)
    {
        var e = message.Value;
        if (e.IsHandled) { return; }

        var args = e.Args;
        var props = e.Props;
        if (!IToastNotificationService.IsContainAction(args, TimersToastNotificationConstants.ArgumentValue_Alarm))
        {
            return;
        }
        string timerId = args[TimersToastNotificationConstants.ArgumentKey_TimerId];
        Guid entityId = Guid.Parse(timerId);
        AlarmTimerEntity? timer = _alarmTimerRepository.FindById(entityId);
        if (timer is null)
        {
            return;
        }

        CancelTimerPlayingAudio(timer, NotifyAudioEndedReason.CancelledByUser);
        if (args.ContainsKey(TimersToastNotificationConstants.ArgumentKey_SnoozeStop))
        {
            MarkTimerChecked(timer);
            e.IsHandled = true;
            return;
        }
        else if (args.ContainsKey(TimersToastNotificationConstants.ArgumentKey_SnoozeAgain))
        {
            TimeSpan snooze = TimeSpan.Parse((string)props[TimersToastNotificationConstants.PropsKey_SnoozeTimeComboBox_Id]);
            SetAlarmTimeTrigger(timer, DateTime.Now + snooze);
            e.IsHandled = true;
            return;
        }
    }

    private void OnTimerSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TimerSettings.AudioFilePreparationLeadSeconds)) { return; }

        foreach (var timer in GetAlarmTimers())
        {
            if (_timeTriggerService.GetTimeTrigger(timer.Id) is { } triggerTime)
            {
                SetAlarmTimeTrigger(timer, triggerTime);
            }
        }
    }

    private void OnTimeTriggered(object? sender, TimeTriggeredEventArgs e)
    {
        if (e.GroupId != TimeTriggerGroupId) { return; }
        
        AlarmTimerEntity? timer = _alarmTimerRepository.FindById(e.Id);        
        if (timer == null) { return; }

        if (timer.TimeZoneId != null
            && TimeZoneInfo.Local.Id != timer.TimeZoneId)
        {
            var targetTZTime = TimeZoneInfo.ConvertTime(e.TriggerTime, TimeZoneInfo.Local, TimeZoneInfo.FindSystemTimeZoneById(timer.TimeZoneId));
            _toastNotificationService.ShowAlarmToastNotification(timer, targetTZTime);
        }
        else
        {
            _toastNotificationService.ShowAlarmToastNotification(timer, e.TriggerTime);
        }

        PlayTimerSound(timer);
    }

    private async void OnTimePreparing(object? sender, TimeTriggeredEventArgs e)
    {
        if (e.GroupId != TimeTriggerGroupId) { return; }

        var timer = _alarmTimerRepository.FindById(e.Id);
        if (timer is null || timer.SoundSourceType != SoundSourceType.AudioFile) { return; }

        try
        {
            await _soundContentPlayerService.Value.PrepareSoundContentAsync(timer.SoundSourceType, timer.SoundContent);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to prepare alarm audio for {timer.Id}: {ex}");
        }
    }



    void IApplicationLifeCycleAware.Initialize()
    {
        _messenger.RegisterAll(this);
    }

    void IApplicationLifeCycleAware.Resuming() { }

    void IApplicationLifeCycleAware.Suspending() { }

    
    void IRecipient<ActiveTimerCollectionRequestMessage>.Receive(ActiveTimerCollectionRequestMessage message)
    {
        foreach (var timer in GetAlarmTimers())
        {
            if (timer.IsEnabled)
            {
                message.Reply(timer);
            }
        }
    }

    private void CancelTimerPlayingAudio(AlarmTimerEntity entity, NotifyAudioEndedReason endedReason)
    {
        if (_playCancelMap.Remove(entity.Id, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();

            _messenger.Send(new NotifyAudioEndedMessage(entity, endedReason));
        }
    }

    private readonly Dictionary<Guid, CancellationTokenSource> _playCancelMap = new();

    private async void PlayTimerSound(AlarmTimerEntity entity)
    {
        CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.CancelledFromNextNotify);
        CancellationTokenSource cts = new CancellationTokenSource();
        _playCancelMap.Add(entity.Id, cts);
        CancellationToken ct = cts.Token;
        try
        {
            _messenger.Send(new NotifyAudioStartingMessage(entity));
            await _soundContentPlayerService.Value.PlaySoundContentAsync(entity.SoundSourceType, entity.SoundContent, cancellationToken: ct);
            if (_playCancelMap.TryGetValue(entity.Id, out var currentCts) && ReferenceEquals(currentCts, cts))
            {
                CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.Completed);
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            CancelTimerPlayingAudio(entity, NotifyAudioEndedReason.Unknown);
        }
    }

    public bool GetNowPlayingAudio(AlarmTimerEntity entity)
    {
        return _playCancelMap.ContainsKey(entity.Id);
    }

    private DateTime CulcNextTime(AlarmTimerEntity timer)
    {
        if (timer.TimeZoneId != null
            && TimeZoneInfo.Local.Id != timer.TimeZoneId
            )
        {
            return TimeHelpers.CulcNextTimeWithTimeZone(
                DateTimeOffset.Now, 
                timer.TimeOfDay.ToTimeSpan(), 
                timer.EnabledDayOfWeeks, 
                TimeZoneInfo.Local, 
                TimeZoneInfo.FindSystemTimeZoneById(timer.TimeZoneId)
                );
        }
        else
        {
            return TimeHelpers.CulcNextTime(DateTime.Now, timer.TimeOfDay.ToTimeSpan(), timer.EnabledDayOfWeeks);
        }
    }

    public async Task TimerCheckedAsync(AlarmTimerEntity timer)
    {
        MarkTimerChecked(timer);
        await _toastNotificationService.HideNotifyAsync(timer);
    }

    private void MarkTimerChecked(AlarmTimerEntity timer)
    {
        if (timer.IsEnabled )
        {
            if (timer.EnabledDayOfWeeks.Any())
            {
                var nextAlarmTime = CulcNextTime(timer);
                SetAlarmTimeTrigger(timer, nextAlarmTime);
            }
            else
            {
                timer.IsEnabled = false;
                UpdateAlarmTimer(timer);
            }
        }

        CancelTimerPlayingAudio(timer, NotifyAudioEndedReason.CancelledByUser);
    }

    public async Task<DateTime> SetSnoozeAsync(AlarmTimerEntity timer)
    {
        CancelTimerPlayingAudio(timer, NotifyAudioEndedReason.CancelledByUser);
        await _toastNotificationService.HideNotifyAsync(timer);
        var nextAlarmTime = DateTime.Now + timer.Snooze ?? throw new InvalidOperationException();
        SetAlarmTimeTrigger(timer, nextAlarmTime);
        return nextAlarmTime;
    }    
   
    public List<AlarmTimerEntity> GetAlarmTimers()
    {
        return _alarmTimerRepository.ReadAllItems();
    }

    public AlarmTimerEntity CreateAlarmTimer(string title, TimeOnly timeOfDay, DayOfWeek[] enabledDayOfWeeks, TimeSpan? snoozeTime, SoundSourceType soundSourceType, string soundContent, bool isEnabled = true, string? timeZoneId = null)
    {
        AlarmTimerEntity newEntity = _alarmTimerRepository.CreateItem(new AlarmTimerEntity
        {
            Title = title,
            TimeOfDay = timeOfDay,
            EnabledDayOfWeeks = enabledDayOfWeeks,
            Snooze = snoozeTime,
            SoundSourceType = soundSourceType,
            SoundContent = soundContent,            
            IsEnabled = isEnabled,
            Order = int.MaxValue,
            TimeZoneId = timeZoneId
        });

        // 並び順を確実に指定する
        foreach (var (timer, index) in _alarmTimerRepository.ReadAllItems().OrderBy(x => x.Order).Select((x, i) => (x, i)))
        {
            timer.Order = index;
            _alarmTimerRepository.UpdateItem(timer);
        }

        if (newEntity.IsEnabled && newEntity.EnabledDayOfWeeks.Any())
        {
            SetAlarmTimeTrigger(newEntity, CulcNextTime(newEntity));
        }

        return newEntity;
    }

    public bool DeleteAlarmTimer(AlarmTimerEntity entity)
    {
        var result = _alarmTimerRepository.DeleteItem(entity.Id);

        _timeTriggerService.DeleteTimeTrigger(entity.Id, TimeTriggerGroupId);

        return result;
    }

    public void UpdateAlarmTimer(AlarmTimerEntity entity)
    {
        _alarmTimerRepository.UpdateItem(entity);
        _messenger.Send(new AlarmTimerUpdatedMessage(entity));
       
        if (entity.IsEnabled)
        {
            SetAlarmTimeTrigger(entity, CulcNextTime(entity));
        }
        else
        {
            _timeTriggerService.DeleteTimeTrigger(entity.Id);
        }        
    }

    private void SetAlarmTimeTrigger(AlarmTimerEntity timer, DateTime triggerTime)
    {
        TimeSpan? preparationLeadTime = timer.SoundSourceType == SoundSourceType.AudioFile && _timerSettings.AudioFilePreparationLeadSeconds > 0
            ? TimeSpan.FromSeconds(_timerSettings.AudioFilePreparationLeadSeconds)
            : null;

        _timeTriggerService.SetTimeTrigger(timer.Id, triggerTime, TimeTriggerGroupId, preparationLeadTime);
    }

}
