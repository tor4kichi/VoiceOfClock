using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VoiceOfClock.Contracts.Services;
using Windows.ApplicationModel;
using Windows.Services.Store;
using WinRT.Interop;

namespace VoiceOfClock.Services;

public sealed class StoreAppUpdateService : IStoreAppUpdateService
{
    private readonly StoreContext _context = StoreContext.GetDefault();
    private IReadOnlyList<StorePackageUpdate> _availableUpdates = Array.Empty<StorePackageUpdate>();

    public async Task<StoreAppUpdateInfo?> CheckForUpdateAsync()
    {
        _availableUpdates = await _context.GetAppAndOptionalStorePackageUpdatesAsync();

        var appUpdate = _availableUpdates.FirstOrDefault(update =>
            string.Equals(update.Package.Id.Name, Package.Current.Id.Name, StringComparison.OrdinalIgnoreCase));

        if (appUpdate is null)
        {
            return null;
        }

        var version = appUpdate.Package.Id.Version;
        var formattedVersion = new Version(version.Major, version.Minor, version.Build, version.Revision).ToString(4);
        return new StoreAppUpdateInfo(formattedVersion);
    }

    public async Task<StorePackageUpdateState?> InstallUpdateAsync()
    {
        if (_availableUpdates.Count == 0)
        {
            return null;
        }

        App.Current.InitializeWithWindow(_context);
        var result = await _context.RequestDownloadAndInstallStorePackageUpdatesAsync(_availableUpdates);
        return result.OverallState;
    }
}
