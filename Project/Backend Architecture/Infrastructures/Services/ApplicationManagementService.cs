using Infrastructures.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlClient.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualBasic;
using SharedDomain.DTO;
using SharedDomain.Models;
using System.Collections.Concurrent;
using System.Data;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace Infrastructures.Services
{
    public interface IApplicationManagementService
    {
        BasicValidationWithDataResult<int> ValidateDTOPayload(ApplicationRegisterlDTO model);
        bool TryEnqueue(in ApplicationRegisterlDTOStruct record);
        ChannelReader<ApplicationRegisterlDTOStruct> Reader { get; }
        Task<(int Total, int Inserted, int Failed)> FlushBatchToSqlAsync(ApplicationRegisterlDTOStruct[] buffer, int count, string connectionString, CancellationToken ct);
        public void WarmupExistingNic(ReadOnlySpan<char> nic);
        public BasicValidationWithDataResult<int> ValidateAndReserveNic(ApplicationRegisterlDTO model);
        public void ReleaseReservedNic(string nic);
        public Task<PagedResult<ApplicationModelDTO>> GetPagedApplicationsAsync(string filterContent, int pageNumber, int pageSize, CancellationToken ct = default);
        public bool TryUnprotectId(string protectedId, out string rawId);
    }

    public class ApplicationManagementService : IApplicationManagementService
    {
        private readonly string _connectionString;
        private readonly IMasterDataStoreService _masterDataStoreService;
        private readonly Channel<ApplicationRegisterlDTOStruct> _channel;
        private readonly ApplicationRollingDiskWALQueue _walQueue;
        private readonly ConcurrentDictionary<ulong, byte> _registeredNicHashes = new(concurrencyLevel: Environment.ProcessorCount * 2, capacity: 20_500_000);
        private static readonly SqlMetaData[] ApplicationTvpMetaData =
        [
            new("RowIndex",            SqlDbType.Int),
            new("Id",                  SqlDbType.NVarChar, 128),
            new("NIC",                 SqlDbType.VarChar, 20),
            new("NameWithInitials",    SqlDbType.NVarChar, 128),
            new("DOB",                 SqlDbType.Date),
            new("Phone",               SqlDbType.VarChar, 20),
            new("Email",               SqlDbType.NVarChar, 128),
            new("Address",             SqlDbType.NVarChar, 256),
            new("occupationId", SqlDbType.Int)
        ];
        private readonly IDataProtector _idProtector;
        public ApplicationManagementService(IMasterDataStoreService masterDataStoreService, IConfiguration configuration, ApplicationRollingDiskWALQueue walQueue, IDataProtectionProvider dataProtectionProvider)
        {
            _masterDataStoreService = masterDataStoreService;
            _walQueue = walQueue;

            _channel = Channel.CreateBounded<ApplicationRegisterlDTOStruct>(new BoundedChannelOptions(250_000)
            {
                SingleReader = false, // Parallel SQL Workers 2-4ක් දාන්න පුළුවන්
                SingleWriter = false, // Concurrent HTTP Request threads ගොඩකින් ලියන්න පුළුවන්
                FullMode = BoundedChannelFullMode.Wait
            });

            _connectionString = Environment.GetEnvironmentVariable("DefaultConnection")
                        ?? configuration.GetConnectionString("DefaultConnection")
                        ?? throw new InvalidOperationException("Database connection string is not configured.");
            _idProtector = dataProtectionProvider.CreateProtector("BackendArchitecture.Application.Id.v1");
        }

        public ChannelReader<ApplicationRegisterlDTOStruct> Reader => _channel.Reader;

        public async Task<(int Total, int Inserted, int Failed)> FlushBatchToSqlAsync(ApplicationRegisterlDTOStruct[] buffer, int count, string connectionString, CancellationToken ct)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = new SqlCommand("[mock].[usp_BulkInsertApplicatiuons]", conn)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 30
            };

            var tvpParam = cmd.Parameters.AddWithValue("@Batch", StreamBatchToSql(buffer, count));
            tvpParam.SqlDbType = SqlDbType.Structured;
            tvpParam.TypeName = "[mock].[PersonRegisterBatchType]";

            await using var reader = await cmd.ExecuteReaderAsync(ct);

            int totalSubmitted = 0;
            int insertedCount = 0;
            int failedCount = 0;

            // 1. First Result Set: Summary counts (Columns: 0=TotalSubmitted, 1=InsertedCount, 2=FailedCount)
            if (await reader.ReadAsync(ct))
            {
                totalSubmitted = reader.GetInt32(0);
                insertedCount = reader.GetInt32(1);
                failedCount = reader.GetInt32(2);
            }

            // 2. Advance to Second Result Set: Failed records (Columns: 0=RowIndex, 1=NIC, 2=FailReason)
            if (failedCount > 0 && await reader.NextResultAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    int rowIndex = reader.GetInt32(0);
                    string failedNic = reader.GetString(1);
                    string failReason = reader.GetString(2);

                    // Release reserved NIC hash in memory so rejected records don't stay blocked
                    ReleaseReservedNic(failedNic);
                }
            }

            return (totalSubmitted, insertedCount, failedCount);
        }

        public bool TryEnqueue(in ApplicationRegisterlDTOStruct record)
        {
            return _walQueue.TryEnqueue(in record);
        }

        public BasicValidationWithDataResult<int> ValidateAndReserveNic(ApplicationRegisterlDTO model)
        {
            var masterCacheEntry = _masterDataStoreService.GetCacheEntry();
            if (masterCacheEntry?.OccupationEntries is null)
                return BasicValidationWithDataResult<int>.Failure("Reference data is temporarily unavailable.");

            if (!TryGetOccupationId(model.OccupationId, masterCacheEntry.OccupationEntries, out int appliedOccupationId))
                return BasicValidationWithDataResult<int>.Failure("Selected occupation is invalid.");

            // NIC Duplicate Check & Atomic Reservation (0 Bytes Heap Allocation!)
            ulong nicHash = ComputeNicHash(model.NIC.AsSpan().Trim());
            if (!_registeredNicHashes.TryAdd(nicHash, 1))
            {
                return BasicValidationWithDataResult<int>.Failure("NIC number is already registered.");
            }

            return BasicValidationWithDataResult<int>.Success(appliedOccupationId);
        }

        public BasicValidationWithDataResult<int> ValidateDTOPayload(ApplicationRegisterlDTO model)
        {
            var masterCacheEntry = _masterDataStoreService.GetCacheEntry();
            if (masterCacheEntry?.OccupationEntries is null)
                return BasicValidationWithDataResult<int>.Failure("Reference data is temporarily unavailable.");

            if (!TryGetOccupationId(model.OccupationId, masterCacheEntry.OccupationEntries, out int occupationId))
                return BasicValidationWithDataResult<int>.Failure("Selected occupation is invalid.");

            return BasicValidationWithDataResult<int>.Success(occupationId);
        }

        private static bool TryGetOccupationId(string occupationCode, IReadOnlyDictionary<long, OccupationMasterEntryStruct> occupations, out int occupationId)
        {
            foreach (var kvp in occupations)
            {
                if (string.Equals(kvp.Value.Code, occupationCode, StringComparison.OrdinalIgnoreCase))
                {
                    occupationId = (int)kvp.Key;
                    return true;
                }
            }

            occupationId = 0;
            return false;
        }

        public void WarmupExistingNic(ReadOnlySpan<char> nic)
        {
            ulong hash = ComputeNicHash(nic);
            _registeredNicHashes.TryAdd(hash, 1);
        }

        public void ReleaseReservedNic(string nic)
        {
            if (string.IsNullOrWhiteSpace(nic)) return;

            string normalizedNic = nic.Trim().ToUpperInvariant();
            ulong nicHash = ComputeNicHash(normalizedNic);
            _registeredNicHashes.TryRemove(nicHash, out _);
        }

        private static IEnumerable<SqlDataRecord> StreamBatchToSql(ApplicationRegisterlDTOStruct[] buffer, int count)
        {
            var record = new SqlDataRecord(ApplicationTvpMetaData);

            for (int i = 0; i < count; i++)
            {
                record.SetInt32(0, i);
                record.SetString(1, buffer[i].Id);
                record.SetString(2, buffer[i].NIC);
                record.SetString(3, buffer[i].NameWithInitials);
                record.SetDateTime(4, buffer[i].DOB.ToDateTime(TimeOnly.MinValue));
                record.SetString(5, buffer[i].Phone);
                record.SetString(6, buffer[i].Email);
                record.SetString(7, buffer[i].Address);
                record.SetInt32(8, buffer[i].OccupationId);

                yield return record;
            }
        }

        private static ulong ComputeNicHash(ReadOnlySpan<char> nic)
        {
            const ulong fnvOffsetBasis = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;

            ulong hash = fnvOffsetBasis;

            for (int i = 0; i < nic.Length; i++)
            {
                // Case-insensitive normalization without allocating strings
                char c = char.ToUpperInvariant(nic[i]);
                hash ^= c;
                hash *= fnvPrime;
            }

            return hash;
        }

        public async Task<PagedResult<ApplicationModelDTO>> GetPagedApplicationsAsync(string filterContent, int pageNumber, int pageSize, CancellationToken ct = default)
        {
            // Defensive check
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = 20;
            if (pageSize > 100) pageSize = 100;

            var items = new List<ApplicationModelDTO>(pageSize);
            long totalCount = 0;

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(ct);

            await using var command = new SqlCommand("[mock].[usp_GetPagedApplications]", connection)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 30
            };

            command.Parameters.Add("@FilterContent", SqlDbType.NVarChar, 150).Value =
                string.IsNullOrWhiteSpace(filterContent) ? DBNull.Value : filterContent.Trim();
            command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);

            // 1. Read TotalCount (Result Set 1)
            if (await reader.ReadAsync(ct))
            {
                totalCount = reader.GetInt64(0);
            }

            // 2. Move to Paged Rows (Result Set 2)
            if (totalCount > 0 && await reader.NextResultAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    items.Add(new ApplicationModelDTO
                    {
                        Id = reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                        NIC = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                        NameWithInitials = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                        DOB = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                        Phone = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                        Email = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                        Address = reader.IsDBNull(6) ? string.Empty : reader.GetString(6),
                        OccupationName = reader.IsDBNull(7) ? string.Empty : reader.GetString(7),
                        RowVersion = reader.IsDBNull(8) ? string.Empty: Convert.ToBase64String(reader.GetFieldValue<byte[]>(8)),

                    });
                }

                //Protect
                foreach (var raw in items)
                {
                    raw.Id = _idProtector.Protect(raw.Id);
                }
            }

            int totalPageCount = totalCount > 0
                ? (int)Math.Ceiling((double)totalCount / pageSize)
                : 0;

            var result = new PagedResult<ApplicationModelDTO>
            {
                TotalPageCount = totalPageCount,
                PageSize = pageSize,
                CurrentPageNumber = totalPageCount > 0 ? pageNumber : 0,
                Items = items
            };

            result.UpdateDescription();

            return result;
        }
        public bool TryUnprotectId(string protectedId, out string rawId)
        {
            rawId = string.Empty;
            if (string.IsNullOrWhiteSpace(protectedId))
                return false;

            try
            {
                var plain = _idProtector.Unprotect(protectedId);
                rawId = plain;
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
        }
    }
}
