using System.Threading.Tasks;

namespace VoiceOfClock.Contracts.Services;

public interface IStartupTaskDialogService
{
    Task ShowAsync();
    Task<bool?> IsEnabledAsync();
    Task<bool?> ToggleAsync();
}