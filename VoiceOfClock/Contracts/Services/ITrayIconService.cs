using System;

namespace VoiceOfClock.Contracts.Services;

public interface ITrayIconService : IDisposable
{
    event EventHandler? OpenWindowRequested;
    event EventHandler? OpenAlarmRequested;
    event EventHandler? OpenTimerRequested;
    event EventHandler? OpenTimeSpeechRequested;
    event EventHandler? ExitRequested;

    void SetEnabled(bool enabled);
}
