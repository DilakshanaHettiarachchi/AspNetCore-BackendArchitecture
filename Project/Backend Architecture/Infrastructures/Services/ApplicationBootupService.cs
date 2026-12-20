using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace Infrastructures.Services
{
    public class ApplicationBootupService(IMasterDataStoreService masterDataStoreService, ILogger<ApplicationBootupService> logger, IConfiguration configuration, IApplicationManagementService applicationManagementService) : IHostedService
    {
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            string connectionString = configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
            #region Cache Service
            masterDataStoreService.SetInitialCacheVersion(1000);
            await masterDataStoreService.UpdateMasterDataCache(cancellationToken);
            var snap = masterDataStoreService.GetVersionSnapshot();

            logger.LogInformation(
                    "Master cache initialized on startup. CacheVersion={Version}, EncCacheVersion={Enc}",
                    snap.Version,
                    snap.Encrypted);

            Debug.WriteLine(snap.Encrypted);
            Debug.WriteLine(snap.Version);
            #endregion

            #region MyRegion
            //await applicationManagementService.ReloadCacheAsync(connectionString, cancellationToken);
            #endregion
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
