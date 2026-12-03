using ResearchFi.FundingDecision;
using FundingDecisionModel = ResearchFi.FundingDecision.FundingDecision;
using FundingOrganization = ResearchFi.FundingDecision.Organization;

namespace ResearchFi.Query;

/// <summary>
/// Query parameters for searching funding decisions.
/// </summary>
/// <see cref="FundingDecisionModel"/>
public class GetFundingDecisionQueryParameters
{
    /// <summary>
    /// One of the fields nameFi, nameSV, nameEn contains the full text.
    /// </summary>
    /// <see cref="FundingDecisionModel.NameFi"/>
    /// <see cref="FundingDecisionModel.NameSv"/>
    /// <see cref="FundingDecisionModel.NameEn"/>
    public string? Name { get; set; }

    /// <summary>
    /// One of the fields DescriptionFi, DescriptionSV, DescriptionEn contains the full text.
    /// </summary>
    /// <see cref="FundingDecisionModel.DescriptionFi"/>
    /// <see cref="FundingDecisionModel.DescriptionSv"/>
    /// <see cref="FundingDecisionModel.DescriptionEn"/>
    public string? Description { get; set; }

    /// <summary>
    /// One of the field Funder subfields nameFi, nameSV, nameEn contains the full text.
    /// </summary>
    /// <see cref="FundingDecisionModel.Funder"/>
    /// <see cref="Funder.NameFi"/>
    /// <see cref="Funder.NameSv"/>
    /// <see cref="Funder.NameEn"/>
    public string? FunderName { get; set; }

    /// <summary>
    /// The Funder field's subfield funder:Ids:Content is exactly equal to the text.
    /// </summary>
    /// <see cref="FundingDecisionModel.Funder"/>
    /// <see cref="Funder.Pids"/>
    /// <see cref="PersistentIdentifier.Content"/>
    public string? FunderId { get; set; }

    /// <summary>
    /// The field funderProjectNumber is exactly equal to the text. 
    /// </summary>
    /// <see cref="FundingDecisionModel.FunderProjectNumber"/>
    public string? FunderProjectNumber { get; set; }

    /// <summary>
    /// The field fundingStartYear must be equal or greater than the text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingStartDate"/>
    public int? FundingStartYearFrom { get; set; }

    /// <summary>
    /// One of the fields in the OrganizationConsortia subfields NameFi, NameSV or NameEn contains the full text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingReceivers"/>
    /// <see cref="FundingReceiver.Organization"/>
    /// <see cref="FundingOrganization.NameFi"/>
    /// <see cref="FundingOrganization.NameSv"/>
    /// <see cref="FundingOrganization.NameEn"/>
    public string? FundedOrganization { get; set; }

    /// <summary>
    /// The field OrganizationConsortia subfield Ids contains text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingReceivers"/>
    /// <see cref="FundingReceiver.Organization"/>
    /// <see cref="FundingOrganization.Pids"/>
    /// <see cref="PersistentIdentifier.Content"/>
    public string? FundedOrganizationId { get; set; }

    /// <summary>
    /// The field fundingGroupPersonFirstName is exactly equal to the text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingReceivers"/>
    /// <see cref="FundingReceiver.Person"/>
    /// <see cref="Person.FirstNames"/>
    public string? FundedPersonFirstName { get; set; }

    /// <summary>
    /// The field fundingGroupPersonLastName is exactly equal to the text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingReceivers"/>
    /// <see cref="FundingReceiver.Person"/>
    /// <see cref="Person.LastName"/>
    public string? FundedPersonLastName { get; set; }

    /// <summary>
    /// The field fundingGroupPersonOrcid is exactly equal to the text.
    /// </summary>
    /// <see cref="FundingDecisionModel.FundingReceivers"/>
    /// <see cref="FundingReceiver.Person"/>
    /// <see cref="Person.OrcId"/>
    public string? FundedPersonOrcid { get; set; }

    /// <summary>
    /// The field typeOfFunding is exactly equal to the text.
    ///
    /// Code: https://uri.suomi.fi/codelist/research/rahoitusmuoto
    /// </summary>
    /// <see cref="FundingDecisionModel.TypeOfFunding"/>
    public string? TypeOfFunding { get; set; }
}