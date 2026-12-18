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
        [VerifyRequestVersion(jsonResponse: true)]
        [VerificationToken(jsonResponse: true)]
        [ValidateModel(typeof(ApplicationRegisterlDTO), jsonResponse: true)]
        public JsonResult Create([FromBody] ApplicationRegisterlDTO model)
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
