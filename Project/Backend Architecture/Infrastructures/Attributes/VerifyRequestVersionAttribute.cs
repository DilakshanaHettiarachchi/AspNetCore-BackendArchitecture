using Infrastructures.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Cryptography;

namespace Infrastructures.Attributes
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
    public sealed class VerifyRequestVersionAttribute : TypeFilterAttribute
    {
        public VerifyRequestVersionAttribute(string headerName = "X-Request-Version", bool jsonResponse = false) : base(typeof(VerifyRequestVersionFilter))
        {
            Arguments = [headerName, jsonResponse];
        }

        private sealed class VerifyRequestVersionFilter(string headerName, bool jsonResponse, IMasterDataStoreService masterDataStoreService) : IAsyncActionFilter
        {
            public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
            {
                var clientVersion = context.HttpContext.Request.Headers[headerName].ToString();
                var serverVersion = masterDataStoreService.GetEncryptedCacheVersion();

                if (!IsVersionMatch(clientVersion, serverVersion))
                {
                    if (!IsVersionMatch(clientVersion, serverVersion))
                    {
                        context.Result = FilterResponseHelper.BuildErrorResult(
                            jsonResponse,
                            StatusCodes.Status409Conflict,
                            "Form or reference version is outdated. Refreshing latest data.");
                        return;
                    }
                    return;
                }

                await next();
            }

            private static bool IsVersionMatch(string? left, string? right)
            {
                if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
                    return false;

                var leftBytes = System.Text.Encoding.UTF8.GetBytes(left);
                var rightBytes = System.Text.Encoding.UTF8.GetBytes(right);

                return leftBytes.Length == rightBytes.Length &&
                       CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
            }
        }
    }
}
