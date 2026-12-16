using CSC.PublicApi.Service.Models.Organization;

namespace CSC.PublicApi.Repositories;

public interface IOrganizationCacheRepository
{
    Task<List<Organization>> GetAllAsync();
}
