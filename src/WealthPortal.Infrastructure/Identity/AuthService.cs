using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Identity;
using WealthPortal.Domain.Common;
using WealthPortal.Infrastructure.Persistence;

namespace WealthPortal.Infrastructure.Identity;

internal sealed class AuthService(
    AppDbContext db, UserManager<AppUser> users, TokenService tokens, IAuditTrail audit,
    IOptions<JwtOptions> jwt, TimeProvider clock, ILogger<AuthService> logger) : IAuthService
{
    /// <summary>Two browser tabs may refresh at the same moment with the same cookie. That is not theft.</summary>
    private static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(10);

    private static readonly PasswordHasher<AppUser> DummyHasher = new();
    private static readonly string DummyHash = DummyHasher.HashPassword(new AppUser(), "timing-equaliser");

    public async Task<AuthSession> RegisterCustomerAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        if (await users.FindByEmailAsync(email) is not null)
            throw new ConflictException("email_in_use", "An account with this email already exists.");

        var user = await IdentityHelpers.InTransactionAsync(db, async () =>
        {
            var created = new AppUser
            {
                UserName = email,
                Email = email,
                FullName = request.FullName.Trim(),
                IsActive = true,
                CreatedAt = clock.GetUtcNow(),
            };
            IdentityHelpers.ThrowIfFailed(await users.CreateAsync(created, request.Password), "password");
            IdentityHelpers.ThrowIfFailed(await users.AddToRoleAsync(created, Roles.Customer), "role");
            audit.Record("user.registered", nameof(AppUser), created.Id, actorId: created.Id);
            await db.SaveChangesAsync(ct);
            return created;
        }, ct);

        return await StartSessionAsync(user, Roles.Customer, Guid.NewGuid(), ct);
    }

    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            // Spend the same time as a real check, so response time does not reveal which emails exist.
            DummyHasher.VerifyHashedPassword(new AppUser(), DummyHash, request.Password);
            logger.LogInformation("Login failed: unknown account");
            throw InvalidCredentials();
        }

        // Verify before looking at lockout, again so that every path costs the same.
        var passwordOk = await users.CheckPasswordAsync(user, request.Password);
        if (await users.IsLockedOutAsync(user) || !user.IsActive)
        {
            audit.Record("user.login_blocked", nameof(AppUser), user.Id, user.IsActive ? "locked out" : "deactivated");
            await db.SaveChangesAsync(ct);
            throw InvalidCredentials();
        }
        if (!passwordOk)
        {
            await CountFailureAsync(user.Id, ct);
            audit.Record("user.login_failed", nameof(AppUser), user.Id);
            await db.SaveChangesAsync(ct);
            throw InvalidCredentials();
        }

        await ClearFailuresAsync(user.Id, ct);
        audit.Record("user.login", nameof(AppUser), user.Id, actorId: user.Id);
        return await StartSessionAsync(user, await RoleOfAsync(user), Guid.NewGuid(), ct);
    }

    public async Task<AuthSession> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) throw SessionExpired();
        var hash = TokenService.HashRefreshToken(refreshToken);
        var owner = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == hash).Select(t => (Guid?)t.UserId).SingleOrDefaultAsync(ct);
        if (owner is not { } userId) throw SessionExpired();

        // Everything that creates or revokes tokens of a user takes the same lock first. Otherwise a sign-out could
        // revoke the old token while this method is about to insert its successor, and the session would survive.
        var session = await IdentityHelpers.InTransactionAsync<AuthSession?>(db, async () =>
        {
            await IdentityHelpers.LockUserAsync(db, userId, ct);
            var now = clock.GetUtcNow();
            var stored = await db.RefreshTokens.SingleAsync(t => t.TokenHash == hash, ct);
            if (stored.RevokedAt is not null || stored.ExpiresAt <= now) return null;

            if (stored.RotatedAt is { } rotatedAt && now - rotatedAt > RotationGrace)
            {
                // Someone presented a token that was already exchanged: either the user or a thief holds
                // a stolen copy. We cannot tell which, so the whole family is revoked.
                logger.LogWarning("Refresh token reuse detected for user {UserId}", userId);
                await RevokeFamilyAsync(stored.FamilyId, now, ct);
                audit.Record("user.token_reuse_detected", nameof(AppUser), userId);
                await db.SaveChangesAsync(ct);
                return null; // returned, not thrown: the revocation must be committed
            }

            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || !user.IsActive) return null;

            stored.RotatedAt ??= now;
            return await StartSessionAsync(user, await RoleOfAsync(user), stored.FamilyId, ct);
        }, ct);
        return session ?? throw SessionExpired();
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return;
        var hash = TokenService.HashRefreshToken(refreshToken);
        var stored = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) return;
        await IdentityHelpers.InTransactionAsync(db, async () =>
        {
            await IdentityHelpers.LockUserAsync(db, stored.UserId, ct);
            return await RevokeFamilyAsync(stored.FamilyId, clock.GetUtcNow(), ct);
        }, ct);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        // Counted like a failed sign-in, so a stolen access token cannot be used to guess the password.
        var known = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User");
        if (await users.IsLockedOutAsync(known) || !await users.CheckPasswordAsync(known, request.CurrentPassword))
        {
            await CountFailureAsync(userId, ct);
            throw new InputValidationException("currentPassword", "The current password is not correct.");
        }

        // New password, ended sessions and audit entry belong together: all or nothing.
        await IdentityHelpers.InTransactionAsync(db, async () =>
        {
            await IdentityHelpers.LockUserAsync(db, userId, ct);
            var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User");
            IdentityHelpers.ThrowIfFailed(
                await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword), "newPassword");
            await IdentityHelpers.RevokeAllSessionsAsync(db, userId, clock.GetUtcNow(), ct);
            audit.Record("user.password_changed", nameof(AppUser), userId);
            return await db.SaveChangesAsync(ct);
        }, ct);
    }

    /// <summary>
    /// One UPDATE that counts and, at the limit, locks. UserManager.AccessFailedAsync reads, adds and writes back,
    /// so parallel guesses would overwrite each other and count as one.
    /// </summary>
    private Task CountFailureAsync(Guid userId, CancellationToken ct)
    {
        var rules = users.Options.Lockout;
        DateTimeOffset? until = clock.GetUtcNow().Add(rules.DefaultLockoutTimeSpan);
        return db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= rules.MaxFailedAccessAttempts ? until : u.LockoutEnd)
            .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1 >= rules.MaxFailedAccessAttempts ? 0 : u.AccessFailedCount + 1), ct);
    }

    private Task ClearFailuresAsync(Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId && u.AccessFailedCount > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, 0), ct);

    private async Task<AuthSession> StartSessionAsync(AppUser user, string role, Guid familyId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var raw = TokenService.CreateRefreshToken();
        var expires = now.AddDays(jwt.Value.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = TokenService.HashRefreshToken(raw),
            CreatedAt = now,
            ExpiresAt = expires,
        });
        await db.SaveChangesAsync(ct);

        var (accessToken, accessExpires) = tokens.CreateAccessToken(user, role);
        return new AuthSession(
            new AuthResponse(accessToken, accessExpires, new SignedInUser(user.Id, user.FullName, user.Email!, role)),
            raw, expires);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

    private async Task<string> RoleOfAsync(AppUser user) => (await users.GetRolesAsync(user)).Single();

    private static AuthenticationFailedException InvalidCredentials() =>
        new("invalid_credentials", "Email or password is incorrect, or the account is temporarily locked.");

    private static AuthenticationFailedException SessionExpired() =>
        new("session_expired", "Your session has ended. Please sign in again.");
}

internal static class IdentityHelpers
{
    /// <summary>
    /// UserManager saves on its own, so several calls need one explicit transaction to be all-or-nothing.
    /// The execution strategy is required because connection retries are enabled.
    /// </summary>
    public static Task<T> InTransactionAsync<T>(AppDbContext db, Func<Task<T>> work, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await work();
            await transaction.CommitAsync(ct);
            return result;
        });

    /// <summary>Held until the surrounding transaction ends. Serialises token changes of one user only.</summary>
    public static Task LockUserAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT Id FROM AspNetUsers WITH (UPDLOCK, ROWLOCK) WHERE Id = {userId}", ct);

    public static void ThrowIfFailed(IdentityResult result, string field)
    {
        if (result.Succeeded) return;
        if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            throw new ConflictException("email_in_use", "An account with this email already exists.");
        throw new InputValidationException(new Dictionary<string, string[]>
        {
            [field] = result.Errors.Select(e => e.Description).ToArray(),
        });
    }

    public static Task RevokeAllSessionsAsync(AppDbContext db, Guid userId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
}
