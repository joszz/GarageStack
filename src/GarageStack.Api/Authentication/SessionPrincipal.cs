using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace GarageStack.Api.Authentication;

/// <summary>
/// Builds the identity that ends up inside the auth cookie. Identity providers hand back
/// anything from a handful of claims to a full group membership list; GarageStack only needs a
/// display name, the subject, and a session id, and every extra claim is carried on every
/// single request because the cookie travels with them.
/// </summary>
internal static class SessionPrincipal
{
    /// <summary>Identifies this sign-in so logout can revoke it server-side.</summary>
    internal const string SessionIdClaimType = "garagestack:sid";

    internal const string SubjectClaimType = "sub";

    /// <summary>The account's session generation the session was signed in under (<see cref="SessionGenerations"/>).</summary>
    internal const string GenerationClaimType = "garagestack:gen";

    /// <summary>The account an API token reads as, set by the token scheme instead of a subject.</summary>
    internal const string AccountKeyClaimType = "garagestack:account";

    // Ordered from most to least human-friendly: providers differ in which of these they send.
    private static readonly string[] DisplayNameClaimTypes =
    [
        "preferred_username",
        "name",
        ClaimTypes.Name,
        "email",
        ClaimTypes.Email,
        SubjectClaimType,
        ClaimTypes.NameIdentifier,
    ];

    internal static ClaimsPrincipal Create(
        string displayName, string? subject, string authenticationType, string sessionId, int generation = 0)
    {
        var identity = new ClaimsIdentity(authenticationType, ClaimTypes.Name, ClaimTypes.Role);
        identity.AddClaim(new Claim(ClaimTypes.Name, displayName));
        identity.AddClaim(new Claim(SessionIdClaimType, sessionId));

        // Left out at 0, which a cookie without the claim also reads as: one claim fewer on every request.
        if (generation > 0)
            identity.AddClaim(new Claim(GenerationClaimType, generation.ToString(CultureInfo.InvariantCulture)));

        if (!string.IsNullOrWhiteSpace(subject))
            identity.AddClaim(new Claim(SubjectClaimType, subject));

        return new ClaimsPrincipal(identity);
    }

    internal static string ResolveDisplayName(ClaimsPrincipal principal)
    {
        foreach (var claimType in DisplayNameClaimTypes)
        {
            var value = principal.FindFirst(claimType)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        return "user";
    }

    /// <summary>The generation a session was signed in under; 0 for a cookie from before generations existed.</summary>
    internal static int ResolveGeneration(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirst(GenerationClaimType)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var generation)
            ? generation
            : 0;

    internal static string? ResolveSubject(ClaimsPrincipal principal) =>
        principal.FindFirst(SubjectClaimType)?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    /// <summary>
    /// Who owns what the server keeps for a session (its settings), or null for a session that
    /// names no subject. The sign-in method is part of it, so a password account and a provider
    /// account that happen to share a name stay apart. Hashed, so the database holds no user name
    /// or email address: the password login's subject is often the MG account's email.
    /// </summary>
    internal static string? ResolveAccountKey(ClaimsPrincipal principal)
    {
        if (principal.FindFirst(AccountKeyClaimType)?.Value is { } tokenAccount)
            return tokenAccount;

        return AccountKeyFor(principal.Identity?.AuthenticationType, ResolveSubject(principal));
    }

    /// <summary>The account key of a sign-in method and subject, before there is a principal to read it from.</summary>
    internal static string? AccountKeyFor(string? method, string? subject) =>
        string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(method)
            ? null
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{method}\n{subject}")));

    internal static string NewSessionId() => Guid.NewGuid().ToString("N");
}
