using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace ApplicationGetLatencyTest
{
    internal static class Program
    {
        private static readonly string targetUrl = "http://localhost:5144/";
        private static readonly string getEndpoint = "application/get";

        private static readonly int totalRequests = 10000_000;
        private static readonly int concurrency = 256; // Parallel active workers
        private static readonly double pooledConnectionLifetime = 2; // Minutes

        // Random search filters to stress-test:
        // - Micro-cache hits (repeated popular prefixes)
        // - Cache misses -> Gatekeeper (_databseGate) -> DB
        // - 1-2 char guard check
        // - Empty filter (browse mode)
        private static readonly string[] SearchFilters =
        {
            "",          // No filter (browse pages)
            "197",       // NIC prefix (many matches)
            "198",
            "199",
            "1970",
            "1985",
            "1995",
            "Perera",    // Name prefix
            "A. B.",
            "077",       // Phone prefix
            "Colombo",   // Address
            "OCC",       // Random miss
            "19",        // 2-char filter (hits your < 3 char guard)
            "Z",         // 1-char filter (hits your < 3 char guard)
            "999999",     // Likely 0 results
            "a", "e", "i", "o", "u", "perera", "silva", "kumar",
            "199", "200", "97", "88", "077", "071", "colombo",
            "kandy", "galle", "xyz_no_match", "test", "user",
            "a1", "b2", "999", "000", "ra", "di", "ka", "sa"
        };

        private static long ok200Count = 0;
        private static long rejected429Count = 0;
        private static long error500Count = 0;
        private static long failCount = 0;

        private static long nonEmptyResultsCount = 0;
        private static long emptyResultsCount = 0;
        private static long totalRowsReturned = 0;
        private static long maxLatencyTicks = 0;
        private static int printedErrors = 0;

        private static async Task Main()
        {
            try
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Title = "Application Get Latency Tester - Search & Gatekeeper (Asp .Net Core 8 C#)";
                Console.WriteLine("Application Get Latency Tester - Search & Gatekeeper (Asp .Net Core 8 C#)");

                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("................................................................................................................");
                Console.WriteLine($"Launch properties : targetUrl                   = {targetUrl}");
                Console.WriteLine($"Launch properties : getEndpoint                 = {getEndpoint}");
                Console.WriteLine($"Launch properties : totalRequests               = {totalRequests:N0}");
                Console.WriteLine($"Launch properties : concurrency                 = {concurrency} (Parallel active workers)");
                Console.WriteLine($"Launch properties : pooledConnectionLifetime    = {pooledConnectionLifetime} min");
                Console.WriteLine($"Launch properties : searchFilterPool            = {SearchFilters.Length} patterns");
                Console.WriteLine("................................................................................................................");

                using var handler = new SocketsHttpHandler
                {
                    MaxConnectionsPerServer = concurrency,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(pooledConnectionLifetime),
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli
                };

                using var client = new HttpClient(handler)
                {
                    BaseAddress = new Uri(targetUrl),
                    Timeout = TimeSpan.FromSeconds(15)
                };
                client.DefaultRequestHeaders.Add("Accept-Encoding", "br, gzip");

                // 1. Warm-up request
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[WARMUP] Executing 1 warm-up GET request...");
                using (var warmup = await client.GetAsync($"{getEndpoint}?pageIndex=1&filterContext=197"))
                {
                    Console.WriteLine($"[WARMUP] Status: {(int)warmup.StatusCode} {warmup.StatusCode}");
                    Console.WriteLine("................................................................................................................");
                }

                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"\n[START] Blasting {totalRequests:N0} random GET search requests to {targetUrl}{getEndpoint} (Concurrency: {concurrency})");

                int remaining = totalRequests;
                var sw = Stopwatch.StartNew();

                var workerTasks = Enumerable.Range(0, concurrency).Select(workerId => Task.Run(async () =>
                {
                    var rng = new Random(workerId * 9973 + Environment.TickCount);

                    while (true)
                    {
                        int reqId = Interlocked.Decrement(ref remaining);
                        if (reqId < 0) break;

                        int pageIndex = rng.Next(1, 21); // Pages 1..20
                        string filter = SearchFilters[rng.Next(SearchFilters.Length)];
                        string url = string.IsNullOrEmpty(filter)
                            ? $"{getEndpoint}?pageIndex={pageIndex}"
                            : $"{getEndpoint}?pageIndex={pageIndex}&filterContext={Uri.EscapeDataString(filter)}";

                        long reqStart = Stopwatch.GetTimestamp();

                        try
                        {
                            using var res = await client.GetAsync(url, HttpCompletionOption.ResponseContentRead);

                            if (res.StatusCode == HttpStatusCode.OK)
                            {
                                Interlocked.Increment(ref ok200Count);

                                // Count how many items came back inside Data.Items (or Data.Data)
                                int itemCount = CountReturnedItems(await res.Content.ReadAsStringAsync());
                                if (itemCount > 0)
                                {
                                    Interlocked.Increment(ref nonEmptyResultsCount);
                                    Interlocked.Add(ref totalRowsReturned, itemCount);
                                }
                                else
                                {
                                    Interlocked.Increment(ref emptyResultsCount);
                                }
                            }
                            else if (res.StatusCode == HttpStatusCode.TooManyRequests) // 429 from _databseGate
                            {
                                Interlocked.Increment(ref rejected429Count);
                            }
                            else if (res.StatusCode == HttpStatusCode.InternalServerError)
                            {
                                Interlocked.Increment(ref error500Count);
                                if (Interlocked.Increment(ref printedErrors) <= 5)
                                    Console.WriteLine($"\n[500 ERROR] {url}");
                            }
                            else
                            {
                                Interlocked.Increment(ref failCount);
                            }
                        }
                        catch (Exception ex)
                        {
                            if (Interlocked.Increment(ref printedErrors) <= 5)
                                Console.WriteLine($"\n[EXCEPTION] {ex.GetType().Name}: {ex.Message}");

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

                        long processed = Volatile.Read(ref ok200Count)
                                       + Volatile.Read(ref rejected429Count)
                                       + Volatile.Read(ref error500Count)
                                       + Volatile.Read(ref failCount);

                        if (processed % 100 == 0 || processed == totalRequests)
                        {
                            Console.Write($"\rProcessed: {processed:N0} / {totalRequests:N0} | OK: {ok200Count:N0} | 429: {rejected429Count:N0} | 500: {error500Count:N0} | Fail: {failCount:N0} | Max: {maxLatencyTicks * 1000.0 / Stopwatch.Frequency:F2} ms");
                        }
                    }
                })).ToArray();

                await Task.WhenAll(workerTasks);
                sw.Stop();

                double totalSec = sw.Elapsed.TotalSeconds;
                double rps = (ok200Count + rejected429Count + error500Count) / totalSec;
                double maxLatencyMs = maxLatencyTicks * 1000.0 / Stopwatch.Frequency;

                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine("\n");
                Console.WriteLine("................................................................................................................");
                Console.WriteLine($"Total Time          : {totalSec:F2} seconds");
                Console.WriteLine($"Throughput          : {rps:N0} RPS (Requests/sec)");
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"200 OK Count        : {ok200Count:N0}");
                Console.WriteLine($"  - With Rows       : {nonEmptyResultsCount:N0}");
                Console.WriteLine($"  - Empty Results   : {emptyResultsCount:N0}");
                Console.WriteLine($"  - Total Rows Read : {totalRowsReturned:N0}");
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"429 Gate Rejected   : {rejected429Count:N0}");
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"500 Server Error    : {error500Count:N0}");
                Console.WriteLine($"Failed/Dropped      : {failCount:N0}");
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine($"Max Latency         : {maxLatencyMs:F2} ms");
                Console.WriteLine("................................................................................................................");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n[FATAL ERROR] {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                Console.ForegroundColor = ConsoleColor.White;
            }

            Console.WriteLine("Press Enter to exit...");
            Console.ReadLine();
        }

        private static int CountReturnedItems(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return 0;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("data", out var dataProp) || dataProp.ValueKind != JsonValueKind.Object)
                    return 0;

                // Checks common PagedResult<T> collection property names
                foreach (var name in new[] { "items", "records", "results", "data" })
                {
                    if (dataProp.TryGetProperty(name, out var listProp) && listProp.ValueKind == JsonValueKind.Array)
                        return listProp.GetArrayLength();
                }
            }
            catch { }
            return 0;
        }
    }
}