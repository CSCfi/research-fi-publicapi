using System.Diagnostics;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSC.PublicApi.Interface;
using CSC.PublicApi.Service.Models.ResearchDataset;
using CSC.PublicApi.SystemTests.Fixtures;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;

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
            await RunIndexerAsync(stack, connectionString);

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

            using var factory = new DatasetApiFactory(stack.Elastic, stack.Alias);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets"));
            AssertBaseline("dataset-v2", await ReadJsonAsync(client, "/v2/research-datasets"));
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets?organizationId=101"));
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets?organizationName=Testilaboratorio"));
            Assert.Empty((await ReadJsonAsync(client, "/v1/research-datasets?organizationId=999")).AsArray());
            AssertBaseline("dataset-v1", await ReadJsonAsync(client, "/v1/research-datasets-export"));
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

    private async Task RunIndexerAsync(LocalStack stack, string connectionString)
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
            command.Environment[$"IndexNames__{typeof(ResearchDataset).FullName}"] = stack.Alias;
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

    private sealed class DatasetApiFactory(Uri elastic, string alias) : WebApplicationFactory<Program>
    {
        private readonly Dictionary<string, string?> _settings = new()
        {
            ["ElasticSearch:Url"] = elastic.AbsoluteUri,
            ["ElasticSearch:Username"] = "",
            ["ElasticSearch:Password"] = "",
            [$"IndexNames:{typeof(ResearchDataset).FullName}"] = alias,
            ["Keycloak:authority"] = "http://127.0.0.1",
            ["Keycloak:metadataaddress"] = "http://127.0.0.1/.well-known/openid-configuration",
            ["Keycloak:audience"] = "system-test",
            ["Keycloak:requirehttpsmetadata"] = "false",
            ["Serilog:WriteTo:HttpSink:Name"] = "Console"
        };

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
                [new Claim(ClaimTypes.Role, ApiPolicies.PolicyRoleMap[ApiPolicies.ResearchDataset.Read])], SchemeName);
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
