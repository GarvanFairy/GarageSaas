using GarageSaas.Controllers;
using GarageSaas.Services.Interfaces;
using GarageSaas.Services.Models;
using GarageSaas.UnitTests.TestHelpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SignupAPI.Models;
using Microsoft.AspNetCore.DataProtection;
using GarageSaas.Services;

namespace GarageSaas.UnitTests.Controllers;

[TestClass]
public class VehicleQuoteContextTests
{
    private static readonly IDataProtectionProvider Protection = new EphemeralDataProtectionProvider();
    private static WorkQuoteController Controller(Mock<IWorkQuoteService> quotes, int userId = 1, int garageId = 5)
    {
        var user = new Mock<ICurrentGarageUserService>();
        user.Setup(x => x.GetCurrentUser()).Returns(new CurrentGarageUserModel { UserId = userId, GarageBusinessId = garageId, EmailAddress = "staff" });
        return new WorkQuoteController(quotes.Object, user.Object, NullLogger<WorkQuoteController>.Instance, Protection);
    }

    private static SignupContext Database()
    {
        var db = DbContextFactory.Create();
        GarageSaas.Tests.Services.WorkItemServiceTests.SeedRelationships(db);
        db.GarageBusinessCustomer.Single(x => x.Id == 10).GarageCustomerForename = "Alice";
        db.GarageBusinessCustomer.Single(x => x.Id == 20).GarageCustomerForename = "Bob";
        db.CustomerVehicle.Single(x => x.Id == 200).GarageOwned = false;
        db.CustomerOwnedVehicles.Add(new CustomerOwnedVehicles { VehicleId = 200, GarageBusinessCustomerId = 20, GarageBusinessId = 5 });
        db.VehicleMake.Add(new VehicleMake { Id = 1, Make = "Ford" });
        db.VehicleModel.Add(new VehicleModel { Id = 1, Model = "Focus" });
        db.CustomerVehicle.Single(x => x.Id == 100).VehicleMakeId = 1;
        db.CustomerVehicle.Single(x => x.Id == 100).VehicleModelId = 1;
        db.CustomerVehicle.AddRange(new CustomerVehicle { Id = 300, GarageBusinessId = 5, GarageOwned = false, VehicleRegistration = "Unassigned" },
            new CustomerVehicle { Id = 400, GarageBusinessId = 5, GarageOwned = true, VehicleRegistration = "Garage owned" });
        db.SaveChanges();
        return db;
    }

    [DataTestMethod]
    [DataRow(100, 10, "Alice", "A100 — Ford — Focus")]
    [DataRow(200, 20, "Bob", "A200")]
    public void FromVehicleLoadsItsOwnCustomerAndDescription(int vehicleId, int customerId, string name, string description)
    {
        using var db = Database(); var quotes = new Mock<IWorkQuoteService>(MockBehavior.Strict);
        var controller = Controller(quotes);
        Assert.IsInstanceOfType(controller.AddEdit(null, vehicleId, db), typeof(ViewResult));
        var context = (VehicleQuoteContext)controller.ViewData["VehicleContext"]!;
        Assert.AreEqual(customerId, context.CustomerId); Assert.AreEqual(name, context.CustomerName);
        Assert.AreEqual(vehicleId, context.VehicleId); Assert.AreEqual(description, context.VehicleDescription);
        quotes.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(900)] [DataRow(999)] [DataRow(0)]
    public void ForeignOrMissingVehiclesAreNotExposed(int vehicleId)
    {
        using var db = Database();
        Assert.IsInstanceOfType(Controller(new()).AddEdit(null, vehicleId, db), typeof(NotFoundResult));
    }

    [DataTestMethod]
    [DataRow(300)] [DataRow(400)]
    public void UnassignedVehiclesDoNotDefaultToAnUnrelatedCustomer(int vehicleId)
    {
        using var db = Database(); var controller = Controller(new());
        controller.AddEdit(null, vehicleId, db);
        Assert.IsNull(((VehicleQuoteContext)controller.ViewData["VehicleContext"]!).CustomerId);
    }

