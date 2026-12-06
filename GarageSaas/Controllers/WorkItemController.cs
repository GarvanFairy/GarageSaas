using GarageSaas.Services.Interfaces;
using GarageSaas.Services.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

using SignupAPI.Models;
using GarageSaas.Services;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace GarageSaas.Controllers
{
    [Authorize]
    public class WorkItemController : Controller
    {
        private readonly ILogger<WorkItemController> _logger;

        private readonly IWorkItemService
            _workItemService;

        private readonly ICurrentGarageUserService
            _currentGarageUserService;

        public WorkItemController(
            IWorkItemService workItemService,
            ICurrentGarageUserService currentGarageUserService,
            ILogger<WorkItemController> logger)
        {
            _workItemService =
                workItemService;

            _currentGarageUserService =
                currentGarageUserService;

            _logger =
                logger;
        }

        [HttpGet]
        public IActionResult ForVehicle(int vehicleId,
            [FromServices] GarageSaas.Services.VehicleServiceHistoryService history,
            [FromServices] SignupContext context)
        {
            var user = _currentGarageUserService.GetCurrentUser();
            var result = history.Get(vehicleId, user.GarageBusinessId);
            if (!result.Success) return NotFound();
            var validOwner = TryGetOwner(context, result.Data.Vehicle, user.GarageBusinessId, out var owner);
            ViewData["OwnerName"] = !validOwner ? "Owner information unavailable" :
                result.Data.Vehicle.GarageOwned == true ? "Garage owned" :
                owner == null ? "No customer assigned" :
                string.Join(" ", new[] { owner.GarageCustomerForename, owner.GarageCustomerSurname }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));
            return View(result.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Save(int vehicleId, int? customerId, int id, string repairInstructions,
            [FromServices] SignupContext context)
        {
            var user = _currentGarageUserService.GetCurrentUser();
            if (string.IsNullOrWhiteSpace(repairInstructions))
            {
                TempData["Error"] = "Enter work performed or required.";
                return RedirectToAction(nameof(ForVehicle), new { vehicleId });
            }
            var item = new WorkItem { Id = id, VehicleId = vehicleId, CustomerId = customerId,
                RepairInstructions = repairInstructions.Trim() };
            if (id == 0)
            {
                var vehicle = context.CustomerVehicle.AsNoTracking()
                    .SingleOrDefault(x => x.Id == vehicleId && x.GarageBusinessId == user.GarageBusinessId);
                if (vehicle == null) return NotFound();
                if (!TryGetOwner(context, vehicle, user.GarageBusinessId, out var owner))
                {
                    TempData["Error"] = OwnershipIntegrity.Invalid;
                    return RedirectToAction(nameof(ForVehicle), new { vehicleId });
                }
                // A submitted customer ID is never authoritative on this vehicle-specific screen.
                item.CustomerId = owner?.Id;
            }
            if (id > 0)
            {
                var stored = _workItemService.GetWorkItem(id, user.GarageBusinessId);
                if (!stored.Success || stored.Data.VehicleId != vehicleId) return NotFound();
                item.CustomerId = stored.Data.CustomerId;
            }
            var result = _workItemService.AddOrUpdateWorkItem(item, user.GarageBusinessId, user.EmailAddress ?? User.Identity?.Name ?? string.Empty);
            TempData[result.Success ? "Success" : "Error"] = result.Success ? "Work item saved." : result.ErrorMessage;
            return RedirectToAction(nameof(ForVehicle), new { vehicleId });
        }

        private static bool TryGetOwner(SignupContext context, CustomerVehicle vehicle, int garageId,
            out GarageBusinessCustomer owner)
        {
            owner = null;
            if (!OwnershipIntegrity.Valid(context, vehicle, garageId, out var links)) return false;
            if (links.Count == 1)
                owner = context.GarageBusinessCustomer.AsNoTracking()
                    .SingleOrDefault(x => x.Id == links[0].GarageBusinessCustomerId && x.GarageBusinessId == garageId);
            return true;
        }

        [HttpGet]
        public IActionResult Get(int workItemId)
        {
            var currentUser =
                _currentGarageUserService
                    .GetCurrentUser();

            var result =
                _workItemService.GetWorkItem(
                    workItemId,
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

        [HttpGet]
        public IActionResult GetByVehicle(int vehicleId)
        {
            var currentUser =
                _currentGarageUserService
                    .GetCurrentUser();

            var result =
                _workItemService
                    .GetWorkItemsForVehicle(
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

        [HttpPost]
        public IActionResult AddWorkItem(
            [FromBody] WorkItem workItem)
        {
            if (workItem == null)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message = "Work item is required."
                });
            }

            var currentUser =
                _currentGarageUserService
                    .GetCurrentUser();

            var isNewWorkItem =
                workItem.Id == 0;

            var result =
                _workItemService
                    .AddOrUpdateWorkItem(
                        workItem,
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
                    isNewWorkItem
                        ? "WorkItem added successfully"
                        : "WorkItem updated successfully",

                data = result.Data
            });
        }

        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> SearchAvailableWorkItems(string term, int? vehicleId,
            System.Threading.CancellationToken cancellationToken)
        {
            var user = _currentGarageUserService.GetCurrentUser();
            var items = await _workItemService.SearchAvailableWorkItemsAsync(term, user.GarageBusinessId, vehicleId, cancellationToken);
            return Json(new { status = "Success", data = items });
        }

        [HttpGet]
        public IActionResult GetAvailableForQuote(
            int? workQuoteId)
        {
            var currentUser =
                _currentGarageUserService
                    .GetCurrentUser();

            var result =
                _workItemService
                    .GetAvailableWorkItemsForQuote(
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
        public IActionResult SaveForQuote(
            [FromBody] CreateWorkItemRequest request)
        {
            if (request == null)
            {
                return BadRequest(new
                {
                    status = "Error",
                    message =
                        "Work item request is required."
                });
            }

            var currentUser =
                _currentGarageUserService
                    .GetCurrentUser();

            var result =
                _workItemService
                    .AddOrUpdateWorkItemForQuote(
                        request,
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

                data = new
                {
                    id = result.Data.Id,

                    repairInstructions =
                        result.Data.RepairInstructions
                }
            });
        }
    }
}
