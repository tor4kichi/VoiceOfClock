using CommunityToolkit.Mvvm.DependencyInjection;
using DependencyPropertyGenerator;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Line = Microsoft.UI.Xaml.Shapes.Line;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VoiceOfClock.ViewModels;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Pickers;

namespace VoiceOfClock.Views;

[DependencyProperty<TimeSpan>("Duration")]
[DependencyProperty<string>("FilePath")]
[DependencyProperty<TimeSpan>("AudioBegin")]
[DependencyProperty<TimeSpan>("AudioEnd")]
[DependencyProperty<double>("AudioBeginSeconds")]
[DependencyProperty<double>("AudioEndSeconds")]
[DependencyProperty<TimeSpan>("AudioRangeDuration")]
[DependencyProperty<string>("Label")]
[DependencyProperty<double>("SoundVolume")]
[DependencyProperty<bool>("NowLoading")]
[DependencyProperty<TimeSpan>("CurrentPlaybackPosition")]
public sealed partial class AudioSoundSourceEditDialog : ContentDialog
{
    public AudioSoundSourceEditDialog()
    {
        this.InitializeComponent();

        Opened += AudioSoundSourceEditDialog_Opened;
        Closing += AudioSoundSourceEditDialog_Closing;
    }

    private bool _nowPositionChanging = false;
    private void PlaybackSession_PositionChanged(MediaPlaybackSession sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _nowPositionChanging = true;
            CurrentPlaybackPosition = sender.Position;
            _nowPositionChanging = false;
        });        
    }

    private void _mediaPlayer_BufferingEnded(MediaPlayer sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            NowLoading = false;
            RefreshAudioPlayPauseToggle();
        });
    }

    private void _mediaPlayer_BufferingStarted(MediaPlayer sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            NowLoading = true;
            RefreshAudioPlayPauseToggle();
        });
    }


    private CancellationTokenSource? _cts;
    private XamlRoot? _sizingXamlRoot;

    private async void AudioSoundSourceEditDialog_Opened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        _sizingXamlRoot = XamlRoot;
        _sizingXamlRoot.Changed += XamlRoot_Changed;
        UpdateDialogWidth();

        _cts = new CancellationTokenSource();
        var cancellationToken = _cts.Token;
        _mediaPlayer = Ioc.Default.GetRequiredService<MediaPlayer>();
        _mediaPlayer.AutoPlay = false;
        _mediaPlayer.Volume = SoundVolume;
        _mediaPlayer.IsLoopingEnabled = CheckBox_LoopRangePreview.IsChecked == true;

        _mediaPlayer.BufferingStarted += _mediaPlayer_BufferingStarted;
        _mediaPlayer.BufferingEnded += _mediaPlayer_BufferingEnded;
        _mediaPlayer.PlaybackSession.PositionChanged += PlaybackSession_PositionChanged;
        _mediaPlayer.PlaybackSession.PlaybackStateChanged += PlaybackSession_PlaybackStateChanged;
        CurrentPlaybackPosition = AudioBegin;
        if (File.Exists(FilePath))
        {
            var source = MediaSource.CreateFromUri(new Uri(FilePath));
            _mediaPlayer.Source = source;
            try
            {
                await source.OpenAsync().AsTask(cancellationToken);
                _mediaPlayer.PlaybackSession.Position = CurrentPlaybackPosition;
                Duration = source.Duration ?? TimeSpan.Zero;
                UpdateAudioRangeMarkers();
                SetButtonsEnabling(true);
            }
            catch (OperationCanceledException)
            {

            }
        }
        else
        {
            SetButtonsEnabling(false);

            await ChoiceFileAsync(cancellationToken);
        }
    }

    private void AudioSoundSourceEditDialog_Closing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (_sizingXamlRoot is not null)
        {
            _sizingXamlRoot.Changed -= XamlRoot_Changed;
            _sizingXamlRoot = null;
        }

        if (_cts is not null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }
        if (_mediaPlayer is not null)
        {
            _mediaPlayer.PlaybackSession.PlaybackStateChanged -= PlaybackSession_PlaybackStateChanged;
            _mediaPlayer.IsLoopingEnabled = false;
        }
        DisposeCurrentSource();
        _mediaPlayer?.Dispose();
        _mediaPlayer = null;
    }

    private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        UpdateDialogWidth();
    }

    private void UpdateDialogWidth()
    {
        var availableWidth = Math.Max(1, XamlRoot.Size.Width - 48);
        Width = availableWidth;
        MaxWidth = availableWidth;
    }

    private void DisposeCurrentSource()
    {
        if (_mediaPlayer?.Source is not { } source)
        {
            return;
        }

        _mediaPlayer.Source = null;
        if (source is MediaPlaybackItem item)
        {
            (item.Source as IDisposable)?.Dispose();
        }
        else if (source is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    partial void OnAudioBeginChanged()
    {
        AudioBeginSeconds = AudioBegin.TotalSeconds;
        UpdateAudioRangeMarkers();
        if (!IsLoaded) { return; }

        SetButtonsEnabling(true);
    }

    partial void OnAudioEndChanged()
    {
        AudioEndSeconds = AudioEnd.TotalSeconds;
        UpdateAudioRangeMarkers();
        if (!IsLoaded) { return; }

        SetButtonsEnabling(true);
    }

    partial void OnAudioBeginSecondsChanged(double newValue)
    {
        UpdateAudioRangeMarkers();
        if (!double.IsFinite(newValue))
        {
            IsPrimaryButtonEnabled = false;
            return;
        }

        var boundedValue = Math.Clamp(newValue, 0, AudioEnd.TotalSeconds);
        var newAudioBegin = TimeSpan.FromSeconds(boundedValue);
        if (AudioBegin != newAudioBegin)
        {
            AudioBegin = newAudioBegin;
        }
        else if (IsLoaded)
        {
            SetButtonsEnabling(_mediaPlayer is not null && File.Exists(FilePath));
        }
    }

    partial void OnAudioEndSecondsChanged(double newValue)
    {
        UpdateAudioRangeMarkers();
        if (!double.IsFinite(newValue))
        {
            IsPrimaryButtonEnabled = false;
            return;
        }

        var boundedValue = Math.Clamp(newValue, AudioBegin.TotalSeconds, Duration.TotalSeconds);
        var newAudioEnd = TimeSpan.FromSeconds(boundedValue);
        if (AudioEnd != newAudioEnd)
        {
            AudioEnd = newAudioEnd;
        }
        else if (IsLoaded)
        {
            SetButtonsEnabling(_mediaPlayer is not null && File.Exists(FilePath));
        }
    }

    partial void OnCurrentPlaybackPositionChanged(TimeSpan newValue)
    {
        if (_mediaPlayer == null) { return; }
        if (_nowPositionChanging) { return; }

        UncheckLoopingWhenSeekingOutsideRange(newValue);
        _mediaPlayer.PlaybackSession.Position = newValue;
    }

    private void UncheckLoopingWhenSeekingOutsideRange(TimeSpan position)
    {
        if (CheckBox_LoopRangePreview.IsChecked == true
            && (position < AudioBegin || position > AudioEnd))
        {
            CheckBox_LoopRangePreview.IsChecked = false;
        }
    }

    private void Canvas_AudioRangeMarkers_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateAudioRangeMarkers();
    }

    private void UpdateAudioRangeMarkers()
    {
        var durationSeconds = Duration.TotalSeconds;
        var canvasWidth = Canvas_AudioRangeMarkers.ActualWidth;
        var canvasHeight = Canvas_AudioRangeMarkers.ActualHeight;
        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0 || canvasWidth <= 0 || canvasHeight <= 0)
        {
            Line_AudioRangeBegin.Visibility = Visibility.Collapsed;
            Line_AudioRangeEnd.Visibility = Visibility.Collapsed;
            return;
        }

        SetAudioRangeMarker(Line_AudioRangeBegin, AudioBeginSeconds, durationSeconds, canvasWidth, canvasHeight);
        SetAudioRangeMarker(Line_AudioRangeEnd, AudioEndSeconds, durationSeconds, canvasWidth, canvasHeight);
    }

    private static void SetAudioRangeMarker(Line line, double positionSeconds, double durationSeconds, double canvasWidth, double canvasHeight)
    {
        if (!double.IsFinite(positionSeconds))
        {
            line.Visibility = Visibility.Collapsed;
            return;
        }

        var x = Math.Clamp(positionSeconds / durationSeconds, 0, 1) * canvasWidth;
        line.X1 = x;
        line.X2 = x;
        line.Y1 = 0;
        line.Y2 = canvasHeight;
        line.Visibility = Visibility.Visible;
    }

    partial void OnSoundVolumeChanged(double newValue)
    {
        if (_mediaPlayer == null) { return; }

        _mediaPlayer.Volume = newValue;
    }

    partial void OnFilePathChanged(string? newValue)
    {
        RefreshAudioPlayPauseToggle();
    }

    void RefreshAudioPlayPauseToggle()
    {
        Button_AudioPlayPauseToggle.IsEnabled = File.Exists(FilePath) && !NowLoading;
        Button_RewindToStart.IsEnabled = File.Exists(FilePath) && !NowLoading;
        Button_AudioMovePreview.IsEnabled = File.Exists(FilePath) && !NowLoading;
        Button_AudioMoveNext.IsEnabled = File.Exists(FilePath) && !NowLoading;
        SymbolIcon_AudioPlayPauseToggle.Symbol = _mediaPlayer?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing
            ? Symbol.Pause
            : Symbol.Play;
    }

    private void PlaybackSession_PlaybackStateChanged(MediaPlaybackSession sender, object args)
    {
        DispatcherQueue.TryEnqueue(RefreshAudioPlayPauseToggle);
    }

    private void CheckBox_LoopRangePreview_Changed(object sender, RoutedEventArgs e)
    {
        if (_mediaPlayer is not null)
        {
            _mediaPlayer.IsLoopingEnabled = CheckBox_LoopRangePreview.IsChecked == true;
        }
    }

    public static readonly string[] SupprotedAudioFileTypes = new[] 
    {
        ".asf", ".wma", ".wmv", ".wm",
        ".mpg", ".mpeg", ".m1v", ".mp2", ".mp3", ".mpa", ".mpe", ".m3u",
        ".wav",
        ".mov",
        ".m4a",
        ".mp4", ".m4v", ".mp4v", ".3g2", ".3gp2", ".3gp", ".3gpp",
        ".aac", ".adt", ".adts",
        ".flac",
    };
    private MediaPlayer? _mediaPlayer;
    private TimeSpan _rangedPlayAudioBegin;
    private TimeSpan _rangedPlayAudioEnd;
    private string? _playingFilePath;

    private async void Button_ChangeFilePath_Tapped(object sender, TappedRoutedEventArgs e)
    {
        await ChoiceFileAsync(_cts?.Token ?? default);
    }

    private async Task ChoiceFileAsync(CancellationToken ct)
    {
        if (_mediaPlayer == null) { return; }

        var picker = new FileOpenPicker();
        App.Current.InitializeWithWindow(picker);

        picker.ViewMode = PickerViewMode.List;
        picker.SuggestedStartLocation = PickerLocationId.MusicLibrary;

        try
        {
            // supported filetypes 
            // https://support.microsoft.com/en-us/topic/file-types-supported-by-windows-media-player-32d9998e-dc8f-af54-7ba1-e996f74375d9        
            foreach (var fileType in SupprotedAudioFileTypes)
            {
                picker.FileTypeFilter.Add(fileType);
            }

            var result = await picker.PickSingleFileAsync();
            if (result == null) { return; }

            DisposeCurrentSource();
            _playingFilePath = null;
            FilePath = result?.Path ?? string.Empty;

            var mediaSource = MediaSource.CreateFromStorageFile(result);
            _mediaPlayer.Source = mediaSource;
            try
            {
                await mediaSource.OpenAsync().AsTask(ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            
            Duration = mediaSource.Duration ?? throw new Exception();
            AudioBegin = TimeSpan.Zero;
            AudioEnd = Duration;
            Label = Path.GetFileNameWithoutExtension(FilePath);
            UpdateAudioRangeMarkers();
            SetButtonsEnabling(true);
        }
        catch
        {
            SetButtonsEnabling(false);
            Duration = TimeSpan.Zero;
            FilePath = string.Empty;
            AudioBegin = TimeSpan.Zero;
            AudioEnd = TimeSpan.Zero;
        }
    }


    void SetButtonsEnabling(bool enable)
    {
        Button_AudioPlayPauseToggle.IsEnabled = enable;
        Button_RewindToStart.IsEnabled = enable;
        Button_AudioMovePreview.IsEnabled = enable;
        Button_AudioMoveNext.IsEnabled = enable;
        Slider_PlaybackPosition.IsEnabled = enable;
        NumberBox_AudioBegin.IsEnabled = enable;
        NumberBox_AudioEnd.IsEnabled = enable;
        Button_SetBeginPosition.IsEnabled = enable;
        Button_SetEndPosition.IsEnabled = enable;
        AudioRangeDuration = AudioEnd - AudioBegin;
        IsPrimaryButtonEnabled = enable
            && double.IsFinite(AudioBeginSeconds)
            && double.IsFinite(AudioEndSeconds)
            && AudioBegin < AudioEnd
            && Label.Length > 0;
    }

    private bool TryOpenSource(TimeSpan start, TimeSpan end)
    {
        if (_mediaPlayer is null || !File.Exists(FilePath))
        {
            return false;
        }

        if (_playingFilePath != FilePath
            || start != _rangedPlayAudioBegin
            || end != _rangedPlayAudioEnd)
        {
            DisposeCurrentSource();
            var source = MediaSource.CreateFromUri(new Uri(FilePath));
            _mediaPlayer.Source = new MediaPlaybackItem(source, start, end);
            _playingFilePath = FilePath;
            _rangedPlayAudioBegin = start;
            _rangedPlayAudioEnd = end;
            CurrentPlaybackPosition = start;
            return true;
        }

        return false;
    }

    private void Button_RewindToStart_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_mediaPlayer is null || !File.Exists(FilePath)) { return; }

        if (CheckBox_LoopRangePreview.IsChecked == true)
        {
            CurrentPlaybackPosition = AudioBegin;
            _mediaPlayer.Position = AudioBegin;
        }
        else
        {
            CurrentPlaybackPosition = TimeSpan.Zero;
            _mediaPlayer.Position = TimeSpan.Zero;
        }
    }

    private void Button_AudioMovePreview_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_mediaPlayer?.PlaybackSession.CanSeek == true)
        {
            var position = _mediaPlayer.Position - TimeSpan.FromSeconds(10);
            UncheckLoopingWhenSeekingOutsideRange(position);
            _mediaPlayer.Position = position;
        }
    }

    private void Button_AudioMoveNext_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_mediaPlayer?.PlaybackSession.CanSeek == true)
        {
            var position = _mediaPlayer.Position + TimeSpan.FromSeconds(10);
            UncheckLoopingWhenSeekingOutsideRange(position);
            _mediaPlayer.Position = position;
        }
    }

    private void Button_AudioPlayPauseToggle_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_mediaPlayer == null) { return; }
        if (_mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _mediaPlayer.Pause();
        }
        else
        {
            _mediaPlayer.IsLoopingEnabled = CheckBox_LoopRangePreview.IsChecked == true;
            TryOpenSource(AudioBegin, AudioEnd);
            _mediaPlayer.Position = AudioBegin;
            CurrentPlaybackPosition = AudioBegin;
            _mediaPlayer.Play();
        }
    }

    private void Button_SetBeginPosition_Tapped(object sender, TappedRoutedEventArgs e)
    {
        AudioBegin = CurrentPlaybackPosition;
        if (AudioBegin > AudioEnd)
        {
            AudioEnd = AudioBegin;
        }
    }

    private void Button_SetEndPosition_Tapped(object sender, TappedRoutedEventArgs e)
    {
        AudioEnd = CurrentPlaybackPosition;
        if (AudioBegin > AudioEnd)
        {
            AudioBegin = AudioEnd;
        }
    }

    private void TextBox_Title_TextChanged(object sender, TextChangedEventArgs e)
    {
        SetButtonsEnabling(true);
    }
}
