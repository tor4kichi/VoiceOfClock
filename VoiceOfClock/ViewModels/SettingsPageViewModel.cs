using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI.Helpers;
using I18NPortable;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using R3;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using VoiceOfClock.Core.Contracts.Services;
using VoiceOfClock.Core.Models;
using VoiceOfClock.Core.Models.Timers;
using Windows.ApplicationModel;
using ApplicationTheme = VoiceOfClock.Core.Models.ApplicationTheme;

namespace VoiceOfClock.ViewModels;

public sealed partial class SettingsPageViewModel : ObservableRecipient
{
    private readonly TimerSettings _timerSettings;
    public ApplicationSettings ApplicationSettings { get; }
    private readonly ISoundContentPlayerService _soundContentPlayerService;
    private readonly ITimeZoneDialogService _timeZoneDialogService;
    private readonly ITrayIconService _trayIconService;
    private readonly IStartupTaskDialogService _startupTaskDialogService;
    private readonly ApplicationTheme _initialTheme;
    private readonly string _initialDisplayLanguage;
    private ButtonSettingContent? _startupTaskSettingContent;
    
    public string AppName { get; }
    public string AppVersion { get; }


    public SettingsPageViewModel(
        IMessenger messenger,
        TimerSettings timerSettings,
        ApplicationSettings applicationSettings,
        ISoundContentPlayerService soundContentPlayerService,
        ITimeZoneDialogService timeZoneDialogService,
        ITrayIconService trayIconService,
        IStartupTaskDialogService startupTaskDialogService
        )
        : base(messenger)
    {
        _timerSettings = timerSettings;
        ApplicationSettings = applicationSettings;
        _soundContentPlayerService = soundContentPlayerService;
        _timeZoneDialogService = timeZoneDialogService;
        _trayIconService = trayIconService;
        _startupTaskDialogService = startupTaskDialogService;
        _initialTheme = applicationSettings.Theme;
        _initialDisplayLanguage = I18N.Current.Locale;
        AppName = Package.Current.DisplayName;
        AppVersion = Package.Current.Id.Version.ToFormattedString(4);
    }

    CancellationTokenSource? _activeTimeCts;

    protected override void OnDeactivated()
    {
        if (_activeTimeCts is not null)
        {
            _activeTimeCts.Cancel();
            _activeTimeCts.Dispose();
            _activeTimeCts = null;
        }

        foreach (var item in Items ?? Enumerable.Empty<ISettingContent>())
        {
            (item as IDisposable)?.Dispose();
        }

        base.OnDeactivated();
    }

    protected override void OnActivated()
    {
        _activeTimeCts = new CancellationTokenSource();
        Items = new ObservableCollection<ISettingContent>(
            new[]
            {
                CreateAppearanceColorThemeSettingContent(),
                CreateSpeechSettingContent(),
                CreateCalenderSettingContent(),
                CreateTimeZoneSettingContent(),
            }
            .SelectMany(x => x)
            );
        _ = RefreshStartupTaskSettingContentAsync();

        base.OnActivated();
    }



    [ObservableProperty]
    public partial ObservableCollection<ISettingContent>? Items { get; set; }

    private ComboBoxSettingContentItem[]? _allVoices;

