using GarageSaas.Services;
using GarageSaas.Services.Interfaces;
using GarageSaas.Services.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SignupAPI.Models;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace GarageSaas.Controllers
{
    [Authorize]
    public class WorkQuoteController : Controller
    {
        private readonly ILogger<WorkQuoteController> _logger;
        private readonly IWorkQuoteService _workQuoteService;
        private readonly ICurrentGarageUserService _currentGarageUserService;
        private readonly IDataProtector _vehicleContextProtector;

        public WorkQuoteController(IWorkQuoteService workQuoteService, ICurrentGarageUserService currentGarageUserService, ILogger<WorkQuoteController> logger,
            IDataProtectionProvider protection = null)
        {
            _vehicleContextProtector = protection?.CreateProtector("GarageSaas.WorkQuote.VehicleContext.v1");
            _workQuoteService =
                workQuoteService;

            _currentGarageUserService =
                currentGarageUserService;

            _logger = logger;
        }

        public IActionResult Index()
        {
            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService.GetWorkQuotes(
                    currentUser.GarageBusinessId);

            if (!result.Success)
            {
                TempData["Error"] =
                    result.ErrorMessage;

                return View(
                    new List<CombinedWorkQuoteWorkitem>());
            }

            return View(result.Data);
        }

        [HttpGet]
        public IActionResult AddEdit(int? id, int? vehicleId, [FromServices] SignupContext context)
        {
            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var garageBusinessId =
                currentUser.GarageBusinessId;

            ViewData["WorkQuoteId"] =
                id ?? 0;

            // Existing quotes retain their stored relationships; the URL cannot retarget them.
            if (id.GetValueOrDefault() == 0 && vehicleId.HasValue)
            {
                var vehicleContext = GetVehicleQuoteContext(context, vehicleId.Value, garageBusinessId);
                if (vehicleContext == null) return NotFound();
                vehicleContext.Token = _vehicleContextProtector.Protect(ContextStamp(currentUser, vehicleContext.VehicleId, vehicleContext.CustomerId));
                ViewData["VehicleContext"] = vehicleContext;
                return View();
            }

            ViewData["Customers"] =
                _workQuoteService
                    .GetCustomerDropdownItems(
                        garageBusinessId);

            ViewData["Vehicles"] =
                _workQuoteService
                    .GetVehicleDropdownItems(
                        garageBusinessId);

            return View();
        }

        private static VehicleQuoteContext GetVehicleQuoteContext(SignupContext context, int vehicleId, int garageId)
        {
            var vehicle = context.CustomerVehicle.AsNoTracking().Include(x => x.VehicleMake).Include(x => x.VehicleModel)
                .SingleOrDefault(x => x.Id == vehicleId && x.GarageBusinessId == garageId);
            if (vehicle == null || !OwnershipIntegrity.Valid(context, vehicle, garageId, out var links)) return null;
            var ownerId = links.SingleOrDefault()?.GarageBusinessCustomerId;
            var customer = ownerId.HasValue ? context.GarageBusinessCustomer.AsNoTracking()
                .SingleOrDefault(x => x.Id == ownerId && x.GarageBusinessId == garageId) : null;
            return new VehicleQuoteContext
            {
                VehicleId = vehicle.Id, CustomerId = customer?.Id,
                Registration = vehicle.VehicleRegistration,
                MakeAndModel = string.Join(" ", new[] { vehicle.VehicleMake?.Make, vehicle.VehicleModel?.Model }.Where(x => !string.IsNullOrWhiteSpace(x))),
                CustomerName = customer == null ? (vehicle.GarageOwned == true ? "Garage owned" : "No customer assigned") :
                    string.Join(" ", new[] { customer.GarageCustomerForename, customer.GarageCustomerSurname }.Where(x => !string.IsNullOrWhiteSpace(x))),
                VehicleDescription = string.Join(" — ", new[] { vehicle.VehicleRegistration, vehicle.VehicleMake?.Make, vehicle.VehicleModel?.Model }
                    .Where(x => !string.IsNullOrWhiteSpace(x)))
            };
        }

        private static string ContextStamp(CurrentGarageUserModel user, int vehicleId, int? customerId)
            => $"{user.GarageBusinessId}:{user.UserId}:{vehicleId}:{customerId}";

        private bool MatchesContext(string token, CurrentGarageUserModel user, int vehicleId, int customerId)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 4096 || _vehicleContextProtector == null) return false;
            try { return _vehicleContextProtector.Unprotect(token) == ContextStamp(user, vehicleId, customerId); }
            catch (CryptographicException) { return false; }
            catch (System.FormatException) { return false; }
        }

        [HttpGet]
        public IActionResult GetByVehicle(
            int vehicleId)
        {
            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService
                    .GetWorkQuotesForVehicle(
                        vehicleId,
                        currentUser.GarageBusinessId);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",
                data = result.Data
            });
        }

        [HttpGet]
        public IActionResult Get(int workQuoteId)
        {
            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService.GetWorkQuote(
                    workQuoteId,
                    currentUser.GarageBusinessId);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",
                data = result.Data
            });
        }

        [HttpPost]
        public IActionResult AddWorkQuote(
            [FromBody] CombinedWorkQuoteWorkitem model, [FromServices] SignupContext context,
            [FromQuery] int? sourceVehicleId = null,
            [FromHeader(Name = "X-Vehicle-Quote-Context")] string vehicleContextToken = null)
        {
            if (model == null)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message = "Work quote is required."
                });
            }

            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            if (sourceVehicleId.HasValue || !string.IsNullOrEmpty(vehicleContextToken))
            {
                if (!sourceVehicleId.HasValue || !MatchesContext(vehicleContextToken, currentUser, sourceVehicleId.Value, model.CustomerId))
                    return Json(new { status = "Error", message = "Invalid vehicle quote context. Reopen Create quote from the vehicle." });
                var vehicleContext = GetVehicleQuoteContext(context, sourceVehicleId.Value, currentUser.GarageBusinessId);
                if (model.WorkQuoteId != 0 || vehicleContext?.CustomerId == null ||
                    model.VehicleId != vehicleContext.VehicleId || model.CustomerId != vehicleContext.CustomerId)
                    return Json(new { status = "Error", message = "The vehicle/customer relationship is no longer valid. Reopen Create quote from the vehicle." });
                model.VehicleId = vehicleContext.VehicleId;
                model.CustomerId = vehicleContext.CustomerId.Value;
            }

            var result =
                _workQuoteService
                    .AddOrUpdateWorkQuote(
                        model,
                        currentUser.GarageBusinessId,
                        currentUser.EmailAddress ??
                            User.Identity?.Name ??
                            string.Empty);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",

                message =
                    model.WorkQuoteId == 0
                        ? "Work quote created successfully"
                        : "Work quote updated successfully",

                data = result.Data
            });
        }

        [HttpGet]
        public IActionResult GetByWorkItem(
            int workItemId)
        {
            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService
                    .GetWorkQuotesForWorkItem(
                        workItemId,
                        currentUser.GarageBusinessId);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(result.Data);
        }

        [HttpPost]
        public IActionResult AddWorkQuote3(
            [FromBody] CombinedWorkQuoteWorkitem model)
        {
            if (model == null)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message = "Work quote is required."
                });
            }

            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService
                    .AddOrUpdateWorkQuote(
                        model,
                        currentUser.GarageBusinessId,
                        currentUser.EmailAddress ??
                            User.Identity?.Name ??
                            string.Empty);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",

                message =
                    model.WorkQuoteId == 0
                        ? "WorkQuote added successfully"
                        : "WorkQuote updated successfully",

                data = result.Data
            });
        }

        [HttpGet]
        public IActionResult GetVehiclesForCustomer(
            int garageCustomerId)
        {
            if (garageCustomerId <= 0)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message =
                        "A valid customer is required."
                });
            }

            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService
                    .GetVehiclesForGarageCustomer(
                        garageCustomerId,
                        currentUser.GarageBusinessId);

            if (!result.Success)
            {
                return NotFound(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",
                data = result.Data
            });
        }



        [HttpDelete]
        public IActionResult Delete(
            int workQuoteId)
        {
            if (workQuoteId <= 0)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message =
                        "A valid work quote is required."
                });
            }

            var currentUser =
                _currentGarageUserService.GetCurrentUser();

            var result =
                _workQuoteService
                    .DeleteWorkQuote(
                        workQuoteId,
                        currentUser.GarageBusinessId);

            if (!result.Success)
            {
                return Json(new
                {
                    status = "Error",
                    message = result.ErrorMessage
                });
            }

            return Json(new
            {
                status = "Success",
                message =
                    "WorkQuote deleted successfully"
            });
        }
    }
}
