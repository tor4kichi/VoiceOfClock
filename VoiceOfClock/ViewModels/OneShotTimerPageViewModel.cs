using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using I18NPortable;
using Microsoft.UI.Dispatching;
using R3;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Contracts.Services;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Core.Models.Timers;

namespace VoiceOfClock.ViewModels;

public sealed partial class OneShotTimerPageViewModel 
    : ObservableRecipient
    , IRecipient<OneShotTimerCheckedMessage>
    , IRecipient<NotifyAudioStartingMessage>
    , IRecipient<NotifyAudioEndedMessage>
{
    private readonly OneShotTimerLifetimeManager _oneShotTimerLifetimeManager;
    private readonly IOneShotTimerDialogService _oneShotTimerDialogService;
    private readonly IStoreLisenceService _storeLisenceService;
    private readonly DispatcherQueueTimer _timer;

    public ObservableCollection<OneShotTimerViewModel> Timers { get; }
    //public ReadOnlyObservableCollection<OneShotTimerViewModel> Timers { get; }
    public TimerSettings TimerSettings { get; }

    private readonly BindableReactiveProperty<bool> _someTimerIsActive = new(false);
    public IReadOnlyBindableReactiveProperty<bool> SomeTimerIsActive => _someTimerIsActive;


    public OneShotTimerViewModel InstantOneShotTimer { get; }

    public OneShotTimerPageViewModel(
        IOneShotTimerDialogService oneShotTimerDialogService
        , IStoreLisenceService storeLisenceService
        , OneShotTimerLifetimeManager oneShotTimerLifetimeManager
        , TimerSettings timerSettings
        )
    {
        _oneShotTimerDialogService = oneShotTimerDialogService;
        _storeLisenceService = storeLisenceService;
        _oneShotTimerLifetimeManager = oneShotTimerLifetimeManager;
        TimerSettings = timerSettings;
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Tick += OnTimerTick;
        _timer.Interval = TimeSpan.FromSeconds(1d / 6);
        Timers = new ObservableCollection<OneShotTimerViewModel>(
            _oneShotTimerLifetimeManager.GetOneShotTimers()
            .OrderBy(x => x.Order)
            .Select(ToTimerViewModel)
            );
        //Timers = new(Timers);

        InstantOneShotTimer = new OneShotTimerViewModel(_oneShotTimerLifetimeManager.InstantOneShotTimer, _oneShotTimerLifetimeManager, Messenger, deleteTimerCommand);
    }

    private OneShotTimerViewModel ToTimerViewModel(OneShotTimerEntity entity)
    {
        return new OneShotTimerViewModel(entity, _oneShotTimerLifetimeManager, Messenger, DeleteTimerCommand);
    }

    protected override void OnActivated()
    {
        Timers.CollectionChanged += Timers_CollectionChanged;
        foreach (var timer in Timers)
        {
            timer.PropertyChanged += Timer_PropertyChanged;
        }
        InstantOneShotTimer.PropertyChanged += InstantOneShotTimer_PropertyChanged;
        UpdateSomeTimerIsActive();
        _timer.Start();
        base.OnActivated();

    }

    protected override void OnDeactivated()
    {
        _timer.Stop();
        Timers.CollectionChanged -= Timers_CollectionChanged;
        foreach (var timer in Timers)
        {
            timer.PropertyChanged -= Timer_PropertyChanged;
        }
        InstantOneShotTimer.PropertyChanged -= InstantOneShotTimer_PropertyChanged;
        base.OnDeactivated();
    }

    private void Timers_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (OneShotTimerViewModel timer in e.OldItems)
            {
                timer.PropertyChanged -= Timer_PropertyChanged;
            }
        }
        if (e.NewItems is not null)
        {
            foreach (OneShotTimerViewModel timer in e.NewItems)
            {
                timer.PropertyChanged += Timer_PropertyChanged;
            }
        }
        UpdateSomeTimerIsActive();
    }

    private void Timer_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null || e.PropertyName == nameof(OneShotTimerViewModel.IsRunning))
        {
            UpdateSomeTimerIsActive();
        }
    }

    private void UpdateSomeTimerIsActive()
    {
        _someTimerIsActive.Value = Timers.Any(x => x.IsRunning);
    }

    private void InstantOneShotTimer_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OneShotTimerViewModel.Time))
        {
            InstantOneShotTimer.Entity.Time = InstantOneShotTimer.Time;
            _oneShotTimerLifetimeManager.UpdateTimer(InstantOneShotTimer.Entity);
            InstantOneShotTimer.RemainingTime = InstantOneShotTimer.Time;
        }
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (InstantOneShotTimer.IsRunning)
        {
            InstantOneShotTimer.UpdateRemainingTime();
        }
        foreach (var timerVM in Timers)
        {
            if (timerVM.IsRunning)
            {
                timerVM.UpdateRemainingTime();
            }
        }
    }

    void IRecipient<OneShotTimerCheckedMessage>.Receive(OneShotTimerCheckedMessage message)
    {
        var sourceEntity = message.Value;
        var timerVM = Timers.FirstOrDefault(x => x.Entity.Id == sourceEntity.Id)
            ?? (InstantOneShotTimer.Entity.Id == sourceEntity.Id ? InstantOneShotTimer : null)
            ;

        Guard.IsNotNull(timerVM);

        timerVM.IsRunning = false;

        var destEntity = timerVM.Entity;
        destEntity.Title = sourceEntity.Title;
        destEntity.Time = sourceEntity.Time;
        destEntity.Order = sourceEntity.Order;
        destEntity.SoundContent = sourceEntity.SoundContent;
        destEntity.SoundSourceType = sourceEntity.SoundSourceType;

        timerVM.RefrectValues();
        timerVM.UpdateRemainingTime();
    }


    void IRecipient<NotifyAudioStartingMessage>.Receive(NotifyAudioStartingMessage message)
    {
        var sourceEntity = message.Value;
        var timerVM = Timers.FirstOrDefault(x => x.Entity.Id == sourceEntity.Id)
            ?? (sourceEntity.Id == InstantOneShotTimer.Entity.Id ? InstantOneShotTimer : null)
            ;

        if (timerVM == null) { return; }

        timerVM.OnNotifyAudioStarting();
    }

    void IRecipient<NotifyAudioEndedMessage>.Receive(NotifyAudioEndedMessage message)
    {
        var sourceEntity = message.Value;
        var timerVM = Timers.FirstOrDefault(x => x.Entity.Id == sourceEntity.Id)
            ?? (sourceEntity.Id == InstantOneShotTimer.Entity.Id ? InstantOneShotTimer : null)
            ;

        if (timerVM == null) { return; }

        timerVM.OnNotifyAudioEnded();
    }

    [RelayCommand]
    async Task AddTimer()
    {
        if (PurchaseItemsConstants.IsTrialLimitationEnabled)
        {
            await _storeLisenceService.EnsureInitializeAsync();
            if (_storeLisenceService.IsTrial.CurrentValue && _oneShotTimerLifetimeManager.GetTimersCount() >= PurchaseItemsConstants.Trial_TimersLimitationCount)
            {
                var (isSuccess, error) = await _storeLisenceService.RequestPurchaiceLisenceAsync("PurchaseDialog_TitleOnInteractFromUser".Translate());
                if (!isSuccess)
                {
                    return;
                }
            }
        }

        var result = await _oneShotTimerDialogService.ShowEditTimerAsync("OneShotTimerAddDialog_Title".Translate(), "", TimeSpan.FromMinutes(3), SoundSourceType.System, WindowsNotificationSoundType.Default.ToString());
        if (result.IsConfirmed)
        {
            var newEntity = _oneShotTimerLifetimeManager.CreateTimer(result.Title, result.Time, result.SoundSourceType, result.SoundParameter);
            Timers.Add(ToTimerViewModel(newEntity));
        }
    }

    [ObservableProperty]
    public partial bool NowEditting { get; set; }

    [RelayCommand]
    async Task EditTimer(OneShotTimerViewModel timerVM)
    {
        if (timerVM.IsRunning) { return; }        
        if (timerVM.NowPlayingNotifyAudio) 
        {
            if (timerVM.DismissNotificationCommand.CanExecute(null))
            {
                timerVM.DismissNotificationCommand.Execute(null);
            }
            return; 
        }

        var result = await _oneShotTimerDialogService.ShowEditTimerAsync(
            "OneShotTimerEditDialog_Title".Translate(),
            timerVM.Title,
            timerVM.Time,
            timerVM.Entity.SoundSourceType,
            timerVM.Entity.SoundContent            
            );
        if (result.IsConfirmed)
        {
            var entity = timerVM.Entity;            
            entity.Title = result.Title;
            entity.Time = result.Time;                
            entity.SoundSourceType = result.SoundSourceType;
            entity.SoundContent = result.SoundParameter;

            timerVM.RefrectValues();
            _oneShotTimerLifetimeManager.UpdateTimer(timerVM.Entity);
            
        }
    }

    [RelayCommand]
    void DeleteTimer(OneShotTimerViewModel timerVM)
    {
        _oneShotTimerLifetimeManager.DeleteTimer(timerVM.Entity);
        Timers.Remove(timerVM);
    }
    

    [RelayCommand]
    void DeleteToggle()
    {
        NowEditting = !NowEditting;
        foreach (var timer in Timers ?? Enumerable.Empty<OneShotTimerViewModel>())
        {
            timer.IsEditting = NowEditting;
        }
    }    
}
