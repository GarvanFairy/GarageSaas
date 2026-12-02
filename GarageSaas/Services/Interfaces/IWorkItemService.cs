using System.Collections.Generic;
using GarageSaas.Services.Models;
using SignupAPI.Models;

namespace GarageSaas.Services.Interfaces
{
    public interface IWorkItemService
    {
        ServiceResult<WorkItem> GetWorkItem(int workItemId, int garageBusinessId);
        ServiceResult<List<WorkItem>> GetWorkItemsForVehicle(int vehicleId, int garageBusinessId);
        ServiceResult<WorkItem> AddOrUpdateWorkItem(WorkItem workItem, int garageBusinessId, string userName);
        ServiceResult<List<WorkItem>> GetAvailableWorkItemsForQuote(int garageBusinessId);
        System.Threading.Tasks.Task<List<WorkItemSearchResult>> SearchAvailableWorkItemsAsync(string term, int garageBusinessId, int? vehicleId, System.Threading.CancellationToken cancellationToken);
        ServiceResult<WorkItem> AddOrUpdateWorkItemForQuote(CreateWorkItemRequest request, int garageBusinessId, string userName);
    }
}
