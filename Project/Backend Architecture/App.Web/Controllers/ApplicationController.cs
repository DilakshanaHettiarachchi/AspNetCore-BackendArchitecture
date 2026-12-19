using Infrastructures.Attributes;
using Infrastructures.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharedDomain.DTO;

namespace App.Web.Controllers
{
    [AllowAnonymous]
    public class ApplicationController(IApplicationManagementService applicationManagement, IMasterDataStoreService masterDataStoreService) : Controller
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
            var occupations = masterDataStoreService.GetCacheEntry()?.OccupationEntries;
            var validationResult = applicationManagement.ValidateAndReserveNic(model);
            if (!validationResult.IsValid || occupations == null)
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    Message = validationResult.Message
                })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }

            var record = new ApplicationRegisterlDTOStruct(
                Id: Guid.NewGuid().ToString("N"), // Sequential ID prevents SQL Server index fragmentation
                NIC: model.NIC,
                NameWithInitials: model.NameWithInitials,
                DOB: model.DOB!.Value,
                Phone: model.Phone,
                Email: model.Email,
                Address: model.Address,
                OccupationId: validationResult.Data
            );

            if (!applicationManagement.TryEnqueue(in record))
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status503ServiceUnavailable,
                    Message = "Registration queue is currently at full capacity. Please retry shortly."
                })
                {
                    StatusCode = StatusCodes.Status503ServiceUnavailable
                };
            }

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
