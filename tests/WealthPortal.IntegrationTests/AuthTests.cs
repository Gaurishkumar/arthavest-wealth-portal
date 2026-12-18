using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;

namespace WealthPortal.IntegrationTests;

[Collection(PortalCollection.Name)]
public class AuthTests(PortalFixture portal)
{
    [Fact]
    public async Task Register_signs_in_and_sets_a_protected_cookie()
    {
        var client = portal.NewClient();
        var response = await client.PostAsync("auth/register",
            new { fullName = "A B", email = $"{Guid.NewGuid():N}@x.test", password = PortalFixture.Password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("path=/api/v1/auth", cookie);
    }

    [Theory]
    [InlineData("short1A!")]
    [InlineData("alllowercaseletters")]
    [InlineData("NoDigitsOrSymbols")]
    public async Task Weak_passwords_are_refused(string password) =>
        await ApiClient.ExpectError(HttpStatusCode.BadRequest, "validation_failed", portal.NewClient().PostAsync("auth/register",
            new { fullName = "A B", email = $"{Guid.NewGuid():N}@x.test", password }));

    [Fact]
    public async Task Duplicate_email_is_refused()
    {
        var first = await portal.NewCustomerAsync(withProfile: false);
        await ApiClient.ExpectError(HttpStatusCode.Conflict, "email_in_use", portal.NewClient().PostAsync("auth/register",
            new { fullName = "A B", email = first.Email.ToUpperInvariant(), password = PortalFixture.Password }));
    }

    [Fact]
    public async Task Unknown_user_and_wrong_password_give_the_same_answer()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var client = portal.NewClient();
        var unknown = await ApiClient.Expect(HttpStatusCode.Unauthorized, client.PostAsync("auth/login", new { email = "nobody@x.test", password = "Wrong#Password1" }));
        var wrong = await ApiClient.Expect(HttpStatusCode.Unauthorized, client.PostAsync("auth/login", new { email = customer.Email, password = "Wrong#Password1" }));
        Assert.Equal(unknown.GetProperty("detail").GetString(), wrong.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Five_failures_lock_the_account_even_for_the_right_password()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var client = portal.NewClient();
        for (var i = 0; i < 5; i++)
            await client.PostAsync("auth/login", new { email = customer.Email, password = "Wrong#Password1" });
        await ApiClient.ExpectError(HttpStatusCode.Unauthorized, "invalid_credentials",
            client.PostAsync("auth/login", new { email = customer.Email, password = PortalFixture.Password }));
    }

    [Fact]
    public async Task Parallel_wrong_passwords_are_all_counted()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var client = portal.NewClient();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            client.PostAsync("auth/login", new { email = customer.Email, password = "Wrong#Password1" })));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.True(await portal.WithDbAsync(db => db.Users.AnyAsync(u => u.Id == customer.UserId && u.LockoutEnd > DateTimeOffset.UtcNow)));
    }

    [Fact]
    public async Task Valid_email_with_unusual_characters_can_register() =>
        await ApiClient.Expect(HttpStatusCode.Created, portal.NewClient().PostAsync("auth/register",
            new { fullName = "A B", email = $"o'brien+{Guid.NewGuid():N}@x.test", password = PortalFixture.Password }));

    [Fact]
    public async Task Failed_refresh_deletes_the_cookie_and_keeps_security_headers()
    {
        var client = portal.NewClient();
        var response = await client.RefreshAsync();
        await ApiClient.ExpectError(HttpStatusCode.Unauthorized, "session_expired", Task.FromResult(response));
        Assert.Contains("expires=Thu, 01 Jan 1970", response.Headers.GetValues("Set-Cookie").Single());
        var refused = await client.PostAsync("auth/login", new { email = "nobody@x.test", password = "Wrong#Password1" });
        Assert.Equal("nosniff", refused.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.NotEmpty(refused.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task Sign_out_always_wins_against_a_simultaneous_refresh()
    {
        for (var i = 0; i < 5; i++)
        {
            var customer = await portal.NewCustomerAsync(withProfile: false);
            var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
            logout.Headers.Add("X-Requested-With", "wealth-portal");
            await Task.WhenAll(customer.RefreshAsync(), customer.Http.SendAsync(logout), customer.RefreshAsync());
            Assert.Equal(0, await portal.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == customer.UserId && t.RevokedAt == null)));
        }
    }

    [Fact]
    public async Task Guessing_the_current_password_locks_like_a_sign_in()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        for (var i = 0; i < 5; i++)
            await ApiClient.Expect(HttpStatusCode.BadRequest, customer.PostAsync("auth/change-password",
                new { currentPassword = "Wrong#Password1", newPassword = "Another#Passw0rd" }));
        await ApiClient.Expect(HttpStatusCode.BadRequest, customer.PostAsync("auth/change-password",
            new { currentPassword = PortalFixture.Password, newPassword = "Another#Passw0rd" }));
    }

    [Fact]
    public async Task Deactivating_a_user_invalidates_writes_that_loaded_the_user_earlier()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var before = await portal.WithDbAsync(db => db.Users.Where(u => u.Id == customer.UserId).Select(u => u.ConcurrencyStamp).SingleAsync());
        await ApiClient.Expect(HttpStatusCode.NoContent, (await portal.AdminAsync()).PutAsync($"admin/users/{customer.UserId}/active", new { active = false }));
        Assert.NotEqual(before, await portal.WithDbAsync(db => db.Users.Where(u => u.Id == customer.UserId).Select(u => u.ConcurrencyStamp).SingleAsync()));
    }

    [Fact]
    public async Task Refresh_rotates_and_works()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var body = await ApiClient.Expect(HttpStatusCode.OK, customer.RefreshAsync());
        Assert.NotEmpty(body.GetProperty("accessToken").GetString()!);
        await ApiClient.Expect(HttpStatusCode.OK, customer.RefreshAsync());
    }

    [Fact]
    public async Task Refresh_without_custom_header_is_refused()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        await ApiClient.Expect(HttpStatusCode.BadRequest, customer.RefreshAsync(withHeader: false));
    }

    [Fact]
    public async Task Reusing_an_old_refresh_token_ends_every_session_of_the_family()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var first = await customer.RefreshAsync();
        var stolen = first.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        await ApiClient.Expect(HttpStatusCode.OK, customer.RefreshAsync()); // rotates the "stolen" one

        // Move the rotation outside the ten-second grace for parallel tabs.
        await portal.WithDbAsync(db => db.RefreshTokens
            .Where(t => t.UserId == customer.UserId && t.RotatedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RotatedAt, DateTimeOffset.UtcNow.AddMinutes(-1))));

        var thief = portal.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        await ApiClient.ExpectError(HttpStatusCode.Unauthorized, "session_expired", new ApiClient(thief).RefreshAsync(cookie: stolen));
        await ApiClient.ExpectError(HttpStatusCode.Unauthorized, "session_expired", customer.RefreshAsync()); // victim too
    }

    [Fact]
    public async Task Logout_kills_the_refresh_token()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        request.Headers.Add("X-Requested-With", "wealth-portal");
        await ApiClient.Expect(HttpStatusCode.NoContent, customer.Http.SendAsync(request));
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.RefreshAsync());
        Assert.True(await portal.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == customer.UserId).AllAsync(t => t.RevokedAt != null)));
    }

    [Fact]
    public async Task Change_password_requires_the_current_one_and_ends_sessions()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        await ApiClient.Expect(HttpStatusCode.BadRequest, customer.PostAsync("auth/change-password",
            new { currentPassword = "Wrong#Password1", newPassword = "Another#Passw0rd" }));
        await ApiClient.Expect(HttpStatusCode.NoContent, customer.PostAsync("auth/change-password",
            new { currentPassword = PortalFixture.Password, newPassword = "Another#Passw0rd" }));
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.RefreshAsync());
        await customer.LoginAsync(customer.Email, "Another#Passw0rd");
    }

    [Fact]
    public async Task Tampered_or_missing_token_is_401()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        var token = customer.Http.DefaultRequestHeaders.Authorization!.Parameter!;
        customer.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token[..^4] + "AAAA");
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.GetAsync("profile"));
        customer.Http.DefaultRequestHeaders.Authorization = null;
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.GetAsync("profile"));
    }

    [Fact]
    public async Task Deactivated_user_loses_access_at_once_even_with_a_valid_token()
    {
        var customer = await portal.NewCustomerAsync();
        var admin = await portal.AdminAsync();
        await ApiClient.Expect(HttpStatusCode.NoContent, admin.PutAsync($"admin/users/{customer.UserId}/active", new { active = false }));
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.GetAsync("profile"));
        await ApiClient.Expect(HttpStatusCode.Unauthorized, customer.RefreshAsync());
        await ApiClient.ExpectError(HttpStatusCode.Unauthorized, "invalid_credentials",
            portal.NewClient().PostAsync("auth/login", new { email = customer.Email, password = PortalFixture.Password }));
    }

    [Fact]
    public async Task Admin_creates_staff_but_not_customers_and_cannot_deactivate_self()
    {
        var admin = await portal.AdminAsync();
        var email = $"{Guid.NewGuid():N}@x.test";
        await ApiClient.Expect(HttpStatusCode.Created, admin.PostAsync("admin/users",
            new { fullName = "New Agent", email, password = PortalFixture.Password, role = "SupportAgent" }));
        await portal.SignedInAsync(email);
        await ApiClient.Expect(HttpStatusCode.BadRequest, admin.PostAsync("admin/users",
            new { fullName = "X Y", email = $"{Guid.NewGuid():N}@x.test", password = PortalFixture.Password, role = "Customer" }));
        await ApiClient.ExpectError(HttpStatusCode.UnprocessableEntity, "cannot_deactivate_self",
            admin.PutAsync($"admin/users/{admin.UserId}/active", new { active = false }));
    }
}
