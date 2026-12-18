using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace WealthPortal.IntegrationTests;

/// <summary>Thin helper so tests read as steps. Works with raw JSON, exactly as the browser sees it.</summary>
public sealed class ApiClient(HttpClient http)
{
    private static int _counter;
    public static readonly byte[] Pdf = "%PDF-1.4 test document"u8.ToArray();

    public HttpClient Http => http;
    public string Email { get; private set; } = "";
    public Guid UserId { get; private set; }

    public async Task RegisterAsync()
    {
        Email = $"user{Interlocked.Increment(ref _counter)}-{Guid.NewGuid():N}@arthavest.test";
        var body = await Expect(HttpStatusCode.Created, PostAsync("auth/register",
            new { fullName = "Test Person", email = Email, password = PortalFixture.Password }));
        UseToken(body);
    }

    public async Task LoginAsync(string email, string password)
    {
        Email = email;
        UseToken(await Expect(HttpStatusCode.OK, PostAsync("auth/login", new { email, password })));
    }

    private void UseToken(JsonElement body)
    {
        UserId = body.GetProperty("user").GetProperty("id").GetGuid();
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
    }

    public static object Profile(string? pan = null, decimal income = 900_000, string fullName = "Test Person") => new
    {
        fullName,
        dateOfBirth = "1992-03-04",
        phoneNumber = "9876543210",
        taxId = pan == "" ? null : pan ?? RandomPan(),
        addressLine = "1 Road",
        city = "Pune",
        state = "Maharashtra",
        postalCode = "411001",
        employmentType = "Salaried",
        annualIncome = income,
        riskAppetite = "Moderate",
    };

    public static string RandomPan()
    {
        var letters = new string(Enumerable.Range(0, 5).Select(_ => (char)('A' + Random.Shared.Next(26))).ToArray());
        return $"{letters}{Random.Shared.Next(1000, 9999)}Z";
    }

    public async Task SaveProfileAsync() => await Expect(HttpStatusCode.OK, PutAsync("profile", Profile()));

    public async Task<JsonElement> ProductAsync(string code) =>
        (await GetOkAsync("products")).EnumerateArray().Single(p => p.GetProperty("code").GetString() == code);

    public Task<HttpResponseMessage> UploadAsync(string type, byte[]? bytes = null, string fileName = "proof.pdf")
    {
        var content = new ByteArrayContent(bytes ?? Pdf);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return http.PostAsync("/api/v1/documents", new MultipartFormDataContent
        {
            { new StringContent(type), "type" },
            { content, "file", fileName },
        });
    }

    public async Task<JsonElement> CreateApplicationAsync(string code = "FD-SECURE", decimal amount = 50_000, int? tenure = 12)
    {
        var product = await ProductAsync(code);
        return await Expect(HttpStatusCode.Created, PostAsync("applications",
            new { productId = product.GetProperty("id").GetGuid(), amount, tenureMonths = tenure, purpose = "Testing" }));
    }

    public async Task<Guid> SubmittedApplicationAsync()
    {
        await Expect(HttpStatusCode.Created, UploadAsync("IdentityProof"));
        await Expect(HttpStatusCode.Created, UploadAsync("AddressProof"));
        var id = (await CreateApplicationAsync()).GetProperty("id").GetGuid();
        await Expect(HttpStatusCode.OK, PostAsync($"applications/{id}/submit"));
        return id;
    }

    public async Task<JsonElement> GetOkAsync(string path) => await Expect(HttpStatusCode.OK, GetAsync(path));

    public Task<HttpResponseMessage> GetAsync(string path) => http.GetAsync("/api/v1/" + path);
    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) => http.PostAsJsonAsync("/api/v1/" + path, body ?? new { });
    public Task<HttpResponseMessage> PutAsync(string path, object body) => http.PutAsJsonAsync("/api/v1/" + path, body);

    public Task<HttpResponseMessage> RefreshAsync(bool withHeader = true, string? cookie = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        if (withHeader) request.Headers.Add("X-Requested-With", "wealth-portal");
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        return http.SendAsync(request);
    }

    public static async Task<JsonElement> Expect(HttpStatusCode status, Task<HttpResponseMessage> call)
    {
        var response = await call;
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {status} but got {response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement;
    }

    public static async Task ExpectError(HttpStatusCode status, string code, Task<HttpResponseMessage> call)
    {
        var body = await Expect(status, call);
        Assert.Equal(code, body.GetProperty("errorCode").GetString());
    }
}