    private IEnumerable<ISettingContent> CreateSpeechSettingContent()
    {
        yield return new SettingHeader("Speech".Translate());
        {
            if (_allVoices == null)
            {               
                // TODO: CurrentCultureのボイスを先頭に表示するようにしたい
                _allVoices = _soundContentPlayerService.GetVoices().Select(x => new ComboBoxSettingContentItem(x, x.ToString(), x.Id)).ToArray();
            }

            if (string.IsNullOrEmpty(_timerSettings.SpeechActorId))
            {
                _timerSettings.SpeechActorId = _allVoices.FirstOrDefault(x => (x.Source as IVoice)!.Language == CultureInfo.CurrentCulture.Name, _allVoices.First()).Id;
            }

            ComboBoxSettingContentItem selectedVoice = _allVoices.FirstOrDefault(x => (x.Source as IVoice)!.Id == _timerSettings.SpeechActorId) ?? _allVoices.First();
            yield return CreateComboBoxContent(_allVoices, selectedVoice, (s, voice) => _timerSettings.SpeechActorId = voice.Id, label: "SpeechActor".Translate());
        }

        yield return CreateSliderContent(_timerSettings.SpeechRate, x => _timerSettings.SpeechRate = x, TimerSettings.MinSpeechRate, TimerSettings.MaxSpeechRate, converter: ParcentageValueConverter.Default, label: "SpeechRate".Translate());
        yield return CreateSliderContent(_timerSettings.SpeechPitch, x => _timerSettings.SpeechPitch = x, TimerSettings.MinSpeechPitch, TimerSettings.MaxSpeechPitch, converter: ParcentageValueConverter.Default, label: "SpeechPitch".Translate());
        yield return CreateSliderContent(_timerSettings.SpeechVolume, x => _timerSettings.SpeechVolume = x, TimerSettings.MinSpeechVolume, TimerSettings.MaxSpeechVolume, converter: ParcentageValueConverter.Default, label: "SpeechVolume".Translate());

        {
            var speechWith24hComboBoxItems = new[]
            {
                new ComboBoxSettingContentItem(true, "SpeechWith24h".Translate(), "true"),
                new ComboBoxSettingContentItem(false, "SpeechWithAM_PM".Translate(), "false"),
            };

            yield return CreateComboBoxContent(speechWith24hComboBoxItems, speechWith24hComboBoxItems.First(x => (bool)x.Source == _timerSettings.IsTimeSpeechWith24h), (s, x) => _timerSettings.IsTimeSpeechWith24h = (bool)x.Source, label: "IsTimeSpeechWith24h".Translate());
        }

        //items.Add(CreateToggleSwitchContent(_timerSettings.UseSsml, useSsml => _timerSettings.UseSsml = useSsml, label: "SSMLを使用する"));
        yield return CreateButtonContent("SpeechSettingsTest".Translate(), async (content) => await _soundContentPlayerService.PlayTimeOfDayAsync(DateTime.Now, cancellationToken: _activeTimeCts?.Token ?? default));



        List<ISettingContent> ampmPositionByLanguageItems = new ();
        var ampmPositionItems = Enum.GetValues<AMPMPosition>().Select(x => new ComboBoxSettingContentItem(x, x.Translate(), x.ToString())).ToArray();
        foreach (var language in _allVoices.Select(x => (x.Source as IVoice)!.Language).Distinct())
        {
            CultureInfo cultureInfo = CultureInfo.GetCultureInfo(language);
            var pos = _timerSettings.GetAmpmPosition(language);
            ampmPositionByLanguageItems.Add(CreateComboBoxContent(ampmPositionItems, ampmPositionItems.First(x => (AMPMPosition)x.Source == pos), (container, selected) => _timerSettings.SetAmpmPosition(language, (AMPMPosition)selected.Source), language, $"{cultureInfo.DisplayName} - {cultureInfo.DateTimeFormat.AMDesignator}/{cultureInfo.DateTimeFormat.PMDesignator}"));
        }

        yield return new ExpanderSettingContent(ampmPositionByLanguageItems
            , label: "SpeechSettings_AmpmPositionByLanguage_Title".Translate()
            , description: "SpeechSettings_AmpmPositionByLanguage_Description".Translate()
            );
    }

    ExpanderSettingContent? _timeZoneExpander;
    private IEnumerable<ISettingContent> CreateTimeZoneSettingContent()
    {
        yield return new SettingHeader("TimeZoneSettingsTitle".Translate());

        yield return CreateToggleSwitchContent(
            _timerSettings.IsMultiTimeZoneSupportEnabled, 
            (val) => _timerSettings.IsMultiTimeZoneSupportEnabled = val, 
            label: "TimeZoneSetting_IsMultiTimeZoneSupportEnabled_Label".Translate(),
            description: "TimeZoneSetting_IsMultiTimeZoneSupportEnabled_Description".Translate()
            );

        var items = _timerSettings.AdditionalSupportTimeZoneIds
            .Select(x => CreateTimeZoneSettingContent(TimeZoneInfo.FindSystemTimeZoneById(x)))
            .ToArray();

        yield return _timeZoneExpander = new ExpanderSettingContent(
            items,
            "TimeZoneSetting_TimeZonesExpander_Label".Translate(),
            content: CreateButtonContentOnly("TimeZoneSetting_AddButton_ButtonLabel".Translate(), ChoiceAndAddTimeZoneAsync)
            );
    }

    private ISettingContent CreateTimeZoneSettingContent(TimeZoneInfo item)
    {
        // 現在のタイムゾーンは削除不可
        if (TimeZoneInfo.Local.Id == item.Id 
            || _timerSettings.AdditionalSupportTimeZoneIds.FirstOrDefault() == item.Id
            )
        {
            return new SettingContentWithHeader(null, item.StandardName, item.DisplayName);
        }
        else
        {
            return CreateButtonContent("Delete".Translate(), DeleteTimeZone, item.StandardName, item.DisplayName, item.Id);
        }
    }    

    private async Task DeleteTimeZone(ButtonSettingContent content)
    {
        Guard.IsNotNull(_timeZoneExpander);
        // 既にある
        _timerSettings.AdditionalSupportTimeZoneIds = _timerSettings.AdditionalSupportTimeZoneIds.Where(x => x != content.Id).ToArray();

        ISettingContent removeTarget = _timeZoneExpander.Items.First(x => x.Id == content.Id);
        _timeZoneExpander.Items.Remove(removeTarget);
    }

    async Task ChoiceAndAddTimeZoneAsync(ButtonSettingContent content)
    {
        Guard.IsNotNull(_timeZoneExpander);

        var selectedTimeZoneInfo = await _timeZoneDialogService.ChoiceSingleTimeZoneAsync(timeZoneInfo => !_timerSettings.AdditionalSupportTimeZoneIds.Any(x => timeZoneInfo.Id == x));
        if (selectedTimeZoneInfo == null) { return; }

        _timerSettings.AdditionalSupportTimeZoneIds = _timerSettings.AdditionalSupportTimeZoneIds.Append(selectedTimeZoneInfo.Id).ToArray();
        _timeZoneExpander.Items.Add(CreateTimeZoneSettingContent(selectedTimeZoneInfo));
    }


    private IEnumerable<ISettingContent> CreateCalenderSettingContent()
    {
        yield return new SettingHeader("CalenderSettings".Translate());

        var items = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek.ToWeek()
            .Select(x => new ComboBoxSettingContentItem(x, CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(x), x.ToString()))
            .ToArray();

        yield return CreateComboBoxContent(items, items.First(x => (DayOfWeek)x.Source == _timerSettings.FirstDayOfWeek), (sender, selected) => _timerSettings.FirstDayOfWeek = (DayOfWeek)selected.Source, "FirstDayOfWeek".Translate());
    }

    private IEnumerable<ISettingContent> CreateAppearanceColorThemeSettingContent()
    {
        yield return new SettingHeader("GeneralSettings".Translate());

        {
            var themeItems = new[]
            {
                ElementTheme.Default,
                ElementTheme.Light,
                ElementTheme.Dark,
            }
            .Select(x => new ComboBoxSettingContentItem(x, x.Translate(), x.ToString()))
            .ToList();

            using var themeListener = new ThemeListener();
            var currentThemeItem = themeItems.First(x => (ApplicationTheme)x.Source == ApplicationSettings.Theme);

            void ThemeChanged(ComboBoxSettingContent sender, ComboBoxSettingContentItem selected)
            {
                ApplicationSettings.Theme = (ApplicationTheme)selected.Source;
                sender.Description = ApplicationSettings.Theme == _initialTheme
                    ? string.Empty
                    : "ThemeApplyRequireRestartApp".Translate();
            }

            yield return CreateComboBoxContent(themeItems, currentThemeItem, ThemeChanged, label: "ColorTheme".Translate());
        }

        {
            var items = I18N.Current.Languages.Select(x => new ComboBoxSettingContentItem(x, x.DisplayName, x.Locale)).ToList();

            void LangugageChanged(ComboBoxSettingContent sender, ComboBoxSettingContentItem selected)
            {
                ApplicationSettings.DisplayLanguage = selected.Id ?? throw new NullReferenceException();
                sender.Description = ApplicationSettings.DisplayLanguage == _initialDisplayLanguage
                    ? string.Empty
                    : "LanguageApplyRequireRestartApp".Translate();
            }

            yield return CreateComboBoxContent(items, items.First(x => x.Id == I18N.Current.Locale), LangugageChanged, label: "Language".Translate());
        }
        
        yield return CreateToggleSwitchContent(
            ApplicationSettings.AllowResidentExecution,
            value =>
            {
                _trayIconService.SetEnabled(value);
                ApplicationSettings.AllowResidentExecution = value;
            },
            label: "AllowResidentExecution".Translate(),
            description: "AllowResidentExecution_Description".Translate());

        _startupTaskSettingContent = new ButtonSettingContent(
            "StartupTaskSetting_Checking".Translate(),
            async button =>
            {
                bool? isEnabled = await _startupTaskDialogService.ToggleAsync();
                if (isEnabled.HasValue)
                {
                    button.Label = GetStartupTaskButtonLabel(isEnabled.Value);
                }
            });
        yield return new SettingContentWithHeader(
            _startupTaskSettingContent,
            "StartupTaskSetting_Title".Translate(),
            "StartupTaskSetting_Description".Translate());
        yield return CreateNumberBoxContent(
            _timerSettings.AudioFilePreparationLeadSeconds,
            value => _timerSettings.AudioFilePreparationLeadSeconds = value,
            TimerSettings.MinAudioFilePreparationLeadSeconds,
            TimerSettings.MaxAudioFilePreparationLeadSeconds,
            label: "AudioPreparationSettings_LeadTime_Label".Translate(),
            description: "AudioPreparationSettings_LeadTime_Description".Translate());
    }

