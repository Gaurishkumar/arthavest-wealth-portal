using System.ComponentModel.DataAnnotations;
using WealthPortal.Application.Common;

namespace WealthPortal.Application.Identity;

public sealed record RegisterRequest(
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record ChangePasswordRequest(
    [Required, StringLength(128)] string CurrentPassword,
    [Required, StringLength(128)] string NewPassword);

public sealed record CreateStaffRequest(
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password,
    [Required] string Role);

public sealed record SignedInUser(Guid Id, string FullName, string Email, string Role);

/// <summary>What the browser receives as JSON. The refresh token travels only as a cookie.</summary>
public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, SignedInUser User);

public sealed record AuthSession(AuthResponse Response, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public sealed record UserListItem(
    Guid Id, string FullName, string Email, string Role, bool IsActive, DateTimeOffset CreatedAt);

public interface IAuthService
{
    Task<AuthSession> RegisterCustomerAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<AuthSession> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct);
}

public interface IUserAdministration
{
    Task<PagedResult<UserListItem>> ListAsync(string? role, string? search, int page, int pageSize, CancellationToken ct);
    Task<UserListItem> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct);
    Task SetActiveAsync(Guid userId, bool active, CancellationToken ct);
}
