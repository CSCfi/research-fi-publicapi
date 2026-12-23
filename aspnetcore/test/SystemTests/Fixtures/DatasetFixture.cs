using CSC.PublicApi.DatabaseContext;
using CSC.PublicApi.DatabaseContext.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace CSC.PublicApi.SystemTests.Fixtures;

internal static class DatasetFixture
{
    private const int Absent = -1;
    private const int Dataset = 701;
    private const int Recognized = 101;
    private const int RecognizedUnit = 102;
    private const int RecognizedSubUnit = 103;
    private const int Identifierless = 201;
    private const int IdentifierlessChild = 202;
    private const int IdentifierlessRoot = 203;
    private const int RecognizedBridge = 301;
    private const int RecognizedUnitBridge = 302;
    private const int IdentifierlessBridge = 303;
    private const int IdentifierlessChildBridge = 304;
    private const int IdentifierlessRootBridge = 305;
    private const int Person = 401;
    private const int Coauthor = 402;
    private const int Role = 501;
    private const int SecondaryRole = 502;
    private const int BridgeOnlyRole = 503;
    private const int Infrastructure = 1001;
    private const int Service = 1101;
    private const string Source = "system-test-v3";

    internal sealed record BridgeResolution(
        int BridgeId,
        int ParentBridgeId,
        string? RecognizedId,
        string? IdentifierlessName,
        string? ParentRecognizedId,
        string? ParentIdentifierlessName);

    public static async Task<(string Sql, List<BridgeResolution> Rows)> ResolveBridgeOnlyContributionsAsync(string connectionString)
    {
        await using var db = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseSqlServer(connectionString, options => options.CommandTimeout(60)).Options);
        var query = db.FactContributions
            .AsNoTracking()
            .Where(contribution => contribution.DimResearchDatasetId == Dataset &&
                                   contribution.DimOrganizationId == Absent &&
                                   contribution.DimIdentifierlessDataId == Absent &&
                                   contribution.DimNameId == Absent &&
                                   contribution.FactOrganizationGeneralId != Absent)
            .OrderBy(contribution => contribution.FactOrganizationGeneralId)
            .Select(contribution => new BridgeResolution(
                contribution.FactOrganizationGeneralId,
                contribution.FactOrganizationGeneral.ParentOrgGeneralId,
                contribution.FactOrganizationGeneral.DimOrganizationId != Absent
                    ? contribution.FactOrganizationGeneral.DimOrganization.OrganizationId
                    : null,
                contribution.FactOrganizationGeneral.DimIdentifierlessOrganizationId != Absent
                    ? contribution.FactOrganizationGeneral.DimIdentifierlessOrganization.NameEn
                    : null,
                contribution.FactOrganizationGeneral.ParentOrgGeneral.DimOrganizationId != Absent
                    ? contribution.FactOrganizationGeneral.ParentOrgGeneral.DimOrganization.OrganizationId
                    : null,
                contribution.FactOrganizationGeneral.ParentOrgGeneral.DimIdentifierlessOrganizationId != Absent
                    ? contribution.FactOrganizationGeneral.ParentOrgGeneral.DimIdentifierlessOrganization.NameEn
                    : null));

        var sql = query.ToQueryString();
        return (sql, await query.ToListAsync());
    }

    // Real migrated data describes each organization identically in the legacy references and the bridge.
    // A fixture that disagrees can make legacy baselines pass with code that ignores the bridge hierarchy.
    public static async Task<List<string>> FindLegacyBridgeMismatchesAsync(string connectionString)
    {
        await using var db = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseSqlServer(connectionString, options => options.CommandTimeout(60)).Options);

        var recognizedParents = await db.FactOrganizationGenerals.AsNoTracking()
            .Where(bridge => bridge.Id != Absent && bridge.DimOrganizationId != Absent &&
                             (bridge.DimOrganization.DimOrganizationBroader ?? Absent) != bridge.ParentOrgGeneral.DimOrganizationId)
            .Select(bridge => $"Bridge {bridge.Id}: recognized parent {bridge.ParentOrgGeneral.DimOrganizationId} " +
                              $"differs from legacy broader organization {bridge.DimOrganization.DimOrganizationBroader}")
            .ToListAsync();

        var contributions = await db.FactContributions.AsNoTracking()
            .Where(contribution => contribution.FactOrganizationGeneralId != Absent &&
                                   (contribution.DimOrganizationId != Absent || contribution.DimIdentifierlessDataId != Absent))
            .Where(contribution => contribution.DimOrganizationId != Absent
                ? contribution.FactOrganizationGeneral.DimOrganizationId != contribution.DimOrganizationId
                : contribution.FactOrganizationGeneral.DimOrganizationId != Absent ||
                  contribution.FactOrganizationGeneral.DimIdentifierlessOrganization.NameEn != contribution.DimIdentifierlessData.ValueEn ||
                  contribution.FactOrganizationGeneral.ParentOrgGeneral.DimOrganizationId != contribution.DimIdentifierlessData.DimOrganizationId)
            .Select(contribution => $"Contribution (organization {contribution.DimOrganizationId}, " +
                                    $"identifierless data {contribution.DimIdentifierlessDataId}) " +
                                    $"differs from bridge {contribution.FactOrganizationGeneralId}")
            .ToListAsync();

        return recognizedParents.Concat(contributions).ToList();
    }

    public static async Task SeedAsync(string connectionString)
    {
        await using var db = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseSqlServer(connectionString, options => options.CommandTimeout(60)).Options);
        if (!await db.Database.EnsureCreatedAsync())
            throw new InvalidOperationException("Expected a newly created test schema.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        await InsertAsync(db, new DimSector { Id = Absent, SectorId = "-1", NameFi = "", SourceId = Source });

        // The two mandatory FKs form a cycle. Bootstrap just these sentinel rows,
        // then restore the exact FK WITH CHECK before inserting dependent fixtures.
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE dbo.dim_organization DROP CONSTRAINT FKdim_organi972074;
            SET IDENTITY_INSERT dbo.dim_organization ON;
            INSERT dbo.dim_organization (id, dim_sectorid, dim_registered_data_source_id, research_fi_visibility_limited, source_id)
                VALUES (-1, -1, -1, 0, 'system-test-v3');
            SET IDENTITY_INSERT dbo.dim_organization OFF;
            SET IDENTITY_INSERT dbo.dim_registered_data_source ON;
            INSERT dbo.dim_registered_data_source (id, dim_organization_id, name, source_id)
                VALUES (-1, -1, 'System test', 'system-test-v3');
            SET IDENTITY_INSERT dbo.dim_registered_data_source OFF;
            ALTER TABLE dbo.dim_organization WITH CHECK ADD CONSTRAINT FKdim_organi972074
                FOREIGN KEY (dim_registered_data_source_id) REFERENCES dbo.dim_registered_data_source (id);

            SET IDENTITY_INSERT dbo.dim_referencedata ON;
            INSERT dbo.dim_referencedata (id, dim_referencedata_id, code_scheme, code_value, source_id, source_description)
                VALUES (-1, -1, '', '', 'system-test-v3', 'System test');
            SET IDENTITY_INSERT dbo.dim_referencedata OFF;
            """);
        await InsertAsync(db, new DimOrganization
        {
            Id = Recognized, DimSectorid = Absent, DimRegisteredDataSourceId = Absent,
            OrganizationId = "ORG-101", NameFi = "Testiyliopisto", NameEn = "Test University",
            NameSv = "Testuniversitet", SourceId = Source
        });
        await InsertAsync(db,
            new DimOrganization
            {
                Id = RecognizedUnit, DimOrganizationBroader = Recognized, DimSectorid = Absent,
                DimRegisteredDataSourceId = Absent, OrganizationId = "ORG-102",
                LocalOrganizationUnitId = "UNIT-102", NameFi = "Testiyksikko",
                NameEn = "Test Unit", NameSv = "Testenhet", SourceId = Source
            },
            new DimOrganization
            {
                Id = RecognizedSubUnit, DimOrganizationBroader = RecognizedUnit, DimSectorid = Absent,
                DimRegisteredDataSourceId = Absent, OrganizationId = "ORG-103",
                LocalOrganizationUnitId = "UNIT-103", NameFi = "Testiosasto",
                NameEn = "Test Department", NameSv = "Testavdelning", SourceId = Source
            }
        );
        await InsertAsync(db,
            new DimIdentifierlessOrganization { Id = Absent, SourceId = Source },
            new DimIdentifierlessOrganization
            {
                Id = Identifierless, NameFi = "Testilaboratorio", NameEn = "Test Laboratory",
                NameUnd = "Lab alias", SourceId = Source
            },
            new DimIdentifierlessOrganization
            {
                Id = IdentifierlessChild, NameFi = "Testiyksilöimätön yksikkö",
                NameEn = "Test Identifierless Unit", SourceId = Source
            },
            new DimIdentifierlessOrganization
            {
                Id = IdentifierlessRoot, NameFi = "Testiryhma", NameEn = "Test Research Group",
                NameUnd = "Group alias", SourceId = Source
            }
        );
        // Legacy rows must describe the same hierarchy as the bridge rows below:
        // a legacy recognized organization link equals the bridge's recognized parent.
        await InsertAsync(db,
            new DimIdentifierlessDatum { Id = Absent, DimOrganizationId = Absent, SourceId = Source },
            new DimIdentifierlessDatum
            {
                Id = Identifierless, DimOrganizationId = RecognizedUnit, Type = "organization",
                ValueFi = "Testilaboratorio", ValueEn = "Test Laboratory", ValueUnd = "Lab alias", SourceId = Source
            },
            new DimIdentifierlessDatum
            {
                Id = IdentifierlessChild, DimOrganizationId = Absent, Type = "organization",
                ValueFi = "Testiyksilöimätön yksikkö", ValueEn = "Test Identifierless Unit", SourceId = Source
            },
            new DimIdentifierlessDatum
            {
                Id = IdentifierlessRoot, DimOrganizationId = Absent, Type = "organization",
                ValueFi = "Testiryhma", ValueEn = "Test Research Group", ValueUnd = "Group alias", SourceId = Source
            }
        );
        await db.Database.ExecuteSqlRawAsync("""
            SET IDENTITY_INSERT dbo.fact_organization_general ON;
            INSERT dbo.fact_organization_general
                (id, dim_organization_id, dim_identifierless_organization_id, parent_org_general_id, source_id)
                VALUES (-1, -1, -1, -1, 'system-test-v3');
            SET IDENTITY_INSERT dbo.fact_organization_general OFF;
            """);
        await InsertAsync(db,
            new FactOrganizationGeneral
            {
                Id = RecognizedBridge, DimOrganizationId = Recognized, DimIdentifierlessOrganizationId = Absent,
                ParentOrgGeneralId = Absent, SourceId = Source
            },
            new FactOrganizationGeneral
            {
                Id = RecognizedUnitBridge, DimOrganizationId = RecognizedUnit, DimIdentifierlessOrganizationId = Absent,
                ParentOrgGeneralId = RecognizedBridge, SourceId = Source
            },
            new FactOrganizationGeneral
            {
                Id = IdentifierlessBridge, DimOrganizationId = Absent, DimIdentifierlessOrganizationId = Identifierless,
                ParentOrgGeneralId = RecognizedUnitBridge, SourceId = Source
            },
            new FactOrganizationGeneral
            {
                Id = IdentifierlessChildBridge, DimOrganizationId = Absent,
                DimIdentifierlessOrganizationId = IdentifierlessChild, ParentOrgGeneralId = IdentifierlessBridge,
                SourceId = Source
            },
            new FactOrganizationGeneral
            {
                Id = IdentifierlessRootBridge, DimOrganizationId = Absent,
                DimIdentifierlessOrganizationId = IdentifierlessRoot, ParentOrgGeneralId = Absent, SourceId = Source
            }
        );
        await InsertAsync(db, new DimReferencedatum
        {
            Id = Role, DimReferencedataId = Absent, CodeScheme = "actor_role", CodeValue = "creator",
            NameEn = "Creator", NameFi = "Tekija", SourceId = Source, SourceDescription = "System test"
        }, new DimReferencedatum
        {
            Id = SecondaryRole, DimReferencedataId = Absent, CodeScheme = "actor_role", CodeValue = "coauthor",
            NameEn = "Coauthor", NameFi = "Kanssatekija", SourceId = Source, SourceDescription = "System test"
        }, new DimReferencedatum
        {
            Id = BridgeOnlyRole, DimReferencedataId = Absent, CodeScheme = "actor_role", CodeValue = "contributor",
            NameEn = "Contributor", NameFi = "Avustaja", SourceId = Source, SourceDescription = "System test"
        });
        await InsertAsync(db, new DimKnownPerson { Id = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source });
        await InsertAsync(db, Name(Absent, null), Name(Person, "Synthetic Person"), Name(Coauthor, "Synthetic Coauthor"));
        await InsertAsync(db, new DimDate { Id = Absent, Year = -1, Month = -1, Day = -1, SourceId = Source });
        await InsertAsync(db, new DimGeo { Id = Absent, CountryId = "-1", CountryFi = "", SourceId = Source });
        await InsertAsync(db, new DimNewsFeed { Id = Absent, SourceId = Source });
        await InsertAsync(db, new DimResearchDataCatalog { Id = Absent, SourceId = Source });
        await InsertAsync(db, new DimPublicationChannel { Id = Absent, SourceId = Source });
        await InsertAsync(db, new DimEvent { Id = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source });
        await InsertAsync(db, new DimResearchActivity
        {
            Id = Absent, DimStartDate = Absent, DimEndDate = Absent, DimEventId = Absent,
            DimOrganizationId = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimResearchCommunity { Id = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source });
        await InsertAsync(db, new DimResearchProject
        {
            Id = Absent, ResponsibleOrganization = Absent, ResponsiblePerson = Absent,
            DimRegisteredDataSourceId = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimInfrastructure
        {
            Id = Absent, ResponsibleOrganizationId = Absent, DimStartDate = Absent, DimEndDate = Absent,
            DimRegisteredDataSourceId = Absent, SourceId = Source
        }, new DimInfrastructure
        {
            Id = Infrastructure, LocalIdentifier = "synthetic-infrastructure", Acronym = "STI",
            ResponsibleOrganizationId = Recognized, DimStartDate = Absent, DimEndDate = Absent,
            DimRegisteredDataSourceId = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimService
        {
            Id = Absent, DimInfrastructureId = Absent, StartDate = Absent, EndDate = Absent, SourceId = Source
        }, new DimService
        {
            Id = Service, LocalIdentifier = "synthetic-service", DimInfrastructureId = Infrastructure,
            StartDate = Absent, EndDate = Absent, SourceId = Source
        });
        // Positive publication/funding rows satisfy the production database preflight.
        await InsertAsync(db, Publication(Absent), Publication(1), Publication(2));
        await InsertAsync(db, Publication(3, 2, "ORG-101"));
        await InsertAsync(db, new DimCallProgramme
        {
            Id = 1, DimDateIdDue = Absent, DimDateIdOpen = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source
        });
        await db.Database.ExecuteSqlRawAsync("""
            SET IDENTITY_INSERT dbo.dim_funding_decision ON;
            INSERT dbo.dim_funding_decision
                (id, dim_date_id_approval, dim_date_id_start, dim_date_id_end, dim_name_id_contact_person,
                 dim_call_programme_id, dim_geo_id, dim_type_of_funding_id, dim_funding_decision_id_parent_decision,
                 amount_in_EUR, dim_registered_data_source_id, source_id)
            VALUES
                (-1, -1, -1, -1, -1, 1, -1, -1, -1, 0, -1, 'system-test-v3'),
                (1, -1, -1, -1, -1, 1, -1, -1, -1, 0, -1, 'system-test-v3');
            SET IDENTITY_INSERT dbo.dim_funding_decision OFF;
            """);
        await InsertAsync(db,
            new DimResearchDataset { Id = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source },
            new DimResearchDataset
            {
                Id = Dataset, LocalIdentifier = "synthetic-dataset", DatasetCreated = new DateTime(2024, 1, 2),
                VersionInfo = 1, DimRegisteredDataSourceId = Absent, SourceId = Source
            });
        await InsertAsync(db, new DimDescriptiveItem
        {
            Id = 801, DimStartDate = Absent, DescriptiveItem = "Synthetic dataset", DescriptiveItemType = "name",
            DescriptiveItemLanguage = "en", DimResearchProjectId = Absent, DimRegisteredDataSourceId = Absent,
            DimPublicationId = Absent, DimResearchDatasetId = Dataset, DimInfrastructureId = Absent,
            DimServiceId = Absent, DimResearchDataCatalogId = Absent, SourceId = Source
        }, new DimDescriptiveItem
        {
            Id = 802, DimStartDate = Absent, DescriptiveItem = "Synthetic infrastructure",
            DescriptiveItemType = "name", DescriptiveItemLanguage = "en",
            DimResearchProjectId = Absent, DimRegisteredDataSourceId = Absent, DimPublicationId = Absent,
            DimResearchDatasetId = Absent, DimInfrastructureId = Infrastructure,
            DimServiceId = Absent, DimResearchDataCatalogId = Absent, SourceId = Source
        }, new DimDescriptiveItem
        {
            Id = 803, DimStartDate = Absent, DescriptiveItem = "Synthetic service",
            DescriptiveItemType = "name", DescriptiveItemLanguage = "en",
            DimResearchProjectId = Absent, DimRegisteredDataSourceId = Absent, DimPublicationId = Absent,
            DimResearchDatasetId = Absent, DimInfrastructureId = Absent,
            DimServiceId = Service, DimResearchDataCatalogId = Absent, SourceId = Source
        });
        await db.AddRangeAsync(
            Contribution(1, Absent, Absent, Absent, Person, Absent),
            Contribution(Absent, Dataset, Recognized, Absent, Absent, RecognizedBridge),
            Contribution(Absent, Dataset, Absent, Identifierless, Absent, IdentifierlessBridge),
            Contribution(Absent, Dataset, Absent, IdentifierlessRoot, Absent, IdentifierlessRootBridge),
            Contribution(Absent, Dataset, Absent, Absent, Person, Absent),
            Contribution(2, Absent, Recognized, Absent, Absent, RecognizedBridge, "publication_organization"),
            Contribution(2, Absent, RecognizedUnit, Absent, Absent, RecognizedUnitBridge, "publication_organization_unit"),
            Contribution(2, Absent, Recognized, Absent, Person, RecognizedBridge, "publication_author_organization"),
            Contribution(2, Absent, RecognizedUnit, Absent, Person, RecognizedUnitBridge, "publication_author_organization_unit"),
            Contribution(3, Absent, RecognizedUnit, Absent, Coauthor, RecognizedUnitBridge, "publication_author_organization_unit"),
            Contribution(Absent, Absent, Recognized, Absent, Absent, RecognizedBridge,
                "organization_participate_infrastructure", infrastructureId: Infrastructure),
            Contribution(Absent, Absent, Absent, Identifierless, Absent, IdentifierlessBridge,
                "organization_participate_infrastructure", infrastructureId: Infrastructure));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public static async Task SeedBridgeOnlyRepositoryCasesAsync(string connectionString)
    {
        await using var db = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseSqlServer(connectionString, options => options.CommandTimeout(60)).Options);

        await InsertAsync(db, Publication(4), Publication(5, 4, "ORG-102"));
        await InsertAsync(db, new DimInfrastructure
        {
            Id = 1002, LocalIdentifier = "bridge-test-infrastructure", Acronym = "BTI",
            ResponsibleOrganizationId = Recognized, DimStartDate = Absent, DimEndDate = Absent,
            DimRegisteredDataSourceId = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimService
        {
            Id = 1102, LocalIdentifier = "bridge-test-service", DimInfrastructureId = 1002,
            StartDate = Absent, EndDate = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimDescriptiveItem
        {
            Id = 804, DimStartDate = Absent, DescriptiveItem = "Bridge test infrastructure",
            DescriptiveItemType = "name", DescriptiveItemLanguage = "en",
            DimResearchProjectId = Absent, DimRegisteredDataSourceId = Absent, DimPublicationId = Absent,
            DimResearchDatasetId = Absent, DimInfrastructureId = 1002,
            DimServiceId = Absent, DimResearchDataCatalogId = Absent, SourceId = Source
        }, new DimDescriptiveItem
        {
            Id = 805, DimStartDate = Absent, DescriptiveItem = "Bridge test service",
            DescriptiveItemType = "name", DescriptiveItemLanguage = "en",
            DimResearchProjectId = Absent, DimRegisteredDataSourceId = Absent, DimPublicationId = Absent,
            DimResearchDatasetId = Absent, DimInfrastructureId = Absent,
            DimServiceId = 1102, DimResearchDataCatalogId = Absent, SourceId = Source
        });

        // The scaffolded contribution key omits the bridge ID, so bridge-only rows need distinct roles.
        await db.AddRangeAsync(
            Contribution(Absent, Dataset, Absent, Absent, Absent, RecognizedUnitBridge, role: SecondaryRole),
            Contribution(Absent, Dataset, Absent, Absent, Absent, IdentifierlessChildBridge, role: BridgeOnlyRole),
            Contribution(4, Absent, Absent, Absent, Absent, RecognizedBridge, "publication_organization", Role),
            Contribution(4, Absent, Absent, Absent, Absent, RecognizedUnitBridge, "publication_organization_unit", SecondaryRole),
            Contribution(4, Absent, Absent, Absent, Person, RecognizedUnitBridge, "publication_author_organization_unit", BridgeOnlyRole),
            Contribution(Absent, Absent, Absent, Absent, Absent, RecognizedUnitBridge,
                "organization_participate_infrastructure", infrastructureId: 1002),
            Contribution(Absent, Absent, Absent, Identifierless, Absent, IdentifierlessBridge,
                "organization_participate_infrastructure", role: SecondaryRole, infrastructureId: 1002));
        await db.SaveChangesAsync();
    }

    private static DimName Name(int id, string? name) => new()
    {
        Id = id, FullName = name, FirstNames = id == Person ? "Synthetic" : id == Coauthor ? "Synthetic" : null,
        LastName = id == Person ? "Person" : id == Coauthor ? "Coauthor" : null,
        DimKnownPersonIdConfirmedIdentity = Absent,
        DimRegisteredDataSourceId = Absent, SourceId = Source
    };

    private static DimPublication Publication(int id, int? parentId = null, string organizationId = "-1") => new()
    {
        Id = id, PublicationId = $"synthetic-publication-{id}", PublicationOrgId = organizationId,
        DimPublicationId = parentId,
        PublicationName = "Preflight publication", AuthorsText = "Synthetic Person", SourceId = Source,
        PublicationStatusCode = Absent, PublicationCountryCode = Absent, PublicationTypeCode = Absent,
        InternationalPublication = Absent, LanguageCode = Absent, LicenseCode = Absent, ThesisTypeCode = Absent,
        DimRegisteredDataSourceId = Absent, PublisherOpenAccessCode = Absent, DimPublicationChannelId = Absent,
        JufoClass = Absent, JufoClassCodeFrozen = Absent, DimPublicationChannelIdFrozen = Absent,
        OpenAccessCode = Absent, ReportSwitch = Absent, ArtTypeCode = Absent, AvApplicationTypeCode = Absent
    };

    private static FactContribution Contribution(int publication, int dataset, int organization, int legacy,
        int person, int bridge, string type = "creator", int role = Role, int infrastructureId = Absent) => new()
    {
        DimPublicationId = publication, DimResearchDatasetId = dataset,
        DimOrganizationId = organization, DimIdentifierlessDataId = legacy, DimNameId = person,
        FactOrganizationGeneralId = bridge, DimReferencedataActorRoleId = role, ContributionType = type,
        DimFundingDecisionId = Absent, DimDateId = Absent, DimGeoId = Absent, DimInfrastructureId = infrastructureId,
        DimNewsFeedId = Absent, DimResearchDataCatalogId = Absent, DimResearchActivityId = Absent,
        DimResearchCommunityId = Absent, DimResearchProjectId = Absent, SourceId = Source
    };

    private static async Task InsertAsync<TEntity>(ApiDbContext db, params TEntity[] rows) where TEntity : class
    {
        var entity = db.Model.FindEntityType(typeof(TEntity))!;
        var table = db.GetService<ISqlGenerationHelper>().DelimitIdentifier(entity.GetTableName()!, entity.GetSchema());
        // SQL Server does not allow parameters for identifiers; the table comes from the EF model and is quoted.
#pragma warning disable EF1003
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " ON");
            try
            {
                db.AddRange(rows);
                await db.SaveChangesAsync();
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " OFF");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
#pragma warning restore EF1003
        db.ChangeTracker.Clear();
    }
}