    [DataTestMethod]
    [DataRow("customer")] [DataRow("vehicle")] [DataRow("foreign-source")]
    [DataRow("stale-owner")] [DataRow("unassigned")] [DataRow("existing-quote")]
    [DataRow("missing-token")] [DataRow("forged-token")] [DataRow("consistent-retarget")]
    [DataRow("other-user")] [DataRow("other-garage")]
    public void InvalidContextNeverReachesQuoteSave(string mutation)
    {
        using var db = Database(); var quotes = new Mock<IWorkQuoteService>(MockBehavior.Strict);
        var input = new CombinedWorkQuoteWorkitem { CustomerId = 10, VehicleId = 100, WorkItemIds = new() { 1 } };
        var controller = Controller(quotes);
        controller.AddEdit(null, 100, db);
        var token = ((VehicleQuoteContext)controller.ViewData["VehicleContext"]!).Token;
        var source = 100;
        if (mutation == "customer") input.CustomerId = 20;
        if (mutation == "vehicle") input.VehicleId = 200;
        if (mutation == "foreign-source") source = 900;
        if (mutation == "unassigned") source = input.VehicleId = 300;
        if (mutation == "existing-quote") input.WorkQuoteId = 42;
        if (mutation == "missing-token") token = null;
        if (mutation == "forged-token") token = "invalid-protected-context";
        if (mutation == "consistent-retarget") { source = input.VehicleId = 200; input.CustomerId = 20; }
        if (mutation == "other-user") controller = Controller(quotes, userId: 2);
        if (mutation == "other-garage") controller = Controller(quotes, garageId: 99);
        if (mutation == "stale-owner") { db.CustomerOwnedVehicles.Single(x => x.VehicleId == 100).GarageBusinessCustomerId = 20; db.SaveChanges(); }
        var result = controller.AddWorkQuote(input, db, source, token) as JsonResult;
        Assert.IsNotNull(result);
        Assert.AreEqual("Error", result!.Value!.GetType().GetProperty("status")!.GetValue(result.Value));
        quotes.VerifyNoOtherCalls(); Assert.AreEqual(0, db.WorkQuote.Count());
    }

    [TestMethod]
    public void ContextSaveUsesExistingQuoteOperationWithoutChangingOwnership()
    {
        using var db = Database(); var quotes = new Mock<IWorkQuoteService>();
        var input = new CombinedWorkQuoteWorkitem { CustomerId = 10, VehicleId = 100, WorkItemIds = new() { 7, 8 } };
        quotes.Setup(x => x.AddOrUpdateWorkQuote(input, 5, "staff")).Returns(ServiceResult<CombinedWorkQuoteWorkitem>.Ok(input));
        var controller = Controller(quotes);
        controller.AddEdit(null, 100, db);
        var token = ((VehicleQuoteContext)controller.ViewData["VehicleContext"]!).Token;
        controller.AddWorkQuote(input, db, 100, token);
        quotes.Verify(x => x.AddOrUpdateWorkQuote(input, 5, "staff"), Times.Once);
        CollectionAssert.AreEqual(new[] { 7, 8 }, input.WorkItemIds.ToArray());
        Assert.AreEqual(10, db.CustomerOwnedVehicles.Single(x => x.VehicleId == 100).GarageBusinessCustomerId);
    }

    [TestMethod]
    public void ContextCreationPersistsQuoteAndItems()
    {
        using var db = Database();
        db.WorkItem.Add(new WorkItem { Id = 7, VehicleId = 100, CustomerId = 10,
            GarageBusinessCustomerId = 5, RepairInstructions = "Service" });
        db.SaveChanges();
        var quotes = new Mock<IWorkQuoteService>();
        quotes.Setup(x => x.AddOrUpdateWorkQuote(It.IsAny<CombinedWorkQuoteWorkitem>(), 5, "staff"))
            .Returns((CombinedWorkQuoteWorkitem input, int garage, string actor) => new WorkQuoteService(db).AddOrUpdateWorkQuote(input, garage, actor));
        var controller = Controller(quotes);
        controller.AddEdit(null, 100, db);
        var token = ((VehicleQuoteContext)controller.ViewData["VehicleContext"]!).Token;
        var model = new CombinedWorkQuoteWorkitem { CustomerId = 10, VehicleId = 100,
            WorkQuoteDate = new DateTime(2026, 1, 1), Labour = 100, WorkItemIds = new() { 7 } };
        var result = (JsonResult)controller.AddWorkQuote(model, db, 100, token);
        Assert.AreEqual("Success", result.Value!.GetType().GetProperty("status")!.GetValue(result.Value));
        var quote = db.WorkQuote.Single();
        Assert.AreEqual(10, quote.CustomerId); Assert.AreEqual(100, quote.VehicleId);
        Assert.AreEqual(7, db.WorkQuoteWorkItem.Single().WorkItemId);
        Assert.AreEqual(10, db.CustomerOwnedVehicles.Single(x => x.VehicleId == 100).GarageBusinessCustomerId);
    }

    [TestMethod]
    public void ExistingQuoteIgnoresIncomingVehicleContextAndGenericCreateKeepsSelectors()
    {
        using var db = Database();
        foreach (var id in new int?[] { null, 42 })
        {
            var quotes = new Mock<IWorkQuoteService>(); var controller = Controller(quotes);
            Assert.IsInstanceOfType(controller.AddEdit(id, id.HasValue ? 900 : null, db), typeof(ViewResult));
            Assert.IsNull(controller.ViewData["VehicleContext"]);
            quotes.Verify(x => x.GetCustomerDropdownItems(5), Times.Once);
            quotes.Verify(x => x.GetVehicleDropdownItems(5), Times.Once);
        }
    }
}
