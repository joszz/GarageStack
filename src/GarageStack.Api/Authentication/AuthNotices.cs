namespace GarageStack.Api.Authentication;

/// <summary>A weakness in how sign-in is set up: a code the account dialog explains, and the startup log's warning.</summary>
internal sealed record AuthNotice(string Code, string LogWarning);

/// <summary>
/// The sign-in setups worth a warning. One list for the startup log and for the account dialog
/// (through /api/auth/me), so the two never disagree about what is wrong.
/// </summary>
internal static class AuthNotices
{
    internal const string SharedMgPassword = "sharedMgPassword";
    internal const string OidcOpenAccess = "oidcOpenAccess";
    internal const string PasswordLoginAlongsideOidc = "passwordLoginAlongsideOidc";

    internal static IReadOnlyList<AuthNotice> For(OidcOptions oidc, PasswordLoginOptions passwordLogin)
    {
        var notices = new List<AuthNotice>();

        if (oidc.Enabled && !oidc.HasAccessRestrictions)
            notices.Add(new(OidcOpenAccess,
                "OIDC_ALLOWED_GROUPS and OIDC_ALLOWED_EMAILS are both empty -- every account your provider " +
                "accepts can sign in to GarageStack and control the car. Restrict access at the provider, " +
                "or set one of these variables."));

        if (oidc.Enabled && passwordLogin.Enabled)
            notices.Add(new(PasswordLoginAlongsideOidc,
                "The built-in password login is enabled alongside OIDC (AUTH_PASSWORD_LOGIN_ENABLED=true). " +
                "It is a second way in that your identity provider knows nothing about -- give it a strong, " +
                "dedicated password via AUTH_USERNAME/AUTH_PASSWORD."));

        if (passwordLogin.SharedPasswordWarning() is { } shared)
            notices.Add(new(SharedMgPassword, shared));

        return notices;
    }
}
