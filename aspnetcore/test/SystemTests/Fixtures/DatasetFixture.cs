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
    private const int Identifierless = 201;
    private const int RecognizedBridge = 301;
    private const int IdentifierlessBridge = 302;
    private const int Person = 401;
    private const int Role = 501;
    private const string Source = "system-test-v1";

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
                VALUES (-1, -1, -1, 0, 'system-test-v1');
            SET IDENTITY_INSERT dbo.dim_organization OFF;
            SET IDENTITY_INSERT dbo.dim_registered_data_source ON;
            INSERT dbo.dim_registered_data_source (id, dim_organization_id, name, source_id)
                VALUES (-1, -1, 'System test', 'system-test-v1');
            SET IDENTITY_INSERT dbo.dim_registered_data_source OFF;
            ALTER TABLE dbo.dim_organization WITH CHECK ADD CONSTRAINT FKdim_organi972074
                FOREIGN KEY (dim_registered_data_source_id) REFERENCES dbo.dim_registered_data_source (id);

            SET IDENTITY_INSERT dbo.dim_referencedata ON;
            INSERT dbo.dim_referencedata (id, dim_referencedata_id, code_scheme, code_value, source_id, source_description)
                VALUES (-1, -1, '', '', 'system-test-v1', 'System test');
            SET IDENTITY_INSERT dbo.dim_referencedata OFF;
            """);
        await InsertAsync(db, new DimOrganization
        {
            Id = Recognized, DimSectorid = Absent, DimRegisteredDataSourceId = Absent,
            NameFi = "Testiyliopisto", NameEn = "Test University", NameSv = "Testuniversitet", SourceId = Source
        });
        await InsertAsync(db,
            new DimIdentifierlessOrganization { Id = Absent, SourceId = Source },
            new DimIdentifierlessOrganization
            {
                Id = Identifierless, NameFi = "Testilaboratorio", NameEn = "Test Laboratory",
                NameUnd = "Lab alias", SourceId = Source
            });
        await InsertAsync(db,
            new DimIdentifierlessDatum { Id = Absent, DimOrganizationId = Absent, SourceId = Source },
            new DimIdentifierlessDatum
            {
                Id = Identifierless, DimOrganizationId = Absent, Type = "organization",
                ValueFi = "Testilaboratorio", ValueEn = "Test Laboratory", ValueUnd = "Lab alias", SourceId = Source
            });
        await db.Database.ExecuteSqlRawAsync("""
            SET IDENTITY_INSERT dbo.fact_organization_general ON;
            INSERT dbo.fact_organization_general
                (id, dim_organization_id, dim_identifierless_organization_id, parent_org_general_id, source_id)
                VALUES (-1, -1, -1, -1, 'system-test-v1');
            SET IDENTITY_INSERT dbo.fact_organization_general OFF;
            """);
        await InsertAsync(db, new FactOrganizationGeneral
        {
            Id = RecognizedBridge, DimOrganizationId = Recognized, DimIdentifierlessOrganizationId = Absent,
            ParentOrgGeneralId = Absent, SourceId = Source
        });
        await InsertAsync(db, new FactOrganizationGeneral
        {
            Id = IdentifierlessBridge, DimOrganizationId = Absent, DimIdentifierlessOrganizationId = Identifierless,
            ParentOrgGeneralId = Absent, SourceId = Source
        });
        await InsertAsync(db, new DimReferencedatum
        {
            Id = Role, DimReferencedataId = Absent, CodeScheme = "actor_role", CodeValue = "creator",
            NameEn = "Creator", NameFi = "Tekija", SourceId = Source, SourceDescription = "System test"
        });
        await InsertAsync(db, new DimKnownPerson { Id = Absent, DimRegisteredDataSourceId = Absent, SourceId = Source });
        await InsertAsync(db, Name(Absent, null), Name(Person, "Synthetic Person"));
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
        });
        await InsertAsync(db, new DimService
        {
            Id = Absent, DimInfrastructureId = Absent, StartDate = Absent, EndDate = Absent, SourceId = Source
        });
        // Positive publication/funding rows satisfy the production database preflight;
        // only the dataset alias is configured for this spike.
        await InsertAsync(db, Publication(Absent), Publication(1));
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
                (-1, -1, -1, -1, -1, 1, -1, -1, -1, 0, -1, 'system-test-v1'),
                (1, -1, -1, -1, -1, 1, -1, -1, -1, 0, -1, 'system-test-v1');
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
        });
        await db.AddRangeAsync(
            Contribution(1, Absent, Absent, Absent, Person, Absent),
            Contribution(Absent, Dataset, Recognized, Absent, Absent, RecognizedBridge),
            Contribution(Absent, Dataset, Absent, Identifierless, Absent, IdentifierlessBridge),
            Contribution(Absent, Dataset, Absent, Absent, Person, Absent));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static DimName Name(int id, string? name) => new()
    {
        Id = id, FullName = name, DimKnownPersonIdConfirmedIdentity = Absent,
        DimRegisteredDataSourceId = Absent, SourceId = Source
    };

    private static DimPublication Publication(int id) => new()
    {
        Id = id, PublicationId = $"synthetic-publication-{id}", PublicationOrgId = "-1",
        PublicationName = "Preflight publication", AuthorsText = "Synthetic Person", SourceId = Source,
        PublicationStatusCode = Absent, PublicationCountryCode = Absent, PublicationTypeCode = Absent,
        InternationalPublication = Absent, LanguageCode = Absent, LicenseCode = Absent, ThesisTypeCode = Absent,
        DimRegisteredDataSourceId = Absent, PublisherOpenAccessCode = Absent, DimPublicationChannelId = Absent,
        JufoClass = Absent, JufoClassCodeFrozen = Absent, DimPublicationChannelIdFrozen = Absent,
        OpenAccessCode = Absent, ReportSwitch = Absent, ArtTypeCode = Absent, AvApplicationTypeCode = Absent
    };

    private static FactContribution Contribution(int publication, int dataset, int organization, int legacy,
        int person, int bridge) => new()
    {
        DimPublicationId = publication, DimResearchDatasetId = dataset,
        DimOrganizationId = organization, DimIdentifierlessDataId = legacy, DimNameId = person,
        FactOrganizationGeneralId = bridge, DimReferencedataActorRoleId = Role, ContributionType = "creator",
        DimFundingDecisionId = Absent, DimDateId = Absent, DimGeoId = Absent, DimInfrastructureId = Absent,
        DimNewsFeedId = Absent, DimResearchDataCatalogId = Absent, DimResearchActivityId = Absent,
        DimResearchCommunityId = Absent, DimResearchProjectId = Absent, SourceId = Source
    };

    private static async Task InsertAsync<TEntity>(ApiDbContext db, params TEntity[] rows) where TEntity : class
    {
        var entity = db.Model.FindEntityType(typeof(TEntity))!;
        var table = db.GetService<ISqlGenerationHelper>().DelimitIdentifier(entity.GetTableName()!, entity.GetSchema());
        // SQL Server does not allow parameters for identifiers; the table comes from the EF model and is quoted.
#pragma warning disable EF1003
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " ON");
        db.AddRange(rows);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " OFF");
#pragma warning restore EF1003
        db.ChangeTracker.Clear();
    }
}
