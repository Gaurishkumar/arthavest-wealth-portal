using Microsoft.AspNetCore.Identity;

namespace WealthPortal.Infrastructure.Identity;

/// <summary>Adds our columns to the ASP.NET Core Identity user. Guid keys cannot be guessed or enumerated.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One refresh token. Only the hash is stored. Tokens created by rotating one another share a
/// <see cref="FamilyId"/>, which identifies one sign-in on one device.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set when exchanged for a newer token.</summary>
    public DateTimeOffset? RotatedAt { get; set; }

    /// <summary>Set on sign-out, password change or detected theft.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}
