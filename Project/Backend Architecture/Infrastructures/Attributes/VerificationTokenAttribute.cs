using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Infrastructures.Attributes
{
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
