using Infrastructures.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructures.Attributes
{
    [AttributeUsage(AttributeTargets.Method)]
    public class StoreInMemoryAttribute : TypeFilterAttribute
    {
        public StoreInMemoryAttribute() : base(typeof(CachedPageFilter)) { }

        private sealed class CachedPageFilter(ICachedPageService cachedPageService) : IAsyncResultFilter
        {
            private static readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

            public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
            {
                string routeKey = context.HttpContext.Request.Path.Value ?? "/";
                if (cachedPageService.TryGet(routeKey, out var cached) && cached is not null)
                {
                    await WriteResponseAsync(context.HttpContext, cached);
                    return;
                }

                var originalBody = context.HttpContext.Response.Body;
                using var captureStream = new MemoryStream();
                context.HttpContext.Response.Body = captureStream;

                await next();

                context.HttpContext.Response.Body = originalBody;
                var newSnapshot = cachedPageService.Store(routeKey, captureStream.ToArray());

                await WriteResponseAsync(context.HttpContext, newSnapshot);
            }

            private static async Task WriteResponseAsync(HttpContext ctx, CachedPageSnapshot snap)
            {
                if (ctx.Request.Headers[HeaderNames.IfNoneMatch] == snap.ETag)
                {
                    ctx.Response.StatusCode = StatusCodes.Status304NotModified;
                    return;
                }

                ctx.Response.StatusCode = StatusCodes.Status200OK;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers[HeaderNames.ETag] = snap.ETag;
                ctx.Response.Headers[HeaderNames.CacheControl] = "public, max-age=10";

                string accept = ctx.Request.Headers[HeaderNames.AcceptEncoding].ToString();
                if (accept.Contains("br", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.Headers[HeaderNames.ContentEncoding] = "br";
                    ctx.Response.ContentLength = snap.BrotliBytes.Length;
                    await ctx.Response.Body.WriteAsync(snap.BrotliBytes);
                }
                else if (accept.Contains("gzip", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.Headers[HeaderNames.ContentEncoding] = "gzip";
                    ctx.Response.ContentLength = snap.GzipBytes.Length;
                    await ctx.Response.Body.WriteAsync(snap.GzipBytes);
                }
                else
                {
                    ctx.Response.ContentLength = snap.RawUtf8.Length;
                    await ctx.Response.Body.WriteAsync(snap.RawUtf8);
                }
            }
        }
    }
}
