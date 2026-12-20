using Infrastructures.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace App.Web.Controllers.API
{
    [AllowAnonymous]
    [Route("api/[controller]")]
    [ApiController]
    public class CacheController(IMasterDataStoreService masterDataStoreService, ICachedPageService cachedPageService) : ControllerBase
    {
        [HttpGet("occupations")]
        public IActionResult GetOccupations()
        {
            var entry = masterDataStoreService.GetCacheEntry();
            var requestVersion = masterDataStoreService.GetEncryptedCacheVersion();

            return Ok(new
            {
                requestVersion,
                occupations = entry?.OccupationEntries?.Values
            });
        }

        [HttpGet("version")]
        public IActionResult GetCacheVersion()
        {
            var encryptedVersion = masterDataStoreService.GetEncryptedCacheVersion();
            return Ok(new
            {
                encryptedVersion
            });
        }

        [HttpGet("refresh")]
        public async Task<IActionResult> RefreshCacheEntry()
        {
            await masterDataStoreService.UpdateMasterDataCache();
            return Ok(new
            {
                status = 200,
                message = "Cache refreshed successfully.",
                version = masterDataStoreService.GetCacheVersion(),
                encryptedVersion = masterDataStoreService.GetEncryptedCacheVersion()
            }
                );
        }

        [HttpGet("clear-cached-pages")]
        public IActionResult ClearCachedPages()
        {
            cachedPageService.ClearAll();
            return Ok(new
            {
                status = 200,
                message = "Cached pages cleared successfully."
            });
        }

        [HttpGet("release-nic-cache")]
        public IActionResult ReleaseNicCache([FromServices] IApplicationManagementService applicationManagement)
        {
            applicationManagement.ReleaseNicCache();
            return Ok(new { message = "NIC hash cache released from RAM." });
        }

        [HttpGet("reload-nic-cache")]
        public async Task<IActionResult> ReloadNicCache([FromServices] IApplicationManagementService applicationManagement, [FromServices] IConfiguration config, CancellationToken ct)
        {
            string connStr = config.GetConnectionString("DefaultConnection")!;
            int count = await applicationManagement.ReloadCacheAsync(connStr, ct);
            return Ok(new { message = "NIC hash cache reloaded.", count });
        }
    }
}
