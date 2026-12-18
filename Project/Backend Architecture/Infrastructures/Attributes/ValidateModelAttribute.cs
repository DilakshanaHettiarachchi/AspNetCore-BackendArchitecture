using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Infrastructures.Attributes
{
    /// <summary>
    /// Validates the model using FluentValidation and returns a JSON response if validation fails.
    /// </summary>
    /// <param name="modelType"></param>
    /// <param name="jsonResponse"></param>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ValidateModelAttribute(Type modelType, bool jsonResponse = false) : Attribute, IAsyncActionFilter
    {
        private readonly Type _validatorInterfaceType = typeof(IValidator<>).MakeGenericType(modelType);

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var targetArgument = context.ActionArguments.Values.FirstOrDefault(arg => arg != null && modelType.IsInstanceOfType(arg));
            if (targetArgument is null)
            {
                var bindingError = context.ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault() ?? "Payload deserialized as null.";

                context.Result = FilterResponseHelper.BuildErrorResult(jsonResponse, StatusCodes.Status400BadRequest, $"Binding failed: {bindingError}");
                return;
            }

            if (context.HttpContext.RequestServices.GetService(_validatorInterfaceType) is not IValidator validator)
            {
                context.Result = FilterResponseHelper.BuildErrorResult(jsonResponse, StatusCodes.Status400BadRequest, "Invalid or missing request payload.");
                return;
            }

            var validationContext = new ValidationContext<object>(targetArgument);
            var validationResult = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

            if (!validationResult.IsValid)
            {
                var firstError = validationResult.Errors[0].ErrorMessage;
                context.Result = FilterResponseHelper.BuildErrorResult(jsonResponse, StatusCodes.Status400BadRequest, firstError);
                return;
            }

            await next();
        }
    }
}
