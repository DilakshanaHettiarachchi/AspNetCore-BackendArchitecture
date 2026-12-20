using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace App.Web.Controllers.API
{
    [AllowAnonymous]
    [Route("api/[controller]")]
    [ApiController]
    public class TokenController(IAntiforgery antiforgery) : ControllerBase
    {
        [HttpGet("verification-token")]
        public IActionResult GetVerificationToken()
        {
            var tokens = antiforgery.GetAndStoreTokens(HttpContext);
            return Ok(new
            {
                token = tokens.RequestToken,
                headerName = tokens.HeaderName //"RequestVerificationToken"
            });
        }

    }
}
