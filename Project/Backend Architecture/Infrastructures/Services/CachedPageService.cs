using System.Collections.Concurrent;
using System.IO.Compression;

namespace Infrastructures.Services
{
    /// <summary>
    /// Contains methods for caching and retrieving page snapshots, which include raw HTML bytes and their compressed versions using Brotli and Gzip algorithms. This service is designed to improve performance by serving cached content for frequently accessed routes.
    /// </summary>
    public interface ICachedPageService
    {
        /// <summary>
        /// Tries to get the cached page snapshot for the given route key.
        /// </summary>
        /// <param name="routeKey"></param>
        /// <param name="snapshot"></param>
        /// <returns></returns>
        public bool TryGet(string routeKey, out CachedPageSnapshot? snapshot);

        /// <summary>
        /// Invalidates the cached page snapshot for the given route key, removing it from the cache.
        /// </summary>
        /// <param name="routeKey"></param>
        public void Invalidate(string routeKey);

        /// <summary>
        /// Removes all items from the collection.
        /// </summary>
        public void ClearAll();

        /// <summary>
        /// Creates a new cached page snapshot for the given route key and raw HTML bytes, compressing the bytes using Brotli and Gzip algorithms, and storing it in the cache.
        /// </summary>
        /// <param name="routeKey"></param>
        /// <param name="rawHtmlBytes"></param>
        /// <returns></returns>
        public CachedPageSnapshot Store(string routeKey, byte[] rawHtmlBytes);
    }

    /// <summary>
    /// Contains methods for caching and retrieving page snapshots, which include raw HTML bytes and their compressed versions using Brotli and Gzip algorithms. This service is designed to improve performance by serving cached content for frequently accessed routes.
    /// </summary>
    public class CachedPageService : ICachedPageService
    {
        private readonly ConcurrentDictionary<string, CachedPageSnapshot> _pages = new(StringComparer.OrdinalIgnoreCase);

        public void ClearAll() => _pages.Clear();

        public void Invalidate(string routeKey) => _pages.TryRemove(routeKey, out _);

        public CachedPageSnapshot Store(string routeKey, byte[] rawHtmlBytes)
        {
            var snapshot = new CachedPageSnapshot(
                RawUtf8: rawHtmlBytes,
                BrotliBytes: CompressBrotli(rawHtmlBytes),
                GzipBytes: CompressGzip(rawHtmlBytes),
                ETag: $"\"v{DateTime.UtcNow.Ticks}-{rawHtmlBytes.Length}\"",
                CreatedUtc: DateTime.UtcNow);

            _pages[routeKey] = snapshot;
            return snapshot;
        }

        public bool TryGet(string routeKey, out CachedPageSnapshot? snapshot) => _pages.TryGetValue(routeKey, out snapshot);

        /// <summary>
        /// Compresses the given raw bytes using Brotli compression algorithm.
        /// </summary>
        /// <param name="raw"></param>
        /// <returns></returns>
        private static byte[] CompressBrotli(byte[] raw)
        {
            using var ms = new MemoryStream();
            using (var br = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                br.Write(raw);
            return ms.ToArray();
        }

        /// <summary>
        /// Compresses the given raw bytes using GZip compression algorithm.
        /// </summary>
        /// <param name="raw"></param>
        /// <returns></returns>
        private static byte[] CompressGzip(byte[] raw)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                gz.Write(raw);
            return ms.ToArray();
        }
    }

    #region Components
    public sealed record CachedPageSnapshot(byte[] RawUtf8, byte[] BrotliBytes, byte[] GzipBytes, string ETag, DateTime CreatedUtc);
    #endregion
}