    public Visibility IsRequiredRestart(ApplicationTheme bindForThem, string bindForLanguage)
    {
        return bindForThem != _initialTheme
            || bindForLanguage != _initialDisplayLanguage
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    [RelayCommand]
    private async Task RestartApplicationAsync(ButtonSettingContent button)
    {
        var failureReason = Microsoft.Windows.AppLifecycle.AppInstance.Restart(string.Empty);
        var dialog = new ContentDialog
        {
            Title = "RestartApp".Translate(),
            Content = string.Format("RestartApp_Failed".Translate(), failureReason),
            PrimaryButtonText = "Close".Translate(),
            DefaultButton = ContentDialogButton.Primary,
        };
        App.Current.InitializeDialog(dialog);
        await dialog.ShowAsync();
    }

    private async Task RefreshStartupTaskSettingContentAsync()
    {
        ButtonSettingContent? button = _startupTaskSettingContent;
        if (button is null)
        {
            return;
        }

        bool? isEnabled = await _startupTaskDialogService.IsEnabledAsync();
        if (ReferenceEquals(button, _startupTaskSettingContent))
        {
            button.Label = isEnabled.HasValue
                ? GetStartupTaskButtonLabel(isEnabled.Value)
                : "StartupTaskSetting_StatusUnavailable".Translate();
        }
    }

    private static string GetStartupTaskButtonLabel(bool isEnabled)
    {
        return isEnabled
            ? "StartupTaskSetting_Unregister".Translate()
            : "StartupTaskSetting_Register".Translate();
    }



    static ISettingContent CreateComboBoxContent(ICollection<ComboBoxSettingContentItem> items, ComboBoxSettingContentItem firstSelection, Action<ComboBoxSettingContent, ComboBoxSettingContentItem> selectedAction, string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new ComboBoxSettingContent(items, firstSelection, selectedAction, id), label, description, id);
    }

    static ISettingContent CreateSliderContent(double firstValue, Action<double> valueChanged, double minValue, double maxValue, IValueConverter converter, string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new SliderSettingContent(firstValue, valueChanged, minValue, maxValue, converter, id), label, description, id);
    }

    static ISettingContent CreateNumberBoxContent(int firstValue, Action<int> valueChanged, int minValue, int maxValue, string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new NumberBoxSettingContent(firstValue, valueChanged, minValue, maxValue, id), label, description, id);
    }

    static ISettingContent CreateButtonContent(string buttonLabel, Action<ButtonSettingContent> clickAction, string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new ButtonSettingContent(buttonLabel, clickAction, id), label, description, id);
    }

    static ISettingContent CreateButtonContent(string buttonLabel, Func<ButtonSettingContent, Task> clickAction, string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new ButtonSettingContent(buttonLabel, clickAction, id), label, description, id);
    }

    static ISettingContent CreateButtonContentOnly(string buttonLabel, Func<ButtonSettingContent, Task> clickAction)
    {
        return new ButtonSettingContent(buttonLabel, clickAction, null);
    }

    static ISettingContent CreateToggleSwitchContent(bool firstValue, Action<bool> valueChanged, string onContent = "", string offContent = "", string label = "", string description = "", string? id = null)
    {
        return new SettingContentWithHeader(new ToggleSwitchSettingContent(firstValue, valueChanged, onContent, offContent, id), label, description, id);
    }
}

public partial class VoiceInfoValueConverter : IValueConverter
{
    private readonly IVoice[] _sourceItems;

    public VoiceInfoValueConverter(IVoice[] sourceItems)
    {
        _sourceItems = sourceItems;
    }
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is string id)
        {
            return _sourceItems.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException(null, nameof(value));
        }
        else
        {
            throw new NotSupportedException();
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is IVoice vi)
        {
            return vi.Id;
        }
        else
        {
            throw new NotSupportedException();
        }
    }
}


public interface ISettingContent
{
    public string? Id { get; }
}

public sealed class SettingHeader : ISettingContent
{
    public SettingHeader(string title, string? id = null)
    {
        Id = id;
        Title = title;
    }

    public string? Id { get; }
    public string Title { get; }
}

public partial class SettingContentWithHeader : ObservableObject, ISettingContent, IDisposable
{
    public SettingContentWithHeader(ISettingContent? content, string label = "", string description = "", string? id = null)
    {
        Content = content;
        _label = label;
        _description = description;
        Id = id;
    }

    private string _label;
    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    private string _description;

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }
    
    public ISettingContent? Content { get; }
    public string? Id { get; }
    private bool _disposedValue;
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                // TODO: マネージド状態を破棄します (マネージド オブジェクト)
                (Content as IDisposable)?.Dispose();
            }

            // TODO: アンマネージド リソース (アンマネージド オブジェクト) を解放し、ファイナライザーをオーバーライドします
            // TODO: 大きなフィールドを null に設定します
            _disposedValue = true;
        }
    }

    // // TODO: 'Dispose(bool disposing)' にアンマネージド リソースを解放するコードが含まれる場合にのみ、ファイナライザーをオーバーライドします
    // ~SettingContentWithHeader()
    // {
    //     // このコードを変更しないでください。クリーンアップ コードを 'Dispose(bool disposing)' メソッドに記述します
    //     Dispose(disposing: false);
    // }

    void IDisposable.Dispose()
    {
        // このコードを変更しないでください。クリーンアップ コードを 'Dispose(bool disposing)' メソッドに記述します
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}

public sealed partial class ExpanderSettingContent 
    : SettingContentWithHeader

{
    public ExpanderSettingContent(IEnumerable<ISettingContent> items, string label = "", string description = "", ISettingContent? content = null, string? id = null)
        : base(content, label, description, id)
    {           
        Items = new ObservableCollection<ISettingContent>(items);
    }

    public ObservableCollection<ISettingContent> Items { get; }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    protected override void Dispose(bool disposing)
    {
        foreach (var item in Items)
        {
            (item as IDisposable)?.Dispose();
        }

        base.Dispose(disposing);
    }
}

public sealed partial class SliderSettingContent : ObservableObject, ISettingContent
{
    private readonly Action<double> _valueChanged;

    public SliderSettingContent(double firstValue, Action<double> valueChanged, double minValue, double maxValue, IValueConverter valueConverter, string? id = null)
    {
        MinValue = minValue;
        MaxValue = maxValue;
        ValueConverter = valueConverter;
        Id = id;
        Value = firstValue;
        _valueChanged = valueChanged;
    }

    [ObservableProperty]
    public partial double Value { get; set; }

    partial void OnValueChanged(double value)
    {
        _valueChanged?.Invoke(value);
    }

    public double MinValue { get; }
    public double MaxValue { get; }
    public IValueConverter ValueConverter { get; }
    public string? Id { get; }

    public string ConvertToString(double value)
    {            
        return ValueConverter.Convert(value, typeof(string), null, null).ToString() ?? string.Empty;
    }
}

public sealed partial class NumberBoxSettingContent : ObservableObject, ISettingContent
{
    private readonly Action<int> _valueChanged;

    public NumberBoxSettingContent(int firstValue, Action<int> valueChanged, int minValue, int maxValue, string? id = null)
    {
        _valueChanged = valueChanged;
        MinValue = minValue;
        MaxValue = maxValue;
        Id = id;
        Value = firstValue;
    }

    [ObservableProperty]
    public partial double Value { get; set; }

    partial void OnValueChanged(double value)
    {
        if (!double.IsFinite(value))
        {
            Value = MinValue;
            return;
        }

        int seconds = (int)Math.Round(Math.Clamp(value, MinValue, MaxValue), MidpointRounding.AwayFromZero);
        if (value != seconds)
        {
            Value = seconds;
            return;
        }

        _valueChanged(seconds);
    }

