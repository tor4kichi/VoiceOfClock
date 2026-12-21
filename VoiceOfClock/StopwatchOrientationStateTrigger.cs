using Microsoft.UI.Xaml;

namespace VoiceOfClock;

public enum StopwatchOrientation
{
    Portrait,
    Landscape,
}

public sealed class StopwatchOrientationStateTrigger : StateTriggerBase
{
    public static readonly DependencyProperty TargetElementProperty = DependencyProperty.Register(
        nameof(TargetElement),
        typeof(FrameworkElement),
        typeof(StopwatchOrientationStateTrigger),
        new PropertyMetadata(null, OnTargetElementChanged));

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation),
        typeof(StopwatchOrientation),
        typeof(StopwatchOrientationStateTrigger),
        new PropertyMetadata(StopwatchOrientation.Portrait, OnOrientationChanged));

    public FrameworkElement? TargetElement
    {
        get => (FrameworkElement?)GetValue(TargetElementProperty);
        set => SetValue(TargetElementProperty, value);
    }

    public StopwatchOrientation Orientation
    {
        get => (StopwatchOrientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    private static void OnTargetElementChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var trigger = (StopwatchOrientationStateTrigger)sender;
        if (args.OldValue is FrameworkElement oldElement)
        {
            oldElement.SizeChanged -= trigger.TargetElement_SizeChanged;
        }

        if (args.NewValue is FrameworkElement newElement)
        {
            newElement.SizeChanged += trigger.TargetElement_SizeChanged;
        }

        trigger.UpdateState();
    }

    private static void OnOrientationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        ((StopwatchOrientationStateTrigger)sender).UpdateState();
    }

    private void TargetElement_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateState();
    }

    private void UpdateState()
    {
        var element = TargetElement;
        if (element is null || element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            SetActive(false);
            return;
        }

        var isPortrait = element.ActualHeight >= element.ActualWidth;
        SetActive(Orientation == StopwatchOrientation.Portrait ? isPortrait : !isPortrait);
    }
}
