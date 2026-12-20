using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using VoiceOfClock.ViewModels;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace VoiceOfClock.Views;

public sealed partial class AudioSoundSourcePage : Page
{
    public AudioSoundSourcePage()
    {
        this.InitializeComponent();
        DataContext = _vm = Ioc.Default.GetRequiredService<AudioSoundSourcePageViewModel>();
        _mediaPlayer = Ioc.Default.GetRequiredService<MediaPlayer>();
    }

    private readonly AudioSoundSourcePageViewModel _vm;
    private readonly MediaPlayer _mediaPlayer;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _vm.IsActive = true;
        base.OnNavigatedTo(e);
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        _vm.IsActive = false;
        base.OnNavigatingFrom(e);

        var source = _mediaPlayer.Source;
        _mediaPlayer.Source = null;
        if (source is IDisposable disposable)
        {
            disposable.Dispose();
        }
        else if (source is MediaPlaybackItem item
            && item.Source is IDisposable disposable1
            )
        {
            disposable1.Dispose();
        }        
    }


    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:メンバーを static に設定します", Justification = "<保留中>")]
    private void MenuFlyout_Opening(object sender, object e)
    {
        var focusItem = (sender as FlyoutBase)!.Target as ContentControl ?? throw new NullReferenceException();
        if (sender is MenuFlyout menuFlyout)
        {
            foreach (var item in menuFlyout.Items)
            {
                item.DataContext = focusItem.Content;
            }
        }
    }

    private void MenuFlyoutItem_DeleteItem_Tapped(object sender, TappedRoutedEventArgs e)
    {

    }


    TimeSpan _rangedPlayAudioBegin;
    TimeSpan _rangedPlayAudioEnd;
    string? _playingFilePath;
    private bool TryOpenSource(string filePath, TimeSpan start, TimeSpan end)
    {
        if (_playingFilePath != filePath
            || start != _rangedPlayAudioBegin
            || end != _rangedPlayAudioEnd
            )
        {
            if (_mediaPlayer.Source is IDisposable disposable)
            {
                _mediaPlayer.Source = null;
                disposable.Dispose();
            }
            else if (_mediaPlayer.Source is MediaPlaybackItem item
                && item.Source is IDisposable disposable1
                )
            {
                _mediaPlayer.Source = null;
                disposable1.Dispose();
            }
            var mediaSource = MediaSource.CreateFromUri(new Uri(filePath));
            _mediaPlayer.Source = new MediaPlaybackItem(mediaSource, start, end);
            _rangedPlayAudioBegin = start;
            _rangedPlayAudioEnd = end;
            _playingFilePath = filePath;
            return true;
        }
        else
        {
            return false;
        }
    }

    private void Button_PlayWithAudioSpan_Tapped(object sender, TappedRoutedEventArgs e)
    {
        var itemVM = (sender as FrameworkElement)!.DataContext as AudioSoundSourceViewModel;
        if (TryOpenSource(itemVM.FilePath, itemVM.AudioSpanBegin, itemVM.AudioSpanEnd))
        {
            _mediaPlayer.Play();
        }
        else if (_mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _mediaPlayer.Pause();
        }
        else if (_mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Paused)
        {
            _mediaPlayer.Play();
        }
    }

    private void Button_Edit_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AudioSoundSourceViewModel itemVM)
        {
            _vm.EditAudioSoundSourceCommand.Execute(itemVM);
        }
    }

    private void AdaptiveGridView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem == null)
        {
            _vm.AddNewAudioSoundSourceCommand.Execute(null);
        }
    }
}
