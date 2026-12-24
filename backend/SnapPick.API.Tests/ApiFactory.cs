using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SnapPick.BLL.Notifications;
using SnapPick.Common.Entities;
using Testcontainers.PostgreSql;

namespace SnapPick.API.Tests;

// Starts the real API against a throwaway PostgreSQL container, migrated and seeded with the demo data.
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "SnapPick123!";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("snappick_tests")
        .Build();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        _ = Server; // start the host now: migrations and seeding run once for the whole test run
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Seed:DemoData", "true");
        builder.UseSetting("RateLimit:AuthPerMinute", "1000");
        builder.UseSetting("App:PublicUrl", "https://snappick.test");
        // No background sending in tests: tests drain the outbox themselves into a capturing fake.
        builder.UseSetting("Email:Host", "");
        builder.ConfigureServices(services => services.AddSingleton<IEmailSender>(Emails));
    }

    public CapturingEmailSender Emails { get; } = new();

    /// <summary>Sends every pending outbox email through the fake sender (what EmailOutboxJob does every few seconds, in batches).</summary>
    public async Task<int> DrainOutbox()
    {
        var job = Services.GetRequiredService<EmailOutboxJob>();
        int sent, total = 0;
        while ((sent = await job.SendPending(CancellationToken.None)) > 0) total += sent;
        return total;
    }

    /// <summary>Id of a bookable service type by its label code (STD, EXP, ECO, RET).</summary>
    public async Task<int> ServiceId(string code)
    {
        var services = await CreateClient().GetJson("/api/service-types");
        return services.EnumerateArray().First(s => s.GetProperty("code").GetString() == code).GetProperty("pricingRuleId").GetInt32();
    }

    /// <summary>An HTTP client logged in as the given demo account.</summary>
    public async Task<HttpClient> LoginAs(string role, string email)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { role, email, password = Password });
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<JsonElement>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.GetProperty("token").GetString());
        return client;
    }
}

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

public static class HttpExtensions
{
    public static async Task<JsonElement> Json(this HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {res.RequestMessage?.Method} {res.RequestMessage?.RequestUri}: {body}");
        return string.IsNullOrEmpty(body) ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<JsonElement> GetJson(this HttpClient c, string url) => await (await c.GetAsync(url)).Json();

    public static async Task<JsonElement> PostJson(this HttpClient c, string url, object? body = null) =>
        await (await c.PostAsJsonAsync(url, body ?? new { }, ApiFactory.Json)).Json();

    public static async Task<string> ErrorTitle(this HttpResponseMessage res)
    {
        Assert.False(res.IsSuccessStatusCode, $"Expected failure but got {(int)res.StatusCode}");
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("title").GetString() ?? "";
    }
}

public sealed class CapturingEmailSender : IEmailSender
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<EmailMessage> _sent = new();
    public IReadOnlyCollection<EmailMessage> Sent => _sent;

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }
}
