using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ApplicationCreateLatencyTest
{
    internal static class Program
    {
        private static readonly string targetUrl = "http://localhost:5144/";
        private static readonly string httpPostEndpoint = "application/Create";
        private static readonly string occupationGetEndpoint = "api/cache/occupations";
        private static readonly string verifyRequestVersionGetEndpoint = "/api/cache/version";
        private static readonly string loadVerificationTokenEndpoint = "/api/token/verification-token";

        private static readonly int totalRequests = 10_00_000;
        private static readonly int concurrency = 256; // Parallel active workers
        private static readonly double pooledConnectionLifetime = 2; // Minutes

        private static long okCount = 0;
        private static long conflict409Count = 0;
        private static long badRequest400Count = 0;
        private static long versionAbortCount = 0;
        private static long failCount = 0;
        private static long totalHttpCalls = 0;
        private static long maxLatencyTicks = 0;
        private static int printedErrors = 0;

        private readonly record struct PayloadTemplate(byte[] JsonBytes, int NicByteOffset);

        private enum CycleOutcome
        {
            Success,
            VersionAbort,
            Conflict409,
            BadRequest400,
            Failed
        }

        private static async Task Main()
        {
            try
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Title = "Application Create Latency Tester - Stage 02 (Asp .Net Core 8 C#)";
                Console.WriteLine("Application Create Latency Tester - Stage 02 (Asp .Net Core 8 C#)");

                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("................................................................................................................");
                Console.WriteLine($"Launch properties : targetUrl                   = {targetUrl}");
                Console.WriteLine($"Launch properties : httpPostEndpoint            = {httpPostEndpoint}");
                Console.WriteLine($"Launch properties : occupationGetEndpoint       = {occupationGetEndpoint}");
                Console.WriteLine($"Launch properties : verifyRequestVersion        = {verifyRequestVersionGetEndpoint}");
                Console.WriteLine($"Launch properties : loadVerificationToken       = {loadVerificationTokenEndpoint}");
                Console.WriteLine($"Launch properties : totalRequests               = {totalRequests:N0}");
                Console.WriteLine($"Launch properties : concurrency                 = {concurrency} (Parallel active workers)");
                Console.WriteLine($"Launch properties : pooledConnectionLifetime    = {pooledConnectionLifetime} min");
                Console.WriteLine("................................................................................................................");

                var workers = CreateWorkerPool(concurrency, targetUrl, pooledConnectionLifetime);

                // Fetch real occupation codes during warmup so payload matches the live DB/cache
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[INIT] Fetching live occupations & requestVersion...");
                var (initVersion, initCodes) = await FetchOccupationsAsync(workers[0]);
                if (string.IsNullOrEmpty(initVersion) || initCodes.Length == 0)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("[ERROR] Failed to read requestVersion or occupations from /api/cache/occupations.");
                    DisposeWorkers(workers);
                    Console.ReadLine();
                    return;
                }

                Console.WriteLine($"[INIT] Loaded {initCodes.Length} occupations | requestVersion length: {initVersion.Length}");
                var payloads = BuildPayloadPool(8192, initCodes);

                // Warm-up cycle (uniqueNicId: 0 prevents collision with load blast 1..totalRequests)
                Console.WriteLine("[WARMUP] Executing 1 full E2E warm-up cycle...");
                var warmupResult = await ExecuteCycleAsync(workers[0], payloads[0], uniqueNicId: 0, logDiagnostics: true);
                Console.WriteLine($"[WARMUP] Result: {warmupResult}");
                Console.WriteLine("................................................................................................................");

                if (warmupResult != CycleOutcome.Success)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("[ERROR] Warm-up cycle failed. Fix the logged step above before running the blast.");
                    DisposeWorkers(workers);
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.WriteLine("Press Enter to exit...");
                    Console.ReadLine();
                    return;
                }

                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"\n[START] Blasting {totalRequests:N0} Stage 02 POST flows to {targetUrl}{httpPostEndpoint} (Concurrency: {concurrency})");

                int remaining = totalRequests;
                var sw = Stopwatch.StartNew();

                var workerTasks = Enumerable.Range(0, concurrency).Select(workerId => Task.Run(async () =>
                {
                    var client = workers[workerId];

                    while (true)
                    {
                        int cycleId = Interlocked.Decrement(ref remaining);
                        if (cycleId < 0) break;

                        var template = payloads[cycleId & (payloads.Length - 1)];
                        long uniqueNicId = cycleId + 1L;
                        long reqStart = Stopwatch.GetTimestamp();

                        try
                        {
                            bool shouldLog = Volatile.Read(ref printedErrors) < 5;
                            var outcome = await ExecuteCycleAsync(client, template, uniqueNicId, shouldLog);

                            // 4 HTTP calls per normal cycle (occupations -> token -> version -> POST create)
                            Interlocked.Add(ref totalHttpCalls, outcome == CycleOutcome.VersionAbort ? 3 : 4);

                            switch (outcome)
                            {
                                case CycleOutcome.Success:
                                    Interlocked.Increment(ref okCount);
                                    break;
                                case CycleOutcome.VersionAbort:
                                    Interlocked.Increment(ref versionAbortCount);
                                    break;
                                case CycleOutcome.Conflict409:
                                    Interlocked.Increment(ref conflict409Count);
                                    break;
                                case CycleOutcome.BadRequest400:
                                    Interlocked.Increment(ref badRequest400Count);
                                    break;
                                default:
                                    Interlocked.Increment(ref printedErrors);
                                    Interlocked.Increment(ref failCount);
                                    break;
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

                        long processed = Volatile.Read(ref okCount)
                                       + Volatile.Read(ref failCount)
                                       + Volatile.Read(ref versionAbortCount)
                                       + Volatile.Read(ref conflict409Count)
                                       + Volatile.Read(ref badRequest400Count);

                        if (processed % 100 == 0 || processed == totalRequests)
                        {
                            Console.Write($"\rProcessed: {processed:N0} / {totalRequests:N0} | OK: {okCount:N0} | 409: {conflict409Count:N0} | 400: {badRequest400Count:N0} | Fail: {failCount:N0} | Max: {maxLatencyTicks * 1000.0 / Stopwatch.Frequency:F2} ms");
                        }
                    }
                })).ToArray();

                await Task.WhenAll(workerTasks);
                sw.Stop();
                DisposeWorkers(workers);

                double totalSec = sw.Elapsed.TotalSeconds;
                double flowRps = okCount / totalSec;
                double httpRps = totalHttpCalls / totalSec;
                double maxLatencyMs = maxLatencyTicks * 1000.0 / Stopwatch.Frequency;

                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine("\n");
                Console.WriteLine("................................................................................................................");
                Console.WriteLine($"Total Time          : {totalSec:F2} seconds");
                Console.WriteLine($"Flow Throughput     : {flowRps:N0} Flows/sec");
                Console.WriteLine($"Total HTTP RPS      : {httpRps:N0} Requests/sec");
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"200 OK Count        : {okCount:N0}");
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"Version Aborts      : {versionAbortCount:N0}");
                Console.WriteLine($"409 Conflict        : {conflict409Count:N0}");
                Console.WriteLine($"400 Bad Request     : {badRequest400Count:N0}");
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"Failed/Dropped      : {failCount:N0}");
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine($"Max E2E Latency     : {maxLatencyMs:F2} ms");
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

        private static async Task<CycleOutcome> ExecuteCycleAsync(
            HttpClient client,
            PayloadTemplate template,
            long uniqueNicId,
            bool logDiagnostics)
        {
            // STEP 1: GET api/cache/occupations -> read jsonData.requestVersion
            string? requestVersion = null;
            using (var occRes = await client.GetAsync(occupationGetEndpoint, HttpCompletionOption.ResponseContentRead))
            {
                if (!occRes.IsSuccessStatusCode)
                {
                    if (logDiagnostics) Console.WriteLine($"\n[FAIL Occupations] {(int)occRes.StatusCode} {occRes.StatusCode}");
                    return CycleOutcome.Failed;
                }

                string body = await occRes.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("requestVersion", out var vProp))
                    requestVersion = vProp.GetString();
            }

            if (string.IsNullOrEmpty(requestVersion))
            {
                if (logDiagnostics) Console.WriteLine("\n[FAIL Occupations] Missing requestVersion in JSON response.");
                return CycleOutcome.Failed;
            }

            // STEP 2: GET /api/token/verification-token -> read data.token
            string? verificationToken = null;
            using (var tokenRes = await client.GetAsync(loadVerificationTokenEndpoint, HttpCompletionOption.ResponseContentRead))
            {
                if (!tokenRes.IsSuccessStatusCode)
                {
                    if (logDiagnostics) Console.WriteLine($"\n[FAIL Token] {(int)tokenRes.StatusCode} {tokenRes.StatusCode}");
                    return CycleOutcome.Failed;
                }

                string body = await tokenRes.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("token", out var tProp))
                    verificationToken = tProp.GetString();
            }

            if (string.IsNullOrEmpty(verificationToken))
            {
                if (logDiagnostics) Console.WriteLine("\n[FAIL Token] Missing token in JSON response.");
                return CycleOutcome.Failed;
            }

            // STEP 3: GET /api/cache/version -> compare jsonResult.encryptedVersion === requestVersion
            using (var verRes = await client.GetAsync(verifyRequestVersionGetEndpoint, HttpCompletionOption.ResponseContentRead))
            {
                if (!verRes.IsSuccessStatusCode)
                {
                    if (logDiagnostics) Console.WriteLine($"\n[FAIL Version Check] {(int)verRes.StatusCode} {verRes.StatusCode}");
                    return CycleOutcome.Failed;
                }

                string body = await verRes.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                string? encryptedVersion = doc.RootElement.TryGetProperty("encryptedVersion", out var evProp)
                    ? evProp.GetString()
                    : null;

                if (encryptedVersion != requestVersion)
                {
                    if (logDiagnostics) Console.WriteLine($"\n[ABORT Version Check] Mismatch: server='{encryptedVersion}' vs client='{requestVersion}'");
                    return CycleOutcome.VersionAbort;
                }
            }

            // STEP 4: Patch 12-byte NIC in pooled buffer and POST application/Create
            int payloadLen = template.JsonBytes.Length;
            byte[] buffer = ArrayPool<byte>.Shared.Rent(payloadLen);

            try
            {
                template.JsonBytes.AsSpan().CopyTo(buffer);
                WriteUniqueNic12(buffer.AsSpan(template.NicByteOffset, 12), uniqueNicId);

                using var req = new HttpRequestMessage(HttpMethod.Post, httpPostEndpoint);
                req.Headers.TryAddWithoutValidation("RequestVerificationToken", verificationToken);
                req.Headers.TryAddWithoutValidation("X-Request-Version", requestVersion);

                var content = new ReadOnlyMemoryContent(buffer.AsMemory(0, payloadLen));
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                req.Content = content;

                using var postRes = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead);

                if (postRes.StatusCode == HttpStatusCode.OK)
                    return CycleOutcome.Success;

                if (postRes.StatusCode == HttpStatusCode.Conflict)
                    return CycleOutcome.Conflict409;

                if (postRes.StatusCode == HttpStatusCode.BadRequest)
                    return CycleOutcome.BadRequest400;

                if (logDiagnostics)
                {
                    string err = await postRes.Content.ReadAsStringAsync();
                    Console.WriteLine($"\n[FAIL Create] {(int)postRes.StatusCode} {postRes.StatusCode} | {err}");
                }

                return CycleOutcome.Failed;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private static async Task<(string? Version, string[] Codes)> FetchOccupationsAsync(HttpClient client)
        {
            using var res = await client.GetAsync(occupationGetEndpoint);
            res.EnsureSuccessStatusCode();

            string body = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);

            string? version = doc.RootElement.TryGetProperty("requestVersion", out var vProp)
                ? vProp.GetString()
                : null;

            var codes = new List<string>();
            if (doc.RootElement.TryGetProperty("occupations", out var occProp) && occProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in occProp.EnumerateArray())
                {
                    if (item.TryGetProperty("code", out var cProp) && cProp.ValueKind == JsonValueKind.String)
                    {
                        var code = cProp.GetString();
                        if (!string.IsNullOrEmpty(code)) codes.Add(code);
                    }
                }
            }

            return (version, codes.ToArray());
        }

        private static HttpClient[] CreateWorkerPool(int count, string baseUrl, double lifetimeMinutes)
        {
            var baseUri = new Uri(baseUrl);
            var clients = new HttpClient[count];

            for (int i = 0; i < count; i++)
            {
                var handler = new SocketsHttpHandler
                {
                    MaxConnectionsPerServer = 4,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(lifetimeMinutes),
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli,
                    UseCookies = true,
                    CookieContainer = new CookieContainer()
                };

                var client = new HttpClient(handler)
                {
                    BaseAddress = baseUri,
                    Timeout = TimeSpan.FromSeconds(15)
                };
                client.DefaultRequestHeaders.Add("Accept-Encoding", "br, gzip");
                clients[i] = client;
            }

            return clients;
        }

        private static void DisposeWorkers(HttpClient[] workers)
        {
            foreach (var w in workers) w.Dispose();
        }

        private static PayloadTemplate[] BuildPayloadPool(int count, string[] occupationCodes)
        {
            var pool = new PayloadTemplate[count];
            var rng = new Random(42);
            ReadOnlySpan<byte> placeholder = "199000100000"u8;

            for (int i = 0; i < count; i++)
            {
                var dto = new
                {
                    OccupationId = occupationCodes[i % occupationCodes.Length],
                    NIC = "199000100000",
                    NameWithInitials = $"A. B. Perera {i}",
                    DOB = $"{rng.Next(1975, 2004)}-{rng.Next(1, 13):D2}-{rng.Next(1, 28):D2}",
                    Phone = $"077{rng.Next(1000000, 9999999)}",
                    Email = $"loadtest.user{i}@example.com",
                    Address = $"No {i + 1}, High Level Road, Colombo"
                };

                byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(dto);
                int offset = utf8.AsSpan().IndexOf(placeholder);
                if (offset < 0)
                    throw new InvalidOperationException("NIC placeholder not found in payload.");

                pool[i] = new PayloadTemplate(utf8, offset);
            }

            return pool;
        }

        private static void WriteUniqueNic12(Span<byte> dest, long id)
        {
            int year = 1970 + (int)((id / 36_500_000) % 30);
            int day = 1 + (int)((id / 100_000) % 365);
            int serial = (int)(id % 100_000);

            dest[0] = (byte)('0' + (year / 1000));
            dest[1] = (byte)('0' + ((year / 100) % 10));
            dest[2] = (byte)('0' + ((year / 10) % 10));
            dest[3] = (byte)('0' + (year % 10));

            dest[4] = (byte)('0' + (day / 100));
            dest[5] = (byte)('0' + ((day / 10) % 10));
            dest[6] = (byte)('0' + (day % 10));

            dest[7] = (byte)('0' + (serial / 10000));
            dest[8] = (byte)('0' + ((serial / 1000) % 10));
            dest[9] = (byte)('0' + ((serial / 100) % 10));
            dest[10] = (byte)('0' + ((serial / 10) % 10));
            dest[11] = (byte)('0' + (serial % 10));
        }
    }
}