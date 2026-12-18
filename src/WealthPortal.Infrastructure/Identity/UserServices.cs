using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Identity;
using WealthPortal.Domain.Common;
using WealthPortal.Infrastructure.Persistence;

namespace WealthPortal.Infrastructure.Identity;

internal sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        // One query for all names on a page, instead of one per row (the N+1 problem).
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        if (wanted.Count == 0) return new Dictionary<Guid, UserSummary>();
        return await db.Users.AsNoTracking()
            .Where(u => wanted.Contains(u.Id))
            .Select(u => new UserSummary(u.Id, u.FullName, u.Email!, u.IsActive))
            .ToDictionaryAsync(u => u.Id, ct);
    }

    public async Task SetFullNameAsync(Guid id, string fullName, CancellationToken ct) =>
        (await db.Users.SingleAsync(u => u.Id == id, ct)).FullName = fullName;
}

/// <summary>
/// A JWT stays valid until it expires, even after the account is deactivated. This check closes that gap
/// to at most 30 seconds, at the cost of one small query per user per 30 seconds.
/// </summary>
public sealed class ActiveUserCheck(AppDbContext db, IMemoryCache cache)
{
    public Task<bool> IsActiveAsync(Guid userId, CancellationToken ct) =>
        cache.GetOrCreateAsync($"active:{userId}", entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            return db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct);
        });
}

internal sealed class UserAdministration(
    AppDbContext db, UserManager<AppUser> users, IAuditTrail audit, ICurrentUser current,
    IMemoryCache cache, TimeProvider clock) : IUserAdministration
{
    public async Task<PagedResult<UserListItem>> ListAsync(
        string? role, string? search, int page, int pageSize, CancellationToken ct)
    {
        var query =
            from u in db.Users.AsNoTracking()
            join ur in db.UserRoles on u.Id equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            select new { u, Role = r.Name! };
        if (!string.IsNullOrWhiteSpace(role)) query = query.Where(x => x.Role == role);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.u.FullName.Contains(term) || x.u.Email!.Contains(term));
        }
        return await query.OrderBy(x => x.u.FullName).ThenBy(x => x.u.Id)
            .Select(x => new UserListItem(x.u.Id, x.u.FullName, x.u.Email!, x.Role, x.u.IsActive, x.u.CreatedAt))
            .ToPagedAsync(page, pageSize, ct);
    }

    public async Task<UserListItem> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct)
    {
        if (!Roles.Staff.Contains(request.Role))
            throw new InputValidationException("role", $"Role must be one of: {string.Join(", ", Roles.Staff)}.");

        return await IdentityHelpers.InTransactionAsync(db, async () =>
        {
            var user = new AppUser
            {
                UserName = request.Email.Trim(),
                Email = request.Email.Trim(),
                FullName = request.FullName.Trim(),
                IsActive = true,
                CreatedAt = clock.GetUtcNow(),
            };
            IdentityHelpers.ThrowIfFailed(await users.CreateAsync(user, request.Password), "password");
            IdentityHelpers.ThrowIfFailed(await users.AddToRoleAsync(user, request.Role), "role");
            audit.Record("user.staff_created", nameof(AppUser), user.Id, request.Role);
            await db.SaveChangesAsync(ct);
            return new UserListItem(user.Id, user.FullName, user.Email!, request.Role, true, user.CreatedAt);
        }, ct);
    }

    public async Task SetActiveAsync(Guid userId, bool active, CancellationToken ct)
    {
        // Also prevents the last administrator from locking everyone out by accident.
        if (userId == current.Id && !active)
            throw new DomainException("cannot_deactivate_self", "You cannot deactivate your own account.");

        await IdentityHelpers.InTransactionAsync(db, async () =>
        {
            await IdentityHelpers.LockUserAsync(db, userId, ct);
            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User");
            user.IsActive = active;
            // Identity checks this stamp before it writes a user. Without a new one, a sign-in that loaded the
            // user a moment earlier could write the old IsActive back.
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            if (!active) await IdentityHelpers.RevokeAllSessionsAsync(db, userId, clock.GetUtcNow(), ct);
            audit.Record(active ? "user.activated" : "user.deactivated", nameof(AppUser), userId);
            return await db.SaveChangesAsync(ct);
        }, ct);
        cache.Remove($"active:{userId}");
    }
}
