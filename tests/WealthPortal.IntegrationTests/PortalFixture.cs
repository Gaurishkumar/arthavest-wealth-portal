using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WealthPortal.Infrastructure.Persistence;

namespace WealthPortal.IntegrationTests;

/// <summary>
/// Starts the real application in memory against a brand-new database on the local SQL Server,
/// and drops that database afterwards. Nothing is mocked except the network.
/// </summary>
public class PortalFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "Integration#Test1";
    private readonly string _database = "WealthPortalTest_" + Guid.NewGuid().ToString("N");
    private readonly string _files = Path.Combine(Path.GetTempPath(), "wp-it-" + Guid.NewGuid().ToString("N"));

    public string MailFolder => Path.Combine(_files, "mail");

    protected virtual IReadOnlyDictionary<string, string> ExtraSettings => new Dictionary<string, string>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing"); // so user-secrets and Development settings are not loaded
        builder.UseSetting("ConnectionStrings:Default", ConnectionString(_database));
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting("DataProtection:EncryptionKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("DataProtection:HashKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Seed:DemoPassword", Password);
        builder.UseSetting("Storage:LocalRoot", Path.Combine(_files, "documents"));
        builder.UseSetting("Email:DropFolder", MailFolder);
        builder.UseSetting("Outbox:WorkerEnabled", "false"); // tests run the outbox explicitly
        foreach (var name in new[] { "Auth", "Refresh", "Ticket", "Upload", "Assistant", "Global" })
            builder.UseSetting($"RateLimits:{name}PerMinute", "100000");
        foreach (var (key, value) in ExtraSettings)
            builder.UseSetting(key, value);
    }

    public Task InitializeAsync()
    {
        _ = Server; // forces startup: migrations and seeding
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(ConnectionString("master"));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END";
        await command.ExecuteNonQueryAsync();
        if (Directory.Exists(_files)) Directory.Delete(_files, recursive: true);
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public ApiClient NewClient() => new(CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), // the refresh cookie is Secure
        HandleCookies = true,
    }));

    public async Task<ApiClient> SignedInAsync(string email)
    {
        var client = NewClient();
        await client.LoginAsync(email, Password);
        return client;
    }

    public Task<ApiClient> OfficerAsync() => SignedInAsync("officer@arthavest.test");
    public Task<ApiClient> SecondOfficerAsync() => SignedInAsync("officer2@arthavest.test");
    public Task<ApiClient> AgentAsync() => SignedInAsync("agent@arthavest.test");
    public Task<ApiClient> AdminAsync() => SignedInAsync("admin@arthavest.test");

    /// <summary>A fresh customer per test keeps tests independent of each other.</summary>
    public async Task<ApiClient> NewCustomerAsync(bool withProfile = true)
    {
        var client = NewClient();
        await client.RegisterAsync();
        if (withProfile) await client.SaveProfileAsync();
        return client;
    }

    private static string ConnectionString(string database)
    {
        var overridden = Environment.GetEnvironmentVariable("TEST_SQL_CONNECTION");
        var builder = new SqlConnectionStringBuilder(overridden ?? $"Server=127.0.0.1,14333;User Id=sa;Password={PasswordFromEnvFile()};TrustServerCertificate=True")
        {
            InitialCatalog = database,
        };
        return builder.ConnectionString;
    }

    private static string PasswordFromEnvFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, ".env");
            if (File.Exists(file))
                return File.ReadLines(file).Single(l => l.StartsWith("SQL_SA_PASSWORD=")).Split('=', 2)[1];
        }
        throw new InvalidOperationException("Set TEST_SQL_CONNECTION, or run scripts/setup-dev.ps1 and docker compose up -d.");
    }
}

[CollectionDefinition(Name)]
public class PortalCollection : ICollectionFixture<PortalFixture>
{
    public const string Name = "portal";
}
