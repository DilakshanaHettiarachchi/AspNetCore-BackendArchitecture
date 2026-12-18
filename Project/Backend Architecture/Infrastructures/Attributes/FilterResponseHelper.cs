using Microsoft.AspNetCore.Mvc;
using SharedDomain.DTO;

namespace Infrastructures.Attributes
{
    internal static class FilterResponseHelper
    {
        public static IActionResult BuildErrorResult(bool jsonResponse, int statusCode, string message)
        {
            if (jsonResponse)
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = statusCode,
                    Message = message
                })
                {
                    StatusCode = statusCode
                };
            }

            return new ObjectResult(new { message })
            {
                StatusCode = statusCode
            };
        }
    }
}