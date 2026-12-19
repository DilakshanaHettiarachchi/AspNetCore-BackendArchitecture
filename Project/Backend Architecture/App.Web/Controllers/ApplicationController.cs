using Azure.Core;
using DatabaseAccess.Persistence;
using Infrastructures.Attributes;
using Infrastructures.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SharedDomain.DTO;
using SharedDomain.Models;
using System.Diagnostics;
using System.Security.Cryptography;

namespace App.Web.Controllers
{
    [AllowAnonymous]
    public class ApplicationController(IApplicationManagementService applicationManagement, IMasterDataStoreService masterDataStoreService) : Controller
    {
        private static readonly MemoryCache _applicayionSearchCache = new(new MemoryCacheOptions());
        private static readonly SemaphoreSlim _databseGate = new(60, 60);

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

        [HttpGet("/application/get")]
        public async Task<JsonResult> GetApplications(int pageIndex, string? filterContext)
        {
            try
            {
                // Normalize inputs
                int safePage = pageIndex < 1 ? 1 : pageIndex;
                string normalizedFilter = filterContext?.Trim() ?? string.Empty;

                // 1. Optional: Stop heavy 1-2 character wildcard scans before hitting RAM/DB
                if (normalizedFilter.Length > 0 && normalizedFilter.Length < 3)
                {
                    return new JsonResult(new AjaxSubmitResponseDTO<PagedResult<ApplicationModelDTO>>
                    {
                        StatusCode = StatusCodes.Status200OK,
                        Message = "Enter at least 3 characters to search.",
                        Data = new PagedResult<ApplicationModelDTO>(),
                    })
                    {
                        StatusCode = StatusCodes.Status200OK
                    };
                }

                // 2. Micro-Cache Check (RAM - 0.1ms, Zero DB Hit)
                string cacheKey = $"p:{safePage}:{normalizedFilter.ToLowerInvariant()}";
                if (_applicayionSearchCache.TryGetValue(cacheKey, out PagedResult<ApplicationModelDTO>? cachedResult) && cachedResult is not null)
                {
                    return new JsonResult(new AjaxSubmitResponseDTO<PagedResult<ApplicationModelDTO>>
                    {
                        StatusCode = StatusCodes.Status200OK,
                        Message = cachedResult.Description,
                        Data = cachedResult,
                    })
                    {
                        StatusCode = StatusCodes.Status200OK
                    };
                }

                // 3. Cache Miss -> Gatekeeper check
                if (!_databseGate.Wait(0))
                {
                    return new JsonResult(new AjaxSubmitResponseDTO<PagedResult<ApplicationModelDTO>>
                    {
                        StatusCode = StatusCodes.Status429TooManyRequests,
                        Message = "Server busy, try again.",
                        Data = new PagedResult<ApplicationModelDTO>(),
                    })
                    {
                        StatusCode = StatusCodes.Status429TooManyRequests
                    };
                }

                try
                {
                    var result = await applicationManagement.GetPagedApplicationsAsync(normalizedFilter, safePage, 25);

                    // Cache the result for 15 seconds
                    _applicayionSearchCache.Set(cacheKey, result, TimeSpan.FromSeconds(15));
                    return new JsonResult(new AjaxSubmitResponseDTO<PagedResult<ApplicationModelDTO>>
                    {
                        StatusCode = StatusCodes.Status200OK,
                        Message = result.Description,
                        Data = result,
                    })
                    {
                        StatusCode = StatusCodes.Status200OK
                    };
                }
                finally
                {
                    // CRITICAL: Always release the slot even if an exception occurs!
                    _databseGate.Release();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex, "Error occurred while fetching application.");
                return new JsonResult(new AjaxSubmitResponseDTO<PagedResult<ApplicationModelDTO>>
                {
                    StatusCode = StatusCodes.Status500InternalServerError,
                    Message = "Error occurred while fetching application.",
                    Data = new PagedResult<ApplicationModelDTO>(),
                })
                {
                    StatusCode = StatusCodes.Status500InternalServerError
                };
            }
        }

        [HttpGet("/application/edit")]
        //[HttpPost("/application/edit")]
        //[VerifyRequestVersion(jsonResponse: true)]
        //[VerificationToken(jsonResponse: true)]
        //[ValidateModel(typeof(ApplicationRegisterlDTO), jsonResponse: true)]
        public async Task<JsonResult> Update(string target, string rawversion)
        {
            bool identityValidated = applicationManagement.TryUnprotectId(target, out string realId);
            if (!identityValidated)
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    Message = "Invalid or tampered record identifier."
                })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }

            byte[] originalRowVer;
            try
            {
                originalRowVer = Convert.FromBase64String(rawversion);
                if (originalRowVer.Length != 8)
                    throw new FormatException();
            }
            catch
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    Message = "Invalid row version format."
                })
                { StatusCode = StatusCodes.Status400BadRequest };
            }

            await using var context = Request.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var record = await context.Applications.FirstOrDefaultAsync(x => x.Code == realId);
            if (record == null)
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status404NotFound,
                    Message = "Record not found."
                })
                { StatusCode = StatusCodes.Status404NotFound };
            }

            context.Entry(record).Property(x => x.Rawversion).OriginalValue = originalRowVer;
            Debug.WriteLine("Run the update process from model (ex) NIC = model.NIC etc...");

            try
            {
                record.NameWithInitials = $"Update {record.NameWithInitials} {DateTime.Now.Ticks}";
                await context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return new JsonResult(new AjaxSubmitResponseDTO
                {
                    StatusCode = StatusCodes.Status409Conflict,
                    Message = "This record was modified by another user. Please refresh the page and try again."
                })
                { StatusCode = StatusCodes.Status409Conflict };
            }

            return new JsonResult(new AjaxSubmitResponseDTO
            {
                StatusCode = StatusCodes.Status200OK,
                Message = $"Application update completed. New RowVersion: {Convert.ToBase64String(record.Rawversion)}"
            })
            {
                StatusCode = StatusCodes.Status200OK
            };
        }
    }
}
