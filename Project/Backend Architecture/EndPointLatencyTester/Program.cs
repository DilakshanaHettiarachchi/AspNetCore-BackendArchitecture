using System.Diagnostics;
using System.Net;

namespace EndPointLatencyTester
{
    internal static class Program
    {
        private readonly static string targetUrl = "http://localhost:5144/application/register";
        private readonly static int totalRequests = 100_000;
        private readonly static int concurrency = 256; // Parallel active workers
        private readonly static double pooledConnectionLifetime = 2; // Minutes

        private static long okCount = 0;
        private static long failCount = 0;
        private static long totalBytes = 0;
        private static long maxLatencyTicks = 0;

        private static async Task Main()
        {
            Console.ForegroundColor = ConsoleColor.White;
            Console.Title = "End point latency tester (Asp .Net Core 8 (C#) Backend Architecture)";
            Console.WriteLine("End point latency tester (Asp .Net Core 8 (C#) Backend Architecture)");

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("................................................................................................................");
            Console.WriteLine($"Launch properties : targetUrl                   = {targetUrl}");
            Console.WriteLine($"Launch properties : totalRequests               = {totalRequests}");
            Console.WriteLine($"Launch properties : concurrency                 = {concurrency} (Parallel active workers)");
            Console.WriteLine($"Launch properties : pooledConnectionLifetime    = {pooledConnectionLifetime}");
            using var handler = new SocketsHttpHandler
            {
                MaxConnectionsPerServer = concurrency,
                PooledConnectionLifetime = TimeSpan.FromMinutes(pooledConnectionLifetime),
                AutomaticDecompression = DecompressionMethods.None // Measure true compressed wire bytes
            };

            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.Add("Accept-Encoding", "br");

            // 1. Warm-up request (populates InMemoryPageCacheService before timing starts)
            using (var warmup = await client.GetAsync(targetUrl))
            {
                Console.WriteLine($"Warmup Status: {(int)warmup.StatusCode} {warmup.StatusCode} | Encoding: {warmup.Content.Headers.ContentEncoding}");
                Console.WriteLine("................................................................................................................");
            }

            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n[HttpClient.GetAsync] Blasting {totalRequests:N0} GET requests to {targetUrl} (Concurrency: {concurrency})");
            var sw = Stopwatch.StartNew();

            await Parallel.ForEachAsync(Enumerable.Range(0, totalRequests), new ParallelOptions { MaxDegreeOfParallelism = concurrency },
                async (_, ct) =>
                {
                    long reqStart = Stopwatch.GetTimestamp();
                    try
                    {
                        using var response = await client.GetAsync(targetUrl, HttpCompletionOption.ResponseContentRead, ct);
                        long wireBytes = response.Content.Headers.ContentLength ?? 0;

                        if (response.IsSuccessStatusCode)
                        {
                            Interlocked.Increment(ref okCount);
                            Interlocked.Add(ref totalBytes, wireBytes);
                        }
                        else
                        {
                            Interlocked.Increment(ref failCount);
                        }
                    }
                    catch
                    {
                        Interlocked.Increment(ref failCount);
                    }
                    finally
                    {
                        long elapsed = Stopwatch.GetTimestamp() - reqStart;
                        long prevMax;
                        while (elapsed > (prevMax = Volatile.Read(ref maxLatencyTicks)))
                        {
                            if (Interlocked.CompareExchange(ref maxLatencyTicks, elapsed, prevMax) == prevMax)
                                break;
                        }
                    }
                    Console.Write($"\rProcessed: {okCount + failCount} / {totalRequests:N0} | OK: {okCount:N0} | Fail: {failCount:N0} | Max Latency: {maxLatencyTicks * 1000.0 / Stopwatch.Frequency:F2} ms");
                });
            sw.Stop();

            double totalSec = sw.Elapsed.TotalSeconds;
            double rps = okCount / totalSec;
            double maxLatencyMs = maxLatencyTicks * 1000.0 / Stopwatch.Frequency;
            double totalMb = totalBytes / (1024.0 * 1024.0);

            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine(" ");
            Console.WriteLine("................................................................................................................");
            Console.WriteLine($"Total Time     : {totalSec:F2} seconds");
            Console.WriteLine($"Throughput     : {rps:N0} RPS (Requests/sec)");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"200 OK Count   : {okCount:N0}");
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Failed/Dropped : {failCount:N0}");
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"Max Latency    : {maxLatencyMs:F2} ms");
            Console.WriteLine($"Wire Data Read : {totalMb:F2} MB");
            Console.WriteLine("................................................................................................................");
            Console.WriteLine("Press any key to exit...");
            Console.ReadLine();
        }
    }
}
