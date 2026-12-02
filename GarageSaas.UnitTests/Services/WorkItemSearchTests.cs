using GarageSaas.Services;
using GarageSaas.UnitTests.TestHelpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SignupAPI.Models;

namespace GarageSaas.UnitTests.Services;

[TestClass]
public class WorkItemSearchTests
{
    [TestMethod]
    public async Task SearchScopesRelationshipsAndLimitsResults()
    {
        using var db = DbContextFactory.Create();
        GarageSaas.Tests.Services.WorkItemServiceTests.SeedRelationships(db);
        for (var id = 1; id <= 25; id++)
            db.WorkItem.Add(new WorkItem { Id = id, GarageBusinessCustomerId = 5, VehicleId = 100, CustomerId = 10, RepairInstructions = "BRAKE inspection " + new string('x', 300) });
        db.WorkItem.AddRange(
            new WorkItem { Id = 90, GarageBusinessCustomerId = 99, VehicleId = 900, CustomerId = 90, RepairInstructions = "Brake private" },
            new WorkItem { Id = 91, GarageBusinessCustomerId = 5, VehicleId = 900, RepairInstructions = "Brake foreign vehicle" },
            new WorkItem { Id = 92, GarageBusinessCustomerId = 5, VehicleId = 100, CustomerId = 90, RepairInstructions = "Brake foreign customer" },
            new WorkItem { Id = 93, GarageBusinessCustomerId = 5, VehicleId = 200, RepairInstructions = "Brake garage work" });
        db.SaveChanges();
        var service = new WorkItemService(db);
        var results = await service.SearchAvailableWorkItemsAsync("brake", 5, 100, default);
        Assert.AreEqual(15, results.Count);
        Assert.IsTrue(results.All(x => x.Id <= 25 && x.RepairInstructions.Length == 240));
        var all = await service.SearchAvailableWorkItemsAsync("brake", 5, null, default);
        Assert.IsTrue(all.Any(x => x.Id == 93));
        Assert.IsFalse(all.Any(x => x.Id >= 90 && x.Id <= 92));
        var number = await service.SearchAvailableWorkItemsAsync("#12", 5, null, default);
        Assert.AreEqual(12, number.Single().Id);
        Assert.AreEqual(0, (await service.SearchAvailableWorkItemsAsync("brake", 99, 100, default)).Count);
    }

    [DataTestMethod]
    [DataRow(null)] [DataRow("")] [DataRow(" ")] [DataRow("b")]
    public async Task ShortSearchDoesNotAccessDatabase(string term)
    {
        using var db = DbContextFactory.Create();
        var service = new WorkItemService(db);
        db.Dispose(); // A query would throw, proving the guard runs before database access.
        Assert.AreEqual(0, (await service.SearchAvailableWorkItemsAsync(term, 5, null, default)).Count);
    }
}
