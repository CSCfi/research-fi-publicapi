namespace CSC.PublicApi.Service.Models.ResearchDataset;

public class ContributorHelper
{
    public int FactContribution_FactOrganizationGeneral_DimOrganizationId { get; set; }
    public int FactContribution_FactOrganizationGeneral_DimIdentifierlessOrganizationId { get; set; }
    public Organization? Organization_From_FactContribution_FactOrganizationGeneral_DimOrganization { get; set; }
    public Organization? Organization_From_FactContribution_FactOrganizationGeneral_DimIdentifierlessOrganization { get; set; }
    public int FactContribution_FactOrganizationGeneral_ParentOrgGeneral_DimOrganizationId { get; set; }
    public Organization? Organization_From_FactContribution_FactOrganizationGeneral_ParentOrgGeneral_DimOrganization { get; set; }
    public Person? Person { get; set; }
    public ReferenceData? Role { get; set; }
}