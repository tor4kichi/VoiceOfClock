using CommunityToolkit.Mvvm.DependencyInjection;
using I18NPortable;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using VoiceOfClock.Core.Models;
using Windows.Graphics;

namespace VoiceOfClock;

public sealed partial class StopwatchWindow : Window
{
    private const int MinimumWindowSize = 200;
    private const int MaximumWindowSize = 520;

    private readonly ApplicationSettings _settings;
    private readonly Stopwatch _stopwatch = new();
    private readonly Dictionary<char, CanvasTextLayout> _digitalTextLayouts = new();
    private TimeSpan _lastLapTime;
    private long _lastFrameTimestamp;
    private CanvasDevice? _digitalTextDevice;
    private float _digitalTextFontSize;
    private string _digitalTextCharacters = string.Empty;
    private string _digitalTime = "00:00:00.00";
    private PointInt32? _positionToShow;
    private bool _hasRenderedInitialFrame;
    private bool _isPreparingForFirstRender;
    private bool _hasBeenShown;

    public ObservableCollection<string> LapTimes { get; } = new();

    public StopwatchWindow()
    {
        _settings = Ioc.Default.GetRequiredService<ApplicationSettings>();
        InitializeComponent();

        LayoutRoot.RequestedTheme = _settings.Theme switch
        {
            VoiceOfClock.Core.Models.ApplicationTheme.Default => ElementTheme.Default,
            VoiceOfClock.Core.Models.ApplicationTheme.Dark => ElementTheme.Dark,
            VoiceOfClock.Core.Models.ApplicationTheme.Light => ElementTheme.Light,
            _ => throw new ArgumentOutOfRangeException(nameof(_settings.Theme)),
        };
        LayoutRoot.ActualThemeChanged += (_, _) => UpdateTitleBarTheme();
        UpdateTitleBarTheme();

        ExtendsContentIntoTitleBar = true;

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.PreferredMinimumWidth = MinimumWindowSize;
        presenter.PreferredMinimumHeight = MinimumWindowSize;
        presenter.PreferredMaximumWidth = MaximumWindowSize;
        presenter.PreferredMaximumHeight = MaximumWindowSize;
        presenter.IsAlwaysOnTop = true;

        AppWindow.Resize(new SizeInt32(
            Math.Clamp(_settings.StopwatchWindowWidth, MinimumWindowSize, MaximumWindowSize),
            Math.Clamp(_settings.StopwatchWindowHeight, MinimumWindowSize, MaximumWindowSize)));
        RestoreWindowPosition();

        AppWindow.Closing += (_, _) => SaveWindowBounds();

        FrameRateComboBox.SelectedIndex = GetFrameRateIndex(_settings.StopwatchFrameRate);
        DisplayModeComboBox.SelectedIndex = (int)_settings.StopwatchViewMode;
        ShowLapsToggle.IsOn = _settings.ShowStopwatchLaps;
        UpdateDisplay();
        UpdateControls();

        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= CompositionTarget_Rendering;
            CompositionTarget.Rendering -= InitialRender_Rendering;
            DisposeDigitalTextLayouts();
        };        
    }

    internal void ShowWhenReady()
    {
        if (_isPreparingForFirstRender)
        {
            return;
        }

        if (_hasBeenShown)
        {
            Activate();
            return;
        }

        _isPreparingForFirstRender = true;
        _positionToShow = AppWindow.Position;

        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(workArea.X + workArea.Width + 100_000, workArea.Y));

        CompositionTarget.Rendering += InitialRender_Rendering;
        AppWindow.Show(false);
    }

    private void InitialRender_Rendering(object? sender, object e)
    {
        if (!_hasRenderedInitialFrame)
        {
            return;
        }

        CompositionTarget.Rendering -= InitialRender_Rendering;
        if (_positionToShow is PointInt32 position)
        {
            AppWindow.Move(position);
            _positionToShow = null;
        }

        _isPreparingForFirstRender = false;
        _hasBeenShown = true;
        Activate();
    }

    private void UpdateTitleBarTheme()
    {
        AppWindow.TitleBar.PreferredTheme = LayoutRoot.ActualTheme switch
        {
            ElementTheme.Dark => TitleBarTheme.Dark,
            ElementTheme.Light => TitleBarTheme.Light,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    private void RestoreWindowPosition()
    {
        if (_settings.StopwatchWindowLeft == int.MinValue || _settings.StopwatchWindowTop == int.MinValue)
        {
            return;
        }

        var savedPosition = new PointInt32(_settings.StopwatchWindowLeft, _settings.StopwatchWindowTop);
        var size = AppWindow.Size;
        var displayArea = DisplayArea.GetFromRect(
            new RectInt32(savedPosition.X, savedPosition.Y, size.Width, size.Height),
            DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;
        var maximumLeft = Math.Max(workArea.X, workArea.X + workArea.Width - size.Width);
        var maximumTop = Math.Max(workArea.Y, workArea.Y + workArea.Height - size.Height);

        AppWindow.Move(new PointInt32(
            Math.Clamp(savedPosition.X, workArea.X, maximumLeft),
            Math.Clamp(savedPosition.Y, workArea.Y, maximumTop)));
    }

    private void SaveWindowBounds()
    {
        var position = _positionToShow ?? AppWindow.Position;
        var size = AppWindow.Size;
        _settings.StopwatchWindowLeft = position.X;
        _settings.StopwatchWindowTop = position.Y;
        _settings.StopwatchWindowWidth = size.Width;
        _settings.StopwatchWindowHeight = size.Height;
    }

    private static int GetFrameRateIndex(int frameRate) => frameRate switch
    {
        60 => 1,
        48 => 2,
        30 => 3,
        24 => 4,
        _ => 0,
    };

    private void StartPause_Click(object sender, RoutedEventArgs e)
    {
        if (_stopwatch.IsRunning)
        {
            _stopwatch.Stop();
            CompositionTarget.Rendering -= CompositionTarget_Rendering;
        }
        else
        {
            _stopwatch.Start();
            _lastFrameTimestamp = 0;
            CompositionTarget.Rendering += CompositionTarget_Rendering;
        }

        UpdateControls();
        UpdateDisplay();
        InvalidateHandCanvases();
    }

    private void Lap_Click(object sender, RoutedEventArgs e)
    {
        if (!_stopwatch.IsRunning)
        {
            return;
        }

        var elapsed = _stopwatch.Elapsed;
        var lapDuration = elapsed - _lastLapTime;
        _lastLapTime = elapsed;
        LapTimes.Insert(0, $"{LapTimes.Count + 1:00}  {FormatTime(lapDuration)}  ({FormatTime(elapsed)})");
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _stopwatch.Stop();
        _stopwatch.Reset();
        _lastLapTime = TimeSpan.Zero;
        LapTimes.Clear();
        CompositionTarget.Rendering -= CompositionTarget_Rendering;
        UpdateControls();
        UpdateDisplay();
        InvalidateHandCanvases();
    }

    private void ClearLaps_Click(object sender, RoutedEventArgs e)
    {
        LapTimes.Clear();
        _lastLapTime = _stopwatch.Elapsed;
    }

    private void FrameRateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FrameRateComboBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var frameRate))
        {
            _settings.StopwatchFrameRate = frameRate;
            _lastFrameTimestamp = 0;
            FrameDisplayToggle.IsEnabled = frameRate > 0;
            UpdateDisplay();
            InvalidateHandCanvases();
        }
    }

    private void FrameDisplayToggle_Toggled(object sender, RoutedEventArgs e)
    {
        _settings.StopwatchUseFrameTime = FrameDisplayToggle.IsOn;
        UpdateDisplay();
        InvalidateHandCanvases();
    }

    private void DisplayModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DisplayModeComboBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var mode))
        {
            _settings.StopwatchViewMode = (StopwatchViewMode)mode;
            DialCanvas.Invalidate();
            HandCanvas.Invalidate();
        }
    }

    private void ShowLapsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        _settings.ShowStopwatchLaps = ShowLapsToggle.IsOn;
        UpdateControls();
    }

    private void UpdateControls()
    {
        StartPauseButton_Icon.Symbol = (_stopwatch.IsRunning 
                ? (_settings.ShowStopwatchLaps ? Symbol.Pause : Symbol.Stop) 
            : Symbol.Play);
        ToolTipService.SetToolTip(StartPauseButton, (_stopwatch.IsRunning ? "Stopwatch_Pause" : "Stopwatch_Start").Translate());
        LapButton.IsEnabled = _stopwatch.IsRunning;
    }

    private void CompositionTarget_Rendering(object? sender, object e)
    {
        var now = Stopwatch.GetTimestamp();
        if (_settings.StopwatchFrameRate > 0 && _lastFrameTimestamp != 0 &&
            Stopwatch.GetElapsedTime(_lastFrameTimestamp, now) < TimeSpan.FromSeconds(1d / _settings.StopwatchFrameRate))
        {
            return;
        }

        _lastFrameTimestamp = now;
        UpdateDisplay();
        InvalidateHandCanvases();
    }

    private void UpdateDisplay()
    {
        _digitalTime = FormatTime(_stopwatch.Elapsed);
    }

    private string FormatTime(TimeSpan value)
    {
        if (_settings.StopwatchUseFrameTime && _settings.StopwatchFrameRate > 0)
        {
            var frameRate = _settings.StopwatchFrameRate;
            var fractionalTicks = value.Ticks % TimeSpan.TicksPerSecond;
            var frame = Math.Min(
                (fractionalTicks * frameRate + TimeSpan.TicksPerSecond / 2) / TimeSpan.TicksPerSecond,
                frameRate - 1);
            return value.TotalHours >= 1
                ? $"{(long)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}+{frame:00}"
                : $"{value.Minutes:00}:{value.Seconds:00}+{frame:00}";
        }

        var decimalSeparator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        return value.TotalHours >= 1
            ? $"{(long)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}{decimalSeparator}{value.Milliseconds / 10:00}"
            : $"{value.Minutes:00}:{value.Seconds:00}{decimalSeparator}{value.Milliseconds / 10:00}";
    }

    private void InvalidateHandCanvases()
    {
        HandCanvas.Invalidate();
    }

    private void DialCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (_settings.StopwatchViewMode is StopwatchViewMode.DigitalOnly) { return; }

        var drawingSession = args.DrawingSession;
        var centerX = (float)sender.ActualWidth / 2;
        var centerY = (float)sender.ActualHeight / 2;
        var radius = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.44f;
        var color = GetPrimaryDrawingColor();

        drawingSession.DrawEllipse(centerX, centerY, radius, radius, color, 2);
        for (var mark = 0; mark < 60; mark++)
        {
            var angle = mark * Math.PI / 30 - Math.PI / 2;
            var major = mark % 5 == 0;
            var outerRadius = radius * 0.94;
            var innerRadius = radius * (major ? 0.82 : 0.89);
            drawingSession.DrawLine(
                centerX + (float)(Math.Cos(angle) * innerRadius),
                centerY + (float)(Math.Sin(angle) * innerRadius),
                centerX + (float)(Math.Cos(angle) * outerRadius),
                centerY + (float)(Math.Sin(angle) * outerRadius),
                color,
                major ? 2 : 1);

            if (major)
            {
                var number = (mark == 0 ? 12 : mark / 5).ToString();
                var textRadius = radius * 0.68f;
                using var format = new CanvasTextFormat
                {
                    FontSize = Math.Max(10, radius * 0.11f),
                    HorizontalAlignment = CanvasHorizontalAlignment.Center,
                    VerticalAlignment = CanvasVerticalAlignment.Center,
                };
                drawingSession.DrawText(
                    number,
                    centerX + (float)(Math.Cos(angle) * textRadius),
                    centerY + (float)(Math.Sin(angle) * textRadius),
                    color,
                    format);
            }
        }
    }

    private void HandCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var centerX = (float)sender.ActualWidth / 2;
        var centerY = (float)sender.ActualHeight / 2;
        var radius = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.38f;
        if (_settings.StopwatchViewMode is StopwatchViewMode.AnalogAndDigital or StopwatchViewMode.AnalogOnly)
        {
            var elapsed = _stopwatch.Elapsed;
            var angle = (elapsed.TotalSeconds % 60) * Math.PI / 30 - Math.PI / 2;
            var handColor = GetAccentDrawingColor();

            args.DrawingSession.DrawLine(
                centerX,
                centerY,
                centerX + (float)(Math.Cos(angle) * radius),
                centerY + (float)(Math.Sin(angle) * radius),
                handColor,
                3);
            args.DrawingSession.FillCircle(centerX, centerY, 5, handColor);
        }

        if (_settings.StopwatchViewMode is StopwatchViewMode.AnalogAndDigital or StopwatchViewMode.DigitalOnly)
        {
            var textColor = GetPrimaryDrawingColor();
            DrawDigitalTime(sender, args.DrawingSession, centerX, centerY, textColor);
        }

        _hasRenderedInitialFrame = true;
    }

    private Windows.UI.Color GetPrimaryDrawingColor()
    {
        return ((SolidColorBrush)ThemePrimaryColorSource.Foreground).Color;
    }

    private Windows.UI.Color GetAccentDrawingColor()
    {
        return ((SolidColorBrush)ThemeAccentColorSource.Foreground).Color;
    }

    private void DrawDigitalTime(CanvasControl sender, CanvasDrawingSession drawingSession, float centerX, float centerY, Windows.UI.Color color)
    {
        if (sender.ActualWidth <= 0 || sender.ActualHeight <= 0)
        {
            return;
        }

        var fontSize = Math.Clamp(Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.085f, 16f, 34f)
            * (_settings.StopwatchViewMode is StopwatchViewMode.DigitalOnly ? 1.5f : 1f);
        EnsureDigitalTextLayouts(sender.Device, fontSize);

        var characterWidth = fontSize * 0.72f;
        var lineHeight = fontSize * 1.4f;
        var x = centerX - _digitalTime.Length * characterWidth / 2;
        var y = centerY - lineHeight / 2;

        foreach (var character in _digitalTime)
        {
            drawingSession.DrawTextLayout(_digitalTextLayouts[character], x, y, color);
            x += characterWidth;
        }
    }

    private void EnsureDigitalTextLayouts(CanvasDevice device, float fontSize)
    {
        var characters = "0123456789:.+" + CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        if (ReferenceEquals(_digitalTextDevice, device) && _digitalTextFontSize == fontSize && _digitalTextCharacters == characters)
        {
            return;
        }

        DisposeDigitalTextLayouts();
        _digitalTextDevice = device;
        _digitalTextFontSize = fontSize;
        _digitalTextCharacters = characters;

        var characterWidth = fontSize * 0.72f;
        var lineHeight = fontSize * 1.4f;
        using var format = new CanvasTextFormat
        {
            FontFamily = "Consolas",
            FontSize = fontSize,
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            VerticalAlignment = CanvasVerticalAlignment.Center,
        };

        foreach (var character in characters)
        {
            if (_digitalTextLayouts.ContainsKey(character))
            {
                continue;
            }

            _digitalTextLayouts.Add(
                character,
                new CanvasTextLayout(device, character.ToString(), format, characterWidth, lineHeight));
        }
    }

    private void DisposeDigitalTextLayouts()
    {
        foreach (var layout in _digitalTextLayouts.Values)
        {
            layout.Dispose();
        }

        _digitalTextLayouts.Clear();
        _digitalTextDevice = null;
        _digitalTextFontSize = 0;
        _digitalTextCharacters = string.Empty;
    }
}
