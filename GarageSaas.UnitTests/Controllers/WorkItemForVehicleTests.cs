using GarageSaas.Controllers;
using GarageSaas.Services;
using GarageSaas.Services.Interfaces;
using GarageSaas.Services.Models;
using GarageSaas.UnitTests.TestHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SignupAPI.Models;

namespace GarageSaas.UnitTests.Controllers;

[TestClass]
public class WorkItemForVehicleTests
{
    private static WorkItemController Controller(SignupContext db)
    {
        var user = new Mock<ICurrentGarageUserService>();
        user.Setup(x => x.GetCurrentUser()).Returns(new CurrentGarageUserModel { GarageBusinessId = 5, EmailAddress = "staff" });
        var controller = new WorkItemController(new WorkItemService(db), user.Object, NullLogger<WorkItemController>.Instance);
        controller.TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>());
        return controller;
    }

    [DataTestMethod]
    [DataRow(100, "Alice Owner")]
    [DataRow(200, "Bob Owner")]
    [DataRow(300, "No customer assigned")]
    [DataRow(400, "Garage owned")]
    public void VehicleDisplaysItsStoredOwner(int vehicleId, string expected)
    {
        using var db = DbContextFactory.Create();
        Seed(db);
        var invoices = new Mock<IVehicleInvoiceService>();
        invoices.Setup(x => x.GetInvoicesByGarageBusinessId(5))
            .Returns(ServiceResult<List<VehicleInvoiceListItem>>.Ok(new()));
        var controller = Controller(db);
        var result = controller.ForVehicle(vehicleId,
            new VehicleServiceHistoryService(db, new WorkItemService(db), invoices.Object), db) as ViewResult;
        Assert.IsNotNull(result);
        Assert.AreEqual("A" + vehicleId, ((VehicleServiceHistoryModel)result.Model!).Vehicle.VehicleRegistration);
        Assert.AreEqual(expected, controller.ViewData["OwnerName"]);
    }

    [DataTestMethod]
    [DataRow(100, 20, 10)]
    [DataRow(100, 90, 10)]
    [DataRow(200, 10, 20)]
    [DataRow(300, 10, null)]
    [DataRow(400, 10, null)]
    public void CreateIgnoresSubmittedCustomerAndDoesNotChangeOwnership(int vehicleId, int forgedCustomer, int? expected)
    {
        using var db = DbContextFactory.Create(); Seed(db);
        var before = db.CustomerOwnedVehicles.OrderBy(x => x.Id).Select(x => x.GarageBusinessCustomerId).ToArray();
        Controller(db).Save(vehicleId, forgedCustomer, 0, "New work", db);
        Assert.AreEqual(expected, db.WorkItem.Single().CustomerId);
        CollectionAssert.AreEqual(before, db.CustomerOwnedVehicles.OrderBy(x => x.Id).Select(x => x.GarageBusinessCustomerId).ToArray());
    }

    [TestMethod]
    public void ForeignVehicleAndInvalidOwnerCannotCreateWork()
    {
        using var db = DbContextFactory.Create(); Seed(db);
        Assert.IsInstanceOfType(Controller(db).Save(900, 10, 0, "Work", db), typeof(NotFoundResult));
        db.CustomerOwnedVehicles.Single(x => x.VehicleId == 100).GarageBusinessCustomerId = 90;
        db.SaveChanges();
        Controller(db).Save(100, 10, 0, "Work", db);
        Assert.AreEqual(0, db.WorkItem.Count());
    }

    [TestMethod]
    public void DescriptionEditPreservesHistoricalCustomer()
    {
        using var db = DbContextFactory.Create(); Seed(db);
        db.WorkItem.Add(new WorkItem { Id = 1, VehicleId = 100, CustomerId = 20, GarageBusinessCustomerId = 5, RepairInstructions = "Old" });
        db.SaveChanges();
        Controller(db).Save(100, 90, 1, "Updated", db);
        Assert.AreEqual(20, db.WorkItem.Single().CustomerId);
        Assert.AreEqual("Updated", db.WorkItem.Single().RepairInstructions);
    }

    private static void Seed(SignupContext db)
    {
        GarageSaas.Tests.Services.WorkItemServiceTests.SeedRelationships(db);
        db.GarageBusinessCustomer.Single(x => x.Id == 10).GarageCustomerForename = "Alice";
        db.GarageBusinessCustomer.Single(x => x.Id == 10).GarageCustomerSurname = "Owner";
        db.GarageBusinessCustomer.Single(x => x.Id == 20).GarageCustomerForename = "Bob";
        db.GarageBusinessCustomer.Single(x => x.Id == 20).GarageCustomerSurname = "Owner";
        db.CustomerVehicle.Single(x => x.Id == 200).GarageOwned = false;
        db.CustomerOwnedVehicles.Add(new CustomerOwnedVehicles { VehicleId = 200, GarageBusinessCustomerId = 20, GarageBusinessId = 5 });
        db.CustomerVehicle.AddRange(new CustomerVehicle { Id = 300, GarageBusinessId = 5, GarageOwned = false, VehicleRegistration = "A300" },
            new CustomerVehicle { Id = 400, GarageBusinessId = 5, GarageOwned = true, VehicleRegistration = "A400" });
        db.SaveChanges();
    }
}
