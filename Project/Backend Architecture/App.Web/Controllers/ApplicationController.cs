using Infrastructures.Attributes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharedDomain.DTO;

namespace App.Web.Controllers
{
    [AllowAnonymous]
    public class ApplicationController : Controller
    {
        [HttpGet("/application/register")]
        [StoreInMemory]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost("/application/create")]
        [VerifyRequestVersion]
        [VerificationToken]
        public JsonResult Create(ApplicationRegisterlDTO model)
        {
            return new JsonResult(new AjaxSubmitResponseDTO
            {
                StatusCode = StatusCodes.Status200OK,
                Message = "Application submit completed & any further operations we will contact you through email. Thank you for your participation."
            })
            {
                StatusCode = StatusCodes.Status200OK
            };
        }
    }
}
