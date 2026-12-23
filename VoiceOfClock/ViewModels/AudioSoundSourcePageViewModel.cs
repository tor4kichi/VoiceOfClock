using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using I18NPortable;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

using System.Text;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Core.Models.Timers;
using R3;
namespace VoiceOfClock.ViewModels;


public sealed partial class AudioSoundSourcePageViewModel : ObservableRecipient
{
    private readonly AudioSoundSourceRepository _audioSoundSourceRepository;
    private readonly IAudioSoundSourceDialogService _audioSoundSourceDialogService;

    public ReadOnlyObservableCollection<object> Items { get; }

    private readonly ObservableCollection<object> _items;

    [ObservableProperty]
    public partial AudioSoundSourceViewModel? SelectedAudioSoundSourceVM { get; set; }

    public AudioSoundSourcePageViewModel(
        AudioSoundSourceRepository audioSoundSourceRepository
        , IAudioSoundSourceDialogService audioSoundSourceDialogService
        )
    {
        _audioSoundSourceRepository = audioSoundSourceRepository;
        _audioSoundSourceDialogService = audioSoundSourceDialogService;
        _items = new ObservableCollection<object>();
        Items = new ReadOnlyObservableCollection<object>(_items);
    }

    protected override void OnActivated()
    {
        _items.Add(null);
        List<AudioSoundSourceEntity> entities = _audioSoundSourceRepository.ReadAllItems();
        foreach (var item in entities)
        {
            var itemVM = new AudioSoundSourceViewModel(item, _audioSoundSourceRepository);
            _items.Add(itemVM);
        }
        
        base.OnActivated();
    }

    protected override void OnDeactivated()
    {
        foreach (var item in Items)
        {
            //(item as IDisposable)?.Dispose();
        }
        _items.Clear();
        base.OnDeactivated();
    }


    [RelayCommand]
    async Task AddNewAudioSoundSource()
    {
        if (await _audioSoundSourceDialogService.ChoiceFileAsync("AudioSoundSource_DialogTitle_New".Translate()) is not { } file)
        {
            return;
        }

        var musicProps = await file.Properties.GetMusicPropertiesAsync();
        var newEntity = _audioSoundSourceRepository.CreateItem(
            new AudioSoundSourceEntity(
                file.Path
                , musicProps.Duration
                )
            {
                Title = string.IsNullOrWhiteSpace(musicProps.Title)
                    ? Path.GetFileNameWithoutExtension(file.Name)
                    : musicProps.Title,
                AudioSpan = new AudioSpan(TimeSpan.Zero, musicProps.Duration),
                SoundVolume = 1.0,
            });

        var itemVM = new AudioSoundSourceViewModel(newEntity, _audioSoundSourceRepository);
        _items.Add(itemVM);
        await EditAudioSoundSource(itemVM);
    }

    [RelayCommand]
    async Task EditAudioSoundSource(AudioSoundSourceViewModel itemVM)
    {
        var result = await _audioSoundSourceDialogService.ShowAsync(itemVM.FilePath, itemVM.Duration, itemVM.AudioSpanBegin, itemVM.AudioSpanEnd, itemVM.Title ?? string.Empty, itemVM.SoundVolume);
        if (result.IsConfirmed)
        {
            using (itemVM.DeferUpdate())
            {
                itemVM.Title = result.Title;
                itemVM.Duration = result.Duration;
                itemVM.FilePath = result.FilePath;
                itemVM.AudioSpanBegin = result.AudioSpan.Begin;
                itemVM.AudioSpanEnd = result.AudioSpan.End;        
                itemVM.SoundVolume = result.SoundVolume;
            }
        }
    }

    [RelayCommand]
    void DeleteAudioSoundSource(AudioSoundSourceViewModel itemVM)
    {
        // TODO: オーディオソースを利用しているタイマーを列挙する
        _audioSoundSourceRepository.DeleteItem(itemVM.Entity.Id);
        _items.Remove(itemVM);
    }
}


