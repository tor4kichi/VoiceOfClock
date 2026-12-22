using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VoiceOfClock.Core.Infrastructure;

namespace VoiceOfClock.Core.Models;

public enum ApplicationTheme
{
    Default,
    Light,
    Dark,
}

public enum StopwatchViewMode
{
    AnalogAndDigital,
    AnalogOnly,
    DigitalOnly,
}

public sealed class ApplicationSettings : SettingsBase
{
    private const int MinimumStopwatchSpeechIntervalSeconds = 5;
    private const int MaximumStopwatchSpeechIntervalSeconds = int.MaxValue - int.MaxValue % 5;
    private const int MaximumStopwatchSpeechTextLength = 100;

    public ApplicationSettings()
    {
        _themeName = Enum.Parse<ApplicationTheme>(Read(ApplicationTheme.Default.ToString(), nameof(Theme))!);
        _displayLanguage = Read(CultureInfo.CurrentCulture.Name, nameof(DisplayLanguage))!;
        _dontShowWindowCloseConfirmDialog = Read(false, nameof(DontShowWindowCloseConfirmDialog));
        _allowResidentExecution = Read(false, nameof(AllowResidentExecution));
        _hasShownStartupTaskPrompt = Read(false, nameof(HasShownStartupTaskPrompt));
        _lastStoreAppUpdateCheckUtcTicks = Read(0L, nameof(LastStoreAppUpdateCheckUtcTicks));
        _stopwatchFrameRate = Read(30, nameof(StopwatchFrameRate));
        _stopwatchViewMode = Enum.Parse<StopwatchViewMode>(Read(StopwatchViewMode.AnalogAndDigital.ToString(), nameof(StopwatchViewMode))!);
        _stopwatchUseFrameTime = Read(false, nameof(StopwatchUseFrameTime));
        _showStopwatchLaps = Read(true, nameof(ShowStopwatchLaps));
        _stopwatchSpeakElapsedTime = Read(false, nameof(StopwatchSpeakElapsedTime));
        _stopwatchSpeechIntervalSeconds = NormalizeStopwatchSpeechInterval(Read(5, nameof(StopwatchSpeechIntervalSeconds)));
        _stopwatchSpeechPrefix = NormalizeStopwatchSpeechText(Read(string.Empty, nameof(StopwatchSpeechPrefix)));
        _stopwatchSpeechSuffix = NormalizeStopwatchSpeechText(Read(string.Empty, nameof(StopwatchSpeechSuffix)));
        _stopwatchWindowLeft = Read(int.MinValue, nameof(StopwatchWindowLeft));
        _stopwatchWindowTop = Read(int.MinValue, nameof(StopwatchWindowTop));
        _stopwatchWindowWidth = Read(360, nameof(StopwatchWindowWidth));
        _stopwatchWindowHeight = Read(360, nameof(StopwatchWindowHeight));
    }

    private ApplicationTheme _themeName;
    public ApplicationTheme Theme 
    {
        get => _themeName;
        set
        {                
            if (_themeName != value)
            {
                OnPropertyChanging();
                _themeName = value;
                Save(_themeName.ToString());
                OnPropertyChanged();
            }
        }
    }

    private string _displayLanguage;
    public string DisplayLanguage
    {
        get => _displayLanguage;
        set => SetProperty(ref _displayLanguage, value);
    }

    private bool _dontShowWindowCloseConfirmDialog;
    public bool DontShowWindowCloseConfirmDialog
    {
        get => _dontShowWindowCloseConfirmDialog;
        set => SetProperty(ref _dontShowWindowCloseConfirmDialog, value);
    }

    private bool _allowResidentExecution;
    public bool AllowResidentExecution
    {
        get => _allowResidentExecution;
        set => SetProperty(ref _allowResidentExecution, value);
    }

    private bool _hasShownStartupTaskPrompt;
    public bool HasShownStartupTaskPrompt
    {
        get => _hasShownStartupTaskPrompt;
        set => SetProperty(ref _hasShownStartupTaskPrompt, value);
    }

    private long _lastStoreAppUpdateCheckUtcTicks;
    public long LastStoreAppUpdateCheckUtcTicks
    {
        get => _lastStoreAppUpdateCheckUtcTicks;
        set => SetProperty(ref _lastStoreAppUpdateCheckUtcTicks, value);
    }

    private int _stopwatchFrameRate;
    public int StopwatchFrameRate
    {
        get => _stopwatchFrameRate;
        set => SetProperty(ref _stopwatchFrameRate, value);
    }

    private StopwatchViewMode _stopwatchViewMode;
    public StopwatchViewMode StopwatchViewMode
    {
        get => _stopwatchViewMode;
        set
        {
            if (_stopwatchViewMode != value)
            {
                OnPropertyChanging();
                _stopwatchViewMode = value;
                Save(_stopwatchViewMode.ToString());
                OnPropertyChanged();
            }
        }
    }

    private bool _stopwatchUseFrameTime;
    public bool StopwatchUseFrameTime
    {
        get => _stopwatchUseFrameTime;
        set => SetProperty(ref _stopwatchUseFrameTime, value);
    }

    private bool _showStopwatchLaps;
    public bool ShowStopwatchLaps
    {
        get => _showStopwatchLaps;
        set => SetProperty(ref _showStopwatchLaps, value);
    }

    private bool _stopwatchSpeakElapsedTime;
    public bool StopwatchSpeakElapsedTime
    {
        get => _stopwatchSpeakElapsedTime;
        set => SetProperty(ref _stopwatchSpeakElapsedTime, value);
    }

    private int _stopwatchSpeechIntervalSeconds;
    public int StopwatchSpeechIntervalSeconds
    {
        get => _stopwatchSpeechIntervalSeconds;
        set => SetProperty(ref _stopwatchSpeechIntervalSeconds, NormalizeStopwatchSpeechInterval(value));
    }

    private string _stopwatchSpeechPrefix = string.Empty;
    public string StopwatchSpeechPrefix
    {
        get => _stopwatchSpeechPrefix;
        set => SetProperty(ref _stopwatchSpeechPrefix, NormalizeStopwatchSpeechText(value));
    }

    private string _stopwatchSpeechSuffix = string.Empty;
    public string StopwatchSpeechSuffix
    {
        get => _stopwatchSpeechSuffix;
        set => SetProperty(ref _stopwatchSpeechSuffix, NormalizeStopwatchSpeechText(value));
    }

    private static int NormalizeStopwatchSpeechInterval(int value)
    {
        var intervalSeconds = Math.Round(value / 5d, MidpointRounding.AwayFromZero) * 5;
        return (int)Math.Clamp(
            intervalSeconds,
            MinimumStopwatchSpeechIntervalSeconds,
            MaximumStopwatchSpeechIntervalSeconds);
    }

    private static string NormalizeStopwatchSpeechText(string? value)
    {
        value ??= string.Empty;
        return value.Length > MaximumStopwatchSpeechTextLength
            ? value[..MaximumStopwatchSpeechTextLength]
            : value;
    }

    private int _stopwatchWindowLeft;
    public int StopwatchWindowLeft
    {
        get => _stopwatchWindowLeft;
        set => SetProperty(ref _stopwatchWindowLeft, value);
    }

    private int _stopwatchWindowTop;
    public int StopwatchWindowTop
    {
        get => _stopwatchWindowTop;
        set => SetProperty(ref _stopwatchWindowTop, value);
    }

    private int _stopwatchWindowWidth;
    public int StopwatchWindowWidth
    {
        get => _stopwatchWindowWidth;
        set => SetProperty(ref _stopwatchWindowWidth, value);
    }

    private int _stopwatchWindowHeight;
    public int StopwatchWindowHeight
    {
        get => _stopwatchWindowHeight;
        set => SetProperty(ref _stopwatchWindowHeight, value);
    }

}
