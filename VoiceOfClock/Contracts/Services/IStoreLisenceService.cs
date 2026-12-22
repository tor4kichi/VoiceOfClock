using R3;
using System;
using System.Threading.Tasks;

namespace VoiceOfClock.Contracts.Services;

public interface IStoreLisenceService
{
    ReadOnlyReactiveProperty<bool> IsActive { get; }
    ReadOnlyReactiveProperty<bool> IsTrial { get; }
    ReadOnlyReactiveProperty<bool> IsTrialOwnedByThisUser { get; }
    ReadOnlyReactiveProperty<bool> NowUpdating { get; }

    ValueTask EnsureInitializeAsync();
    Task<(bool IsSuccessed, Exception? error)> RequestPurchaiceLisenceAsync(string dialogTitle);
}