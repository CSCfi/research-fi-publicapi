using AutoMapper;
using AutoMapper.QueryableExtensions;
using CSC.PublicApi.DatabaseContext;
using CSC.PublicApi.Service.Models.Organization;
using Microsoft.EntityFrameworkCore;

namespace CSC.PublicApi.Repositories;

public class OrganizationCacheRepository : IOrganizationCacheRepository
{
    private readonly ApiDbContext _context;
    private readonly IMapper _mapper;

    public OrganizationCacheRepository(ApiDbContext context, IMapper mapper)
    {
        _context = context;
        _mapper = mapper;
    }

    public Task<List<Organization>> GetAllAsync()
    {
        return _context.DimOrganizations
            .Where(organization => organization.Id != -1)
            .ProjectTo<Organization>(_mapper.ConfigurationProvider)
            .ToListAsync();
    }
}
