using DatabaseAccess.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Infrastructures.Services
{
    /// <summary>
    /// Store system most wanted master data in memory for better performance, and reduce database access.
    /// </summary>
    public interface IMasterDataStoreService
    {
        public Task UpdateMasterDataCache(CancellationToken cancellationToken = default);
        public void SetInitialCacheVersion(int version);
        public string GetEncryptedCacheVersion();
        public int GetCacheVersion();
        CacheVersionSnapshot GetVersionSnapshot();
        CacheEntry? GetCacheEntry();
    }

    /// <summary>
    /// Store system most wanted master data in memory for better performance, and reduce database access.
    /// </summary>
    public class MasterDataStoreService(IServiceScopeFactory serviceScopeFactory) : IMasterDataStoreService
    {
        private readonly object _syncRoot = new();
        private CacheVersionSnapshot snapshot = new(1, CacheVersionCodec.Encode(1));
        private volatile CacheEntry? cacheEntry;
        private readonly IServiceScopeFactory _serviceScopeFactory = serviceScopeFactory;

        private ConcurrentDictionary<long, OccupationMasterEntryStruct> _occupationMasterDataCacheEnrty = new();

        public async Task UpdateMasterDataCache(CancellationToken cancellationToken = default)
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            _occupationMasterDataCacheEnrty = await FetchOccupationAsync(context, cancellationToken);
            cacheEntry = new CacheEntry(_occupationMasterDataCacheEnrty);

            await Task.CompletedTask;
            lock (_syncRoot)
            {
                int nextVersion = snapshot.Version + 1;
                snapshot = new CacheVersionSnapshot(nextVersion, CacheVersionCodec.Encode(nextVersion));
            }
        }

        public void SetInitialCacheVersion(int version)
        {
            lock (_syncRoot)
            {
                snapshot = new CacheVersionSnapshot(version, CacheVersionCodec.Encode(version));
            }
        }

        public string GetEncryptedCacheVersion() => snapshot.Encrypted;

        public int GetCacheVersion() => snapshot.Version;

        public CacheVersionSnapshot GetVersionSnapshot() => snapshot;

        public CacheEntry? GetCacheEntry() => cacheEntry;

        /// <summary>
        /// Fetches occupation master data from the database and returns it as a concurrent dictionary for thread-safe access. This method retrieves all occupation records, constructs a dictionary with their IDs as keys and corresponding entry structs as values, and returns the populated dictionary.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        private static async Task<ConcurrentDictionary<long, OccupationMasterEntryStruct>> FetchOccupationAsync(AppDbContext context, CancellationToken cancellationToken = default)
        {
            var rows = await context.Occupations.AsNoTracking().ToListAsync(cancellationToken);
            var dict = new ConcurrentDictionary<long, OccupationMasterEntryStruct>(
                concurrencyLevel: Environment.ProcessorCount,
                capacity: rows.Count);
            foreach (var row in rows)
            {
                var entry = new OccupationMasterEntryStruct
                {
                    Id = row.Id,
                    Code = row.Code,
                    Name = row.Name,
                };

                dict[row.Id] = entry;
            }
            return dict;
        }
    }

    #region Components
    /// <summary>
    /// Current cache version snapshot, used to determine if the cache is up to date or not.
    /// </summary>
    /// <param name="Version"></param>
    /// <param name="Encrypted"></param>
    public sealed record CacheVersionSnapshot(int Version, string Encrypted);

    /// <summary>
    /// Occupation master entry struct, used to store occupation master data in memory for better performance, and reduce database access.
    /// </summary>
    /// <param name="Id"></param>
    /// <param name="Code"></param>
    /// <param name="Name"></param>
    public readonly record struct OccupationMasterEntryStruct(int Id, string Code, string Name);

    /// <summary>
    /// Represents a cache entry containing entries.
    /// </summary>
    /// <param name="OccupationEntries">A dictionary of occupation entries indexed by their unique identifiers.</param>
    public sealed record CacheEntry(
        IReadOnlyDictionary<long, OccupationMasterEntryStruct>? OccupationEntries = null
     );
    #endregion

    #region Classes
    /// <summary>
    /// Provides methods for encoding and decoding cache version information using HMAC and Base64.
    /// </summary>
    public static class CacheVersionCodec
    {
        private static readonly byte[] SigningKey = Encoding.UTF8.GetBytes("24410ec2-bb40-453c-a6b5-4534e6fc881a");
        public static string Encode(int version)
        {
            Span<byte> versionBytes = stackalloc byte[sizeof(int)];
            BitConverter.TryWriteBytes(versionBytes, version);

            Span<byte> mac = stackalloc byte[32];
            HMACSHA256.HashData(SigningKey, versionBytes, mac);

            // First 8 bytes of HMAC + 4 bytes of version = 12 bytes -> compact Base64Url/Base64
            Span<byte> payload = stackalloc byte[12];
            versionBytes.CopyTo(payload);
            mac[..8].CopyTo(payload[4..]);

            return Convert.ToBase64String(payload);
        }
        public static bool TryDecode(string? token, out int version)
        {
            version = 0;
            if (string.IsNullOrWhiteSpace(token)) return false;

            Span<byte> payload = stackalloc byte[12];
            if (!Convert.TryFromBase64String(token, payload, out int bytesWritten) || bytesWritten != 12)
                return false;

            var versionBytes = payload[..4];
            var providedTag = payload[4..12];

            Span<byte> expectedMac = stackalloc byte[32];
            HMACSHA256.HashData(SigningKey, versionBytes, expectedMac);

            if (!CryptographicOperations.FixedTimeEquals(providedTag, expectedMac[..8]))
                return false;

            version = BitConverter.ToInt32(versionBytes);
            return true;
        }
    }
    #endregion
}