    public int MinValue { get; }
    public int MaxValue { get; }
    public string? Id { get; }
}

public sealed partial class ValueConverter : IValueConverter
{
    private readonly Func<double, string> _converter;

    public ValueConverter(Func<double, string> converter)
    {
        _converter = converter;
    }
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is double d)
        {
            return _converter(d);
        }
        else if (value is float f)
        {
            return _converter((double)f);
        }
        else
        {
            throw new NotSupportedException();
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public sealed partial class ParcentageValueConverter : IValueConverter
{
    public static readonly ParcentageValueConverter Default = new ();

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is double d)
        {
            return $"{d * 100.0d:F0}%";
        }
        else if (value is float f)
        {
            return $"{f * 100:F0}%";
        }
        else
        {
            throw new NotSupportedException();
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}


public sealed partial class ButtonSettingContent : ObservableObject, ISettingContent
{
    public Func<ButtonSettingContent, Task> Action { get; }
    public string? Id { get; }

    public ButtonSettingContent(string label, Func<ButtonSettingContent, Task> action, string? id = null)
    {
        Label = label;
        ButtonVisibility = Visibility.Visible;
        Action = action;
        Id = id;
    }

    public ButtonSettingContent(string label, Action<ButtonSettingContent> action, string? id = null)
    {
        Label = label;
        ButtonVisibility = Visibility.Visible;
        Id = id;
        Action = (content) =>
        {
            action(content);
            return Task<ButtonSettingContent>.CompletedTask;
        };
    }

    [ObservableProperty]
    public partial string Label { get; set; }

    [ObservableProperty]
    public partial Visibility ButtonVisibility { get; set; }

    [RelayCommand]
    async Task DoAction()
    {
        await Action(this);
    }
}

public sealed partial class ToggleSwitchSettingContent : ObservableObject, ISettingContent
{
    private readonly Action<bool> _valueChanged;

    public string OnContent { get; }
    public string OffContent { get; }
    public string? Id { get; }

    public ToggleSwitchSettingContent(bool firstValue, Action<bool> valueChanged, string onCntent, string offContent, string? id = null)
    {
        Value = firstValue;
        _valueChanged = valueChanged;
        OnContent = onCntent;
        OffContent = offContent;
        Id = id;
    }

    [ObservableProperty]
    public partial bool Value { get; set; }

    partial void OnValueChanged(bool value)
    {
        _valueChanged?.Invoke(value);
    }
}

public sealed partial class ComboBoxSettingContent : ObservableObject, ISettingContent
{
    public ComboBoxSettingContent(
        ICollection<ComboBoxSettingContentItem> items, 
        ComboBoxSettingContentItem firstSelect, 
        Action<ComboBoxSettingContent, ComboBoxSettingContentItem> selectedAction,
        string? id = null
        )
    {
        Items = items;
        FirstSelect = firstSelect;
        SelectedAction = selectedAction;
        Id = id;
        Description = string.Empty;
    }

    public ICollection<ComboBoxSettingContentItem> Items { get; }
    public ComboBoxSettingContentItem FirstSelect { get; }
    public Action<ComboBoxSettingContent, ComboBoxSettingContentItem> SelectedAction { get; }
    public string? Id { get; }

    bool _skipOnFirst = true;

    [ObservableProperty]
    public partial string Description { get; set; }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:未使用のパラメーターを削除します", Justification = "<保留中>")]
    public void ComboBoxSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_skipOnFirst)
        {
            _skipOnFirst = false;
            return;
        }

        if (args.AddedItems.Any() is false) { return; }

        SelectedAction(this, (args.AddedItems[0] as ComboBoxSettingContentItem)!);
    }
}

public class ComboBoxSettingContentItem
{
    public ComboBoxSettingContentItem(object source, string label, string? id = null)
    {
        Source = source;
        Id = id;
        Label = label;
    }

    public object Source { get; }
    public string? Id { get; }
    public string Label { get; }        
}

public sealed partial class TextSettingContent : ObservableObject, ISettingContent, IDisposable
{
    public TextSettingContent(Observable<string> textObservable, string? id = null)
    {
        _disposer = textObservable.Subscribe(x => Text = x);
        Text = string.Empty;
        Id = id;
    }

    [ObservableProperty]
    public partial string Text { get; set; }

    private readonly IDisposable _disposer;

    public string? Id { get; }

    public void Dispose()
    {
        _disposer.Dispose();
    }
}
