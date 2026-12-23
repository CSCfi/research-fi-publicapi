using System.Diagnostics;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AutoMapper;
using CSC.PublicApi.DatabaseContext;
using CSC.PublicApi.Interface;
using CSC.PublicApi.Repositories;
using CSC.PublicApi.Repositories.Maps;
using CSC.PublicApi.Service.Models.ResearchDataset;
using CSC.PublicApi.SystemTests.Fixtures;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;
using InfrastructureModel = CSC.PublicApi.Service.Models.Infrastructure.Infrastructure;
using InfrastructureServiceModel = CSC.PublicApi.Service.Models.Infrastructure.Service;
using PublicationModel = CSC.PublicApi.Service.Models.Publication.Publication;

namespace CSC.PublicApi.SystemTests;

public sealed class DatasetSystemTest(ITestOutputHelper output)
{
    [LocalSystemFact]
    public async Task DatasetFlowsFromSqlThroughIndexerToBothApiVersions()
    {
        var runtime = Environment.GetEnvironmentVariable("SYSTEM_TEST_RUNTIME");
        if (runtime is not ("docker" or "podman"))
            throw new InvalidOperationException("Set SYSTEM_TEST_RUNTIME to docker or podman.");

        var stack = new LocalStack(runtime, output);
        var keepStack = Environment.GetEnvironmentVariable("SYSTEM_TEST_KEEP_STACK") == "1";
        output.WriteLine($"Compose project: {stack.Project}");
        Exception? failure = null;
        try
        {
            var connectionString = await stack.StartAsync();
            await DatasetFixture.SeedAsync(connectionString);
            Assert.Empty(await DatasetFixture.FindLegacyBridgeMismatchesAsync(connectionString));
            var indexAliases = CreateIndexAliases(stack);
            await RunIndexerAsync(stack, connectionString, indexAliases);

            using var elastic = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                BaseAddress = stack.Elastic,
                Timeout = TimeSpan.FromSeconds(30)
            };
            var aliases = await ReadJsonAsync(elastic, $"_alias/{stack.Alias}");
            var backingIndex = Assert.Single(aliases.AsObject());
            Assert.StartsWith(stack.Alias + "_", backingIndex.Key);
            Assert.NotNull(backingIndex.Value?["aliases"]?[stack.Alias]);
            using var refresh = await elastic.PostAsync($"{stack.Alias}/_refresh", null);
            refresh.EnsureSuccessStatusCode();
            var hits = (await ReadJsonAsync(elastic, $"{stack.Alias}/_search?size=2&track_total_hits=true"))["hits"]!;
            Assert.Equal(1, hits["total"]!["value"]!.GetValue<int>());
            var hit = Assert.Single(hits["hits"]!.AsArray());
            Assert.Equal("synthetic-dataset", hit!["_id"]!.GetValue<string>());
            AssertBaseline("dataset-source", hit["_source"]!);

            await AssertIndexSourceBaselineAsync(elastic, indexAliases[typeof(PublicationModel).FullName!],
                "publication-source", 3);
            await AssertIndexSourceBaselineAsync(elastic, indexAliases[typeof(InfrastructureModel).FullName!],
                "infrastructure-source", 1);
            await AssertIndexSourceBaselineAsync(elastic, indexAliases[typeof(InfrastructureServiceModel).FullName!],
                "service-source", 1);

            using var factory = new DatasetApiFactory(stack.Elastic, indexAliases);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets"));
            AssertBaseline("dataset-v2", await ReadJsonAsync(client, "/v2/research-datasets"));
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets?organizationId=101"));
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets?organizationId=102"));
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets?organizationName=Testiryhma"));
            Assert.Empty((await ReadJsonAsync(client, "/v1/research-datasets?organizationId=999")).AsArray());
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets-export"));
            AssertBaseline("publication-v1", await ReadJsonAsync(client, "/v1/publications"));
            AssertBaseline("infrastructure-v1", await ReadJsonAsync(client, "/v1/infrastructures"));
            AssertBaseline("service-v1", await ReadJsonAsync(client, "/v1/infrastructures/services"));
            AssertBaseline("publication-export-v1", await ReadJsonAsync(client, "/v1/publications-export"));
            AssertBaseline("infrastructure-export-v1", await ReadJsonAsync(client, "/v1/infrastructures-export"));

            var organizationFilteredPublications = await ReadJsonAsync(client, "/v1/publications?organizationId=ORG-101");
            Assert.Collection(organizationFilteredPublications.AsArray(), publication =>
                Assert.Equal("synthetic-publication-2", publication!["id"]!.GetValue<string>()));
            var unitFilteredPublications = await ReadJsonAsync(client, "/v1/publications?organizationUnitId=UNIT-102");
            Assert.Collection(unitFilteredPublications.AsArray(), publication =>
                Assert.Equal("synthetic-publication-2", publication!["id"]!.GetValue<string>()));
            Assert.Empty((await ReadJsonAsync(client, "/v1/publications?organizationUnitId=UNIT-999")).AsArray());

            var acronymFilteredInfrastructures = await ReadJsonAsync(client, "/v1/infrastructures?infraAcronym=STI");
            Assert.Equal("STI", Assert.Single(acronymFilteredInfrastructures.AsArray())!["infraAcronym"]!.GetValue<string>());

            await DatasetFixture.SeedBridgeOnlyRepositoryCasesAsync(connectionString);
            Assert.Empty(await DatasetFixture.FindLegacyBridgeMismatchesAsync(connectionString));
            await AssertBridgeOnlyContributionsAsync(connectionString);
            await AssertBridgeRepositoryReadsAsync(connectionString);
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            if (keepStack)
            {
                output.WriteLine($"Retained {stack.Project}; use the scoped teardown in the README.");
            }
            else
            {
                try { await stack.StopAsync(); }
                catch (Exception cleanupError) when (failure is not null)
                {
                    throw new AggregateException("The system test and Compose teardown both failed.", failure, cleanupError);
                }
            }
        }
    }

    private static async Task AssertBridgeOnlyContributionsAsync(string connectionString)
    {
        var (sql, rows) = await DatasetFixture.ResolveBridgeOnlyContributionsAsync(connectionString);
        Assert.Contains("fact_organization_general", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Collection(rows,
            row =>
            {
                Assert.Equal(302, row.BridgeId);
                Assert.Equal(301, row.ParentBridgeId);
                Assert.Equal("ORG-102", row.RecognizedId);
                Assert.Null(row.IdentifierlessName);
                Assert.Equal("ORG-101", row.ParentRecognizedId);
                Assert.Null(row.ParentIdentifierlessName);
            },
            row =>
            {
                Assert.Equal(304, row.BridgeId);
                Assert.Equal(303, row.ParentBridgeId);
                Assert.Null(row.RecognizedId);
                Assert.Equal("Test Identifierless Unit", row.IdentifierlessName);
                Assert.Null(row.ParentRecognizedId);
                Assert.Equal("Test Laboratory", row.ParentIdentifierlessName);
            });
    }

    private static async Task AssertBridgeRepositoryReadsAsync(string connectionString)
    {
        var mapperConfiguration = new MapperConfiguration(configuration =>
            configuration.AddMaps(typeof(ResearchDatasetProfile).Assembly));
        var mapper = mapperConfiguration.CreateMapper();
        using var organizationCache = new MemoryCache(new MemoryCacheOptions());
        var sqlCapture = new SqlCaptureInterceptor();
        await using var db = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseSqlServer(connectionString, options => options.CommandTimeout(60))
            .AddInterceptors(sqlCapture)
            .Options);

        var organizationRepository = new OrganizationCacheRepository(db, mapper);
        foreach (var organization in await organizationRepository.GetAllAsync())
            organizationCache.Set(MemoryCacheKeys.OrganizationById(organization.Id), organization);

        var datasetRepository = new ResearchDatasetIndexRepository(db, mapper, organizationCache);
        var datasetQuery = ((IIndexRepository<ResearchDataset>)datasetRepository).GetAll();
        sqlCapture.Clear();
        var datasets = await datasetQuery.ToListAsync();
        AssertSqlUsesOrganizationBridge(sqlCapture);
        var dataset = Assert.Single(datasets, item => item.DatabaseId == 701);
        datasetRepository.PerformInMemoryOperation(dataset);

        var publicationRepository = new PublicationIndexRepository(db, mapper, organizationCache);
        var publicationQuery = ((IIndexRepository<PublicationModel>)publicationRepository).GetAll();
        sqlCapture.Clear();
        var publications = await publicationQuery.ToListAsync();
        AssertSqlUsesOrganizationBridge(sqlCapture);
        var publication = Assert.Single(publications, item => item.Id == "synthetic-publication-4");
        publicationRepository.PerformInMemoryOperation(publication);

        var infrastructureRepository = new InfrastructureIndexRepository(db, mapper, organizationCache);
        var infrastructureQuery = ((IIndexRepository<InfrastructureModel>)infrastructureRepository).GetAll();
        sqlCapture.Clear();
        var infrastructures = await infrastructureQuery.ToListAsync();
        AssertSqlUsesOrganizationBridge(sqlCapture);
        var infrastructure = Assert.Single(infrastructures, item => item.ExportSortId == 1002);
        infrastructureRepository.PerformInMemoryOperation(infrastructure);

        var serviceRepository = new InfrastructureServiceIndexRepository(db, mapper, organizationCache);
        var serviceQuery = ((IIndexRepository<InfrastructureServiceModel>)serviceRepository).GetAll();
        var services = await serviceQuery.ToListAsync();
        var service = Assert.Single(services, item => item.ExportSortId == 1102);
        sqlCapture.Clear();
        serviceRepository.PerformInMemoryOperation(service);
        AssertSqlUsesOrganizationBridge(sqlCapture);

        Assert.Single(dataset.Contributors!,
            contributor => contributor.Organization?.Id == "102" && contributor.Role?.NameEn == "Coauthor");
        var datasetIdentifierlessUnderRecognized = Assert.Single(dataset.Contributors!,
            contributor => contributor.Organization?.Id == "102" && contributor.Role?.NameEn == "Creator");
        Assert.Equal("Test Unit", datasetIdentifierlessUnderRecognized.Organization!.NameEn);
        var datasetIdentifierlessRoot = Assert.Single(dataset.Contributors!,
            contributor => contributor.Organization?.NameEn == "Test Research Group");
        Assert.Null(datasetIdentifierlessRoot.Organization!.Id);
        Assert.DoesNotContain(dataset.Contributors!, contributor => contributor.Organization?.NameEn == "Test Laboratory");
        var datasetIdentifierlessChild = Assert.Single(dataset.Contributors!,
            contributor => contributor.Organization?.NameEn == "Test Identifierless Unit");
        Assert.Equal("Contributor", datasetIdentifierlessChild.Role?.NameEn);

        var mainOrganization = Assert.Single(publication.Organizations!);
        Assert.Equal("ORG-101", mainOrganization.Id);
        Assert.Equal("UNIT-102", Assert.Single(mainOrganization.Units!).Id);
        var author = Assert.Single(publication.Authors!);
        var authorOrganization = Assert.Single(author.Organizations!);
        Assert.Equal("ORG-101", authorOrganization.Id);
        Assert.Equal("UNIT-102", Assert.Single(authorOrganization.UnitIds!));
        Assert.Equal("synthetic-publication-5", Assert.Single(publication.OrgPublicationIDs!));
        Assert.Equal("ORG-102",
            Assert.Single(publication.OrganizationPartsOfCoPublication!).Organization!.Id);

        var infrastructureParticipant = Assert.Single(infrastructure.InfraParticipatingOrganizations!);
        Assert.Equal("Test Unit", infrastructureParticipant.OrganizationName!.En);
        var serviceParticipant = Assert.Single(service.IsPartOfInfrastructure!.InfraParticipatingOrganizations!);
        Assert.Equal("Test Unit", serviceParticipant.OrganizationName!.En);

    }

    private static void AssertSqlUsesOrganizationBridge(SqlCaptureInterceptor sqlCapture) =>
        Assert.Contains("fact_organization_general", string.Join(Environment.NewLine, sqlCapture.Commands),
            StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> CreateIndexAliases(LocalStack stack) => new()
    {
        [typeof(ResearchDataset).FullName!] = stack.Alias,
        [typeof(PublicationModel).FullName!] = $"{stack.Project}-publication",
        [typeof(InfrastructureModel).FullName!] = $"{stack.Project}-infrastructure",
        [typeof(InfrastructureServiceModel).FullName!] = $"{stack.Project}-service"
    };

    private async Task AssertIndexSourceBaselineAsync(HttpClient elastic, string alias, string baseline, int count)
    {
        using var refresh = await elastic.PostAsync($"{alias}/_refresh", null);
        refresh.EnsureSuccessStatusCode();
        var hits = (await ReadJsonAsync(elastic, $"{alias}/_search?size=100&track_total_hits=true"))["hits"]!;
        Assert.Equal(count, hits["total"]!["value"]!.GetValue<int>());

        var actualDocuments = hits["hits"]!.AsArray()
            .ToDictionary(hit => GetStableDocumentId(hit!["_source"]!), hit => hit!["_source"]!.DeepClone());
        var expectedDocuments = JsonNode.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Baselines", baseline + ".json")))!.AsObject();
        Assert.Equal(expectedDocuments.Select(document => document.Key).OrderBy(key => key),
            actualDocuments.Keys.OrderBy(key => key));
        foreach (var expected in expectedDocuments)
            Assert.True(JsonNode.DeepEquals(expected.Value, actualDocuments[expected.Key]),
                $"Baseline {baseline} differs for document {expected.Key}.\nExpected: {expected.Value}\nActual: {actualDocuments[expected.Key]}");
    }

    private static string GetStableDocumentId(JsonNode source)
    {
        if (source["Id"] is JsonValue id &&
            id.TryGetValue<string>(out var applicationId) &&
            !string.IsNullOrWhiteSpace(applicationId))
            return applicationId;

        if (source["ExportSortId"] is JsonValue exportSortId && exportSortId.TryGetValue<int>(out var sortId))
            return sortId.ToString(CultureInfo.InvariantCulture);

        throw new InvalidOperationException("Indexed document has no stable application ID.");
    }

    private async Task RunIndexerAsync(LocalStack stack, string connectionString, IReadOnlyDictionary<string, string> aliases)
    {
        var indexerPath = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "indexer-path.txt"))).Trim();
        var scratch = Directory.CreateTempSubdirectory("publicapi-system-test-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(scratch.FullName, "appsettings.json"), """
                {
                  "QueryTimeout": "60",
                  "Serilog": {
                    "MinimumLevel": { "Default": "Information", "Override": { "Microsoft": "Warning" } },
                    "WriteTo": [{ "Name": "Console", "Args": { "outputTemplate": "[{Level:u3}] {Message:lj}{NewLine}{Exception}" } }]
                  }
                }
                """);
            var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
            var command = new ProcessStartInfo(dotnet) { WorkingDirectory = scratch.FullName };
            command.Environment.Clear();
            foreach (var key in new[] { "PATH", "SystemRoot", "WINDIR", "TMP", "TEMP", "TMPDIR", "DOTNET_ROOT" })
            {
                if (Environment.GetEnvironmentVariable(key) is { } value)
                    command.Environment[key] = value;
            }
            command.Environment["HOME"] = scratch.FullName;
            command.Environment["APPDATA"] = scratch.FullName;
            command.Environment["DOTNET_ENVIRONMENT"] = "SystemTest";
            command.Environment["dbconnectionstring"] = connectionString;
            command.Environment["ElasticSearch__Url"] = stack.Elastic.AbsoluteUri;
            foreach (var (typeName, alias) in aliases)
                command.Environment[$"IndexNames__{typeName}"] = alias;
            command.ArgumentList.Add(indexerPath);
            await LocalStack.RunAsync(command, TimeSpan.FromMinutes(3), output,
                redact: new SqlConnectionStringBuilder(connectionString).Password, rejectErrors: true);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private static async Task<JsonNode> ReadJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{path} returned {(int)response.StatusCode}: {body}");
        var json = JsonNode.Parse(body);
        Assert.NotNull(json);
        return json;
    }

    private static void AssertBaseline(string name, JsonNode actual)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Baselines", name + ".json");
        var expected = JsonNode.Parse(File.ReadAllText(path));
        Assert.True(JsonNode.DeepEquals(expected, actual), $"Baseline {name} differs.\nExpected: {expected}\nActual: {actual}");
    }

    private sealed class SqlCaptureInterceptor : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _commands = new();

        public IReadOnlyCollection<string> Commands => _commands.ToArray();

        public void Clear() => _commands.Clear();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            _commands.Enqueue(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            _commands.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class DatasetApiFactory : WebApplicationFactory<Program>
    {
        private readonly Dictionary<string, string?> _settings;

        public DatasetApiFactory(Uri elastic, IReadOnlyDictionary<string, string> aliases)
        {
            _settings = new Dictionary<string, string?>
            {
                ["ElasticSearch:Url"] = elastic.AbsoluteUri,
                ["ElasticSearch:Username"] = "",
                ["ElasticSearch:Password"] = "",
                ["Keycloak:authority"] = "http://127.0.0.1",
                ["Keycloak:metadataaddress"] = "http://127.0.0.1/.well-known/openid-configuration",
                ["Keycloak:audience"] = "system-test",
                ["Keycloak:requirehttpsmetadata"] = "false",
                ["Serilog:WriteTo:HttpSink:Name"] = "Console"
            };
            foreach (var (typeName, alias) in aliases)
                _settings[$"IndexNames:{typeName}"] = alias;
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // The minimal host reads startup settings before ConfigureAppConfiguration runs.
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(_settings));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("SystemTest");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.Sources.Clear();
                config.AddInMemoryCollection(_settings);
            });
            builder.ConfigureTestServices(services => services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DatasetAuthHandler.SchemeName;
                options.DefaultChallengeScheme = DatasetAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, DatasetAuthHandler>(DatasetAuthHandler.SchemeName, _ => { }));
        }
    }

    private sealed class DatasetAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "SystemTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.Role, ApiPolicies.PolicyRoleMap[ApiPolicies.ResearchDataset.Read]),
                    new Claim(ClaimTypes.Role, ApiPolicies.PolicyRoleMap[ApiPolicies.Publication.Read]),
                    new Claim(ClaimTypes.Role, ApiPolicies.PolicyRoleMap[ApiPolicies.Infrastructure.Read])
                ], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}

public sealed class LocalSystemFactAttribute : FactAttribute
{
    public LocalSystemFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SYSTEM_TEST_RUNTIME")))
            Skip = "Opt in with SYSTEM_TEST_RUNTIME=docker or podman.";
    }
}
