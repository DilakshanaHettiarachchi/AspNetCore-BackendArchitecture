using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Infrastructures.Attributes
{
    /// <summary>
    /// Attribute that enforces anti-forgery token validation on action methods to protect against cross-site request
    /// forgery (CSRF) attacks.
    /// </summary>
    /// <remarks>Apply to controller actions to require a valid anti-forgery token. Supports both standard and
    /// JSON responses based on the specified parameter.</remarks>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class VerificationTokenAttribute : TypeFilterAttribute
    {
        public VerificationTokenAttribute(bool jsonResponse = false) : base(typeof(VerificationTokenFilter))
        {
            Arguments = [jsonResponse];
        }

        private sealed class VerificationTokenFilter(IAntiforgery antiforgery, bool jsonResponse) : IAsyncActionFilter
        {
            public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
            {
                try
                {
                    await antiforgery.ValidateRequestAsync(context.HttpContext);
                }
                catch (AntiforgeryValidationException)
                {
                    context.Result = FilterResponseHelper.BuildErrorResult(jsonResponse, StatusCodes.Status400BadRequest, "Oops, seems your application is outdated. Please try again with refresh the page.");
                    return;
                }
                await next();
            }
        }
    }
}
