using System.Threading.Tasks;
using Windows.Services.Store;

namespace VoiceOfClock.Contracts.Services;

public interface IStoreAppUpdateService
{
    Task<StoreAppUpdateInfo?> CheckForUpdateAsync();
    Task<StorePackageUpdateState?> InstallUpdateAsync();
}

public sealed record StoreAppUpdateInfo(string Version);
