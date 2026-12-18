using Infrastructures.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Cryptography;

namespace Infrastructures.Attributes
{
    /// <summary>
    /// Attribute that enforces API request version validation by comparing a specified request header against the
    /// server version.
    /// </summary>
    /// <remarks>Apply to controllers or actions to ensure clients are using the correct data version. Returns
    /// a 409 Conflict response if the versions do not match.</remarks>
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