public sealed partial class AudioSoundSourceViewModel : DeferUpdatable
{
    public AudioSoundSourceViewModel(
        AudioSoundSourceEntity entity, 
        AudioSoundSourceRepository repository
        )
    {
        Entity = entity;
        _repository = repository;
        FilePath = Entity.FilePath;
        Duration = Entity.Duration;
        AudioSpanEnd = Entity.AudioSpan.End;
        AudioSpanBegin = Entity.AudioSpan.Begin;
        Title = Entity.Title;
        SoundVolume = Entity.SoundVolume;
        RangedDuration = ConvertRangedDurationTime();
    }

    public AudioSoundSourceEntity Entity { get; }
    private readonly AudioSoundSourceRepository _repository;

    void Save()
    {
        _repository.UpdateItem(Entity);
    }

    protected override void OnDeferUpdate()
    {
        Save();
    }

    [ObservableProperty]
    public partial string FilePath { get; set; }

    partial void OnFilePathChanged(string value)
    {
        Entity.FilePath = value;
        
        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }

    [ObservableProperty]
    public partial TimeSpan Duration { get; set; }

    partial void OnDurationChanged(TimeSpan value)
    {
        Entity.Duration= value;
        RangedDuration = ConvertRangedDurationTime();

        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }

    [ObservableProperty]
    public partial TimeSpan AudioSpanBegin { get; set; }

    partial void OnAudioSpanBeginChanged(TimeSpan value)
    {
        Entity.AudioSpan = Entity.AudioSpan with { Begin = value };
        RangedDuration = ConvertRangedDurationTime();

        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }


    [ObservableProperty]
    public partial TimeSpan AudioSpanEnd { get; set; }

    partial void OnAudioSpanEndChanged(TimeSpan value)
    {
        Entity.AudioSpan = Entity.AudioSpan with { End = value };
        RangedDuration = ConvertRangedDurationTime();

        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }

    [ObservableProperty]
    public partial string? Title { get; set; }

    partial void OnTitleChanged(string? value)
    {
        Entity.Title = value;

        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }


    [ObservableProperty]
    public partial double SoundVolume { get; set; }

    partial void OnSoundVolumeChanged(double value)
    {
        Entity.SoundVolume = value;
        
        if (!NowDeferUpdateRequested)
        {
            Save();
        }
    }

    public string ConvertShortTime(TimeSpan time)
    {
        return time.TrimMilliSeconds().ToString("T");
    }


    [ObservableProperty]
    public partial TimeSpan RangedDuration { get; set; }

    public TimeSpan ConvertRangedDurationTime()
    {
        var beginTime = AudioSpanBegin;
        var endTime = AudioSpanEnd;
        if (beginTime ==  TimeSpan.Zero
            && endTime == Duration
            )
        {
            // 全体 Durationを返す
            return Duration;
        }
        else if (beginTime == endTime)
        {
            // BeginTimeからDurationまでの長さ
            return (Duration - beginTime);
        }
        else
        {
            var duration = endTime - beginTime;
            Guard.IsGreaterThan(duration, TimeSpan.Zero);
            return duration;
        }
    }
}

public abstract class DeferUpdatable : ObservableObject
{
    public IDisposable DeferUpdate()
    {
        Guard.IsFalse(NowDeferUpdateRequested, nameof(NowDeferUpdateRequested));

        NowDeferUpdateRequested = true;
        return Disposable.Create(OnDeferUpdate_Internal);
    }

    bool _nowDeferUpdateRequested;
    protected bool NowDeferUpdateRequested
    {
        get => _nowDeferUpdateRequested;
        private set => _nowDeferUpdateRequested = value;
    }

    private void OnDeferUpdate_Internal()
    {
        NowDeferUpdateRequested = false;
        OnDeferUpdate();
    }
    protected abstract void OnDeferUpdate();
}