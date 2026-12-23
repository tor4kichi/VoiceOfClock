using DryIoc;
using System.Collections.Generic;
using VoiceOfClock.Core.Models.Timers;

namespace VoiceOfClock.Contracts.Services;

public interface IToastActivationAware
{
    bool ProcessToastActivation(IDictionary<string, string> args, IDictionary<string, string> props);
}
