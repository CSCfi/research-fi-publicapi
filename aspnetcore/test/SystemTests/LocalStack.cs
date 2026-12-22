using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Xunit.Abstractions;

namespace CSC.PublicApi.SystemTests;

internal sealed class LocalStack(string runtime, ITestOutputHelper output)
{
    private static readonly string ComposeDirectory = typeof(LocalStack).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "ComposeDirectory").Value!;

    private readonly string _password = ReadPassword();
    public string Project { get; } = $"publicapi-st-{Guid.NewGuid():N}";
    public string Alias => $"{Project}-dataset";
    public Uri Elastic { get; private set; } = null!;

    public async Task<string> StartAsync()
    {
        await ComposeAsync(["up", "-d"], TimeSpan.FromMinutes(8));
        var sqlPort = await PublishedPortAsync("sql", 1433);
        Elastic = new Uri($"http://127.0.0.1:{await PublishedPortAsync("elasticsearch", 9200)}/");
        var connection = new SqlConnectionStringBuilder
        {
            DataSource = $"127.0.0.1,{sqlPort}",
            InitialCatalog = "master",
            UserID = "sa",
            Password = _password,
            TrustServerCertificate = true,
            ConnectTimeout = 3,
            ConnectRetryCount = 0
        };
        var database = Project.Replace('-', '_');
        await Task.WhenAll(WaitForSqlAsync(connection.ConnectionString, database), WaitForElasticAsync());
        connection.InitialCatalog = database;
        return connection.ConnectionString;
    }

    public Task StopAsync() => ComposeAsync(["down", "--volumes"], TimeSpan.FromMinutes(2));

    private async Task<int> PublishedPortAsync(string service, int containerPort)
    {
        var address = (await ComposeAsync(["port", service, containerPort.ToString()], TimeSpan.FromSeconds(20))).Trim();
        const string prefix = "127.0.0.1:";
        if (!address.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(address.AsSpan(prefix.Length), out var port) || port is <= 0 or > 65535)
        {
            throw new InvalidOperationException($"Expected one loopback port for {service}, got '{address}'.");
        }
        return port;
    }

    private async Task WaitForSqlAsync(string connectionString, string database)
    {
        await RetryAsync("SQL Server", async token =>
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')), DB_ID(@database)";
            command.Parameters.AddWithValue("@database", database);
            await using var reader = await command.ExecuteReaderAsync(token);
            if (!await reader.ReadAsync(token) || reader.GetString(0) != Project || !reader.IsDBNull(1))
                throw new InvalidOperationException("Refusing to seed: SQL Server identity does not match the test project or the database already exists.");
        });
    }

    private async Task WaitForElasticAsync()
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = Elastic,
            Timeout = TimeSpan.FromSeconds(5)
        };
        await RetryAsync("Elasticsearch", async token =>
        {
            using var response = await http.GetAsync("_cluster/health?wait_for_status=yellow&timeout=2s", token);
            if (response.StatusCode == HttpStatusCode.RequestTimeout)
                throw new HttpRequestException("Cluster is not ready.");
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (json.RootElement.GetProperty("cluster_name").GetString() != Project)
                throw new InvalidOperationException("Refusing to index: Elasticsearch cluster identity does not match the test project.");
            if (json.RootElement.GetProperty("timed_out").GetBoolean() ||
                json.RootElement.GetProperty("status").GetString() is not ("green" or "yellow"))
                throw new HttpRequestException("Cluster is not ready.");
        });
    }

    private static async Task RetryAsync(string service, Func<CancellationToken, Task> probe)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        Exception? lastError = null;
        while (!timeout.IsCancellationRequested)
        {
            try
            {
                await probe(timeout.Token);
                return;
            }
            catch (Exception ex) when (ex is SqlException or HttpRequestException or OperationCanceledException)
            {
                lastError = ex;
            }

            if (!timeout.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(2), timeout.Token); }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested) { break; }
            }
        }
        throw new TimeoutException($"{service} did not become ready in three minutes.", lastError);
    }

    private Task<string> ComposeAsync(string[] arguments, TimeSpan timeout)
    {
        var command = new ProcessStartInfo(runtime) { WorkingDirectory = ComposeDirectory };
        command.Environment["SYSTEM_TEST_SQL_PASSWORD"] = _password;
        command.Environment["SYSTEM_TEST_PROJECT"] = Project;
        foreach (var argument in new[] { "compose", "-f", "compose.yaml", "-p", Project }.Concat(arguments))
            command.ArgumentList.Add(argument);
        return RunAsync(command, timeout, output, _password);
    }

    internal static async Task<string> RunAsync(
        ProcessStartInfo command, TimeSpan duration, ITestOutputHelper output, string? redact = null,
        bool rejectErrors = false)
    {
        command.UseShellExecute = false;
        command.RedirectStandardOutput = true;
        command.RedirectStandardError = true;
        using var process = Process.Start(command) ?? throw new InvalidOperationException($"Could not start {command.FileName}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(duration);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{command.FileName} did not exit within {duration}.");
        }

        string Clean(string text) => redact is null ? text : text.Replace(redact, "[redacted]", StringComparison.Ordinal);
        var text = Clean(await stdout);
        var errors = Clean(await stderr);
        if (!string.IsNullOrWhiteSpace(text)) output.WriteLine(text);
        if (!string.IsNullOrWhiteSpace(errors)) output.WriteLine(errors);
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{command.FileName} failed (exit {process.ExitCode}). See process output in the test log.");
        if (rejectErrors && (!string.IsNullOrWhiteSpace(errors) ||
            text.Split('\n').Any(line => line.StartsWith("[ERR]", StringComparison.Ordinal) ||
                                         line.StartsWith("[FTL]", StringComparison.Ordinal))))
            throw new InvalidOperationException("The indexer reported errors despite returning exit code 0. See the test log.");
        return text;
    }

    private static string ReadPassword()
    {
        var file = Path.Combine(ComposeDirectory, ".env");
        var password = Environment.GetEnvironmentVariable("SYSTEM_TEST_SQL_PASSWORD");
        if (password is null && File.Exists(file))
            password = File.ReadLines(file).Single(line => line.StartsWith("SYSTEM_TEST_SQL_PASSWORD=", StringComparison.Ordinal))
                ["SYSTEM_TEST_SQL_PASSWORD=".Length..];
        if (password is { Length: < 8 } || password?.StartsWith('<') == true)
            throw new InvalidOperationException("Remove the placeholder .env to generate a password, or set a disposable SQL password.");
        return password ?? $"Aa1!{Guid.NewGuid():N}";
    }
}
