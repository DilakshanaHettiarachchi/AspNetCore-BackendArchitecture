using Infrastructures.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SharedDomain.DTO;
using System.Buffers;

namespace Infrastructures.Services
{
    public class ApplicationIngestionBackgroundService(IApplicationManagementService applicationManager, ApplicationRollingDiskWALQueue walQueue, IConfiguration configuration, ILogger<ApplicationIngestionBackgroundService> logger) : BackgroundService
    {
        private readonly IApplicationManagementService _applicationManager = applicationManager;
        private readonly ApplicationRollingDiskWALQueue _walQueue = walQueue;
        private readonly ILogger<ApplicationIngestionBackgroundService> _logger = logger;
        private readonly string _connectionString = configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("DefaultConnection string is missing.");

        private const int MaxBatchSize = 5_000;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var buffer = ArrayPool<ApplicationRegisterlDTOStruct>.Shared.Rent(MaxBatchSize);
                try
                {
                    var (count, segId, nextOffset) = await _walQueue.ReadBatchAsync(
                        buffer,
                        MaxBatchSize,
                        stoppingToken);

                    if (count > 0)
                    {
                        var (total, inserted, failed) = await _applicationManager.FlushBatchToSqlAsync(
                            buffer,
                            count,
                            _connectionString,
                            stoppingToken);

                        await _walQueue.CommitBatchAsync(segId, nextOffset, stoppingToken);

                        if (failed > 0)
                        {
                            _logger.LogWarning(
                                "WAL Batch flushed with rejections: Total={Total}, Inserted={Inserted}, Failed={Failed}",
                                total, inserted, failed);
                        }
                    }
                    else
                    {
                        await Task.Delay(15, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error flushing WAL batch to SQL Server. Retrying in 500ms...");
                    await Task.Delay(500, stoppingToken);
                }
                finally
                {
                    ArrayPool<ApplicationRegisterlDTOStruct>.Shared.Return(buffer, clearArray: true);
                }
            }
        }
    }
}
