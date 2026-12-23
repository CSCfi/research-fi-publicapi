using AutoMapper;
using CSC.PublicApi.DatabaseContext.Entities;
using CSC.PublicApi.Service.Models;
using CSC.PublicApi.Service.Models.ResearchDataset;
using Organization = CSC.PublicApi.Service.Models.ResearchDataset.Organization;

namespace CSC.PublicApi.Repositories.Maps;

public class ResearchDatasetProfile : Profile
{
    private const string DataSetTypeVersion = "version";
    private const string DescriptiveItemType_Name = "name";
    private const string DescriptiveItemType_Description = "description";

    public ResearchDatasetProfile()
    {
        AllowNullCollections = true;
        AllowNullDestinationValues = true;
        
        CreateProjection<DimResearchDataset, ResearchDataset>()
            .ForMember(dst => dst.ExportSortId, opt => opt.MapFrom(src => (long)src.Id))
            .ForMember(dst => dst.DatabaseId, opt => opt.MapFrom(src => src.Id))
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "fi")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "sv")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "en")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.DescriptionFi, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Description && di.DescriptiveItemLanguage == "fi")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.DescriptionSv, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Description && di.DescriptiveItemLanguage == "sv")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.DescriptionEn, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Description && di.DescriptiveItemLanguage == "en")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.Created, opt => opt.MapFrom(src => src.DatasetCreated))
            .ForMember(dst => dst.Contributors, opt => opt.Ignore()) // Handled during in memory operations in the index repository
            .ForMember(dst => dst.ContributorsHelper, opt => opt.MapFrom(src => src.FactContributions
                .Where(fc => fc.FactOrganizationGeneralId != -1 || fc.DimNameId != -1)))
            .ForMember(dst => dst.FieldsOfScience, opt => opt.MapFrom(src => src.FactReferencedata.Where(f => f.DimReferencedata.CodeScheme == "Tieteenala2010").Select(f => f.DimReferencedata)))
            .ForMember(dst => dst.Languages, opt => opt.MapFrom(src => src.FactReferencedata.Where(f => f.DimReferencedata.CodeScheme == "languages").Select(f => f.DimReferencedata)))
            .ForMember(dst => dst.AccessType, opt => opt.MapFrom(src => src.DimReferencedataAvailabilityNavigation))
            .ForMember(dst => dst.License, opt => opt.MapFrom(src => src.FactReferencedata
                .Where(f => f.DimReferencedata.CodeScheme == "license")
                .Select(f => new ReferenceData
                {
                    Code = f.DimReferencedata.CodeValue,
                    NameFi = f.DimReferencedata.NameFi,
                    NameSv = f.DimReferencedata.NameSv,
                    NameEn = f.DimReferencedata.NameEn
                }).FirstOrDefault()))
            .ForMember(dst => dst.Keywords, opt => opt.MapFrom(src => src.FactKeywords
                .Where(f => f.DimKeyword.Scheme == "Avainsana")
                .Select(f => new Keyword
                {
                    Value = f.DimKeyword.Keyword,
                    Language = f.DimKeyword.Language,
                    Scheme = f.DimKeyword.Scheme
                })))
            .ForMember(dst => dst.SubjectHeadings, opt => opt.MapFrom(src => src.FactKeywords
                .Where(f => f.DimKeyword.Scheme == "Theme")
                .Select(f => new Keyword
                {
                    Value = f.DimKeyword.Keyword,
                    Language = f.DimKeyword.Language,
                    Scheme = f.DimKeyword.Scheme
                })))
            .ForMember(dst => dst.PersistentIdentifiers, opt => opt.MapFrom(src => src.DimPids))
            .ForMember(dst => dst.Id, opt => opt.MapFrom(src => src.LocalIdentifier))
            .ForMember(dst => dst.ResearchDataCatalog, opt => opt.MapFrom(src => src.DimResearchDataCatalog))
            .ForMember(dst => dst.DatasetRelations, opt => opt.MapFrom(src => src.FactRelationFromResearchDatasets
                .Where(f => f.RelationTypeCodeNavigation.CodeValue != "HasVersion")
                .Select(f => new DatasetRelation
                {
                    Id = f.ToResearchDataset.LocalIdentifier,
                    Type = f.RelationTypeCodeNavigation.CodeValue
                })))
            .ForMember(dst => dst.VersionInfo, opt => opt.MapFrom(src => src.VersionInfo))
            .ForMember(dst => dst.VersionSet, opt => opt.MapFrom(src => src.FactRelationFromResearchDatasets
                .Where(f => f.RelationTypeCodeNavigation.CodeValue == "HasVersion")
                .Select(f => new CSC.PublicApi.Service.Models.ResearchDataset.Version
                {
                    VersionNumber = f.ToResearchDataset.VersionInfo,
                    Identifier = f.ToResearchDataset.LocalIdentifier
                })))
            .ForMember(dst => dst.IsLatestVersion, opt => opt.Ignore()) // Handled during in memory operations in the index repository
            .ForMember(dst => dst.ResearchfiUrl, opt => opt.Ignore()); // Handled during in memory operations in the index repository

        CreateProjection<DimReferencedatum, ReferenceData>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Code, opt => opt.MapFrom(src => src.CodeValue))
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.NameFi))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.NameSv))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.NameEn));
      
        // CreateProjection<FactDimReferencedataFieldOfScience, ReferenceData>()
        //     .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
        //     .ForMember(dst => dst.Code, opt => opt.MapFrom(src => src.DimReferencedata.CodeValue))
        //     .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.DimReferencedata.NameFi))
        //     .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.DimReferencedata.NameSv))
        //     .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.DimReferencedata.NameEn));

        CreateProjection<DimKeyword, Keyword>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Value, opt => opt.MapFrom(src => src.Keyword))
            .ForMember(dst => dst.Language, opt => opt.MapFrom(src => src.Language));

        CreateProjection<FactContribution, ContributorHelper>()
            .ForMember(dst => dst.FactContribution_FactOrganizationGeneral_DimOrganizationId, opt => opt.MapFrom(src => src.FactOrganizationGeneral.DimOrganizationId))
            .ForMember(dst => dst.FactContribution_FactOrganizationGeneral_DimIdentifierlessOrganizationId, opt => opt.MapFrom(src => src.FactOrganizationGeneral.DimIdentifierlessOrganizationId))
            .ForMember(dst => dst.Organization_From_FactContribution_FactOrganizationGeneral_DimOrganization, opt => opt.MapFrom(src => src.FactOrganizationGeneral.DimOrganization))
            .ForMember(dst => dst.Organization_From_FactContribution_FactOrganizationGeneral_DimIdentifierlessOrganization, opt => opt.MapFrom(src => src.FactOrganizationGeneral.DimIdentifierlessOrganization))
            .ForMember(dst => dst.FactContribution_FactOrganizationGeneral_ParentOrgGeneral_DimOrganizationId, opt => opt.MapFrom(src => src.FactOrganizationGeneral.ParentOrgGeneral.DimOrganizationId))
            .ForMember(dst => dst.Organization_From_FactContribution_FactOrganizationGeneral_ParentOrgGeneral_DimOrganization, opt => opt.MapFrom(src => src.FactOrganizationGeneral.ParentOrgGeneral.DimOrganization))
            .ForMember(dst => dst.Person, opt => opt.MapFrom(src => src.DimName))
            .ForMember(dst => dst.Role, opt => opt.MapFrom(src => src.DimReferencedataActorRole));

        CreateProjection<DimOrganization, Organization>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Id, opt => opt.MapFrom(src => src.Id))
            .ForMember(dst => dst.Pids, opt => opt.MapFrom(src => src.DimPids.Where(id => id.PidType == "BusinessID" || id.PidType == "PIC")))
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.NameFi))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.NameSv))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.NameEn))
            .ForMember(dst => dst.NameVariants, opt => opt.MapFrom(src => src.NameVariants));

        CreateProjection<DimIdentifierlessDatum, Organization>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Id, opt => opt.MapFrom(src => (string?)null)) // Set as null because data comes from table dim_identifierless_data
            .ForMember(dst => dst.Pids, opt => opt.Ignore()) // Ignore for dim_identifierless_data
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.ValueFi))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.ValueSv))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.ValueEn))
            .ForMember(dst => dst.NameVariants, opt => opt.MapFrom(src => src.ValueUnd));

        CreateProjection<DimIdentifierlessOrganization, Organization>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Id, opt => opt.MapFrom(src => (string?)null))
            .ForMember(dst => dst.Pids, opt => opt.Ignore())
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.NameFi))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.NameSv))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.NameEn))
            .ForMember(dst => dst.NameVariants, opt => opt.MapFrom(src => src.NameUnd));

        CreateProjection<DimName, Person>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Name, opt => opt.MapFrom(src => src.FullName));

        CreateProjection<DimResearchDataCatalog, ResearchDataCatalog>()
            .ForMember(dst => dst.Id, opt => opt.MapFrom(src => src.Id))
            .ForMember(dst => dst.NameFi, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "fi")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.NameSv, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "sv")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.NameEn, opt => opt.MapFrom(src => src.DimDescriptiveItems
                .Where(di => di.DescriptiveItemType == DescriptiveItemType_Name && di.DescriptiveItemLanguage == "en")
                .Select(di => di.DescriptiveItem)
                .FirstOrDefault()))
            .ForMember(dst => dst.SourceId, opt => opt.MapFrom(src => src.DimPids
                .Where(pid => pid.PidType == "urn")
                .Select(pid => pid.PidContent)
                .FirstOrDefault()))
            .ForMember(dst => dst.SourceDescription, opt => opt.MapFrom(src => src.SourceDescription));

        CreateProjection<DimPid, PersistentIdentifier>()
            .AddTransform<string?>(s => string.IsNullOrWhiteSpace(s) ? null : s)
            .ForMember(dst => dst.Content, opt => opt.MapFrom(src => src.PidContent))
            .ForMember(dst => dst.Type, opt => opt.MapFrom(src => src.PidType));
    }
}