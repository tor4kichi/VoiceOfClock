using VoiceOfClock.Core.Models;

namespace VoiceOfClock.Core.Contracts.Models;

public interface ITimerAware
{
    Guid Id { get; }
    string Title { get; }
    SoundSourceType SoundSourceType { get; }
    string SoundContent { get; }    
}