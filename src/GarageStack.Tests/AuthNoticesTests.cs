using GarageStack.Api.Authentication;
using Microsoft.Extensions.Configuration;

namespace GarageStack.Tests;

public class AuthNoticesTests
{
    private static PasswordLoginOptions PasswordLogin(bool oidcEnabled, params (string Key, string Value)[] settings) =>
        PasswordLoginOptions.Resolve(
            new ConfigurationBuilder()
                .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
                .Build(),
            oidcEnabled);

    private static readonly OidcOptions NoProvider = new();

    private static OidcOptions Provider(string? allowedGroups = null) =>
        new() { Authority = "https://id.example.com", ClientId = "garagestack", AllowedGroups = allowedGroups };

    private static IEnumerable<string> Codes(OidcOptions oidc, PasswordLoginOptions passwordLogin) =>
        AuthNotices.For(oidc, passwordLogin).Select(n => n.Code);

    [Fact]
    public void For_APasswordLoginOfItsOwn_HasNone()
    {
        var passwordLogin = PasswordLogin(false, ("Auth:Username", "garage"), ("Auth:Password", "garage-secret"));

        Assert.Empty(Codes(NoProvider, passwordLogin));
    }

    [Fact]
    public void For_APasswordLoginOnTheMgPassword_WarnsOfTheSharedPassword()
    {
        var passwordLogin = PasswordLogin(false, ("SAIC_USER", "mg@example.com"), ("SAIC_PASSWORD", "mg-secret"));

        var notice = Assert.Single(AuthNotices.For(NoProvider, passwordLogin));
        Assert.Equal(AuthNotices.SharedMgPassword, notice.Code);
        Assert.Equal(passwordLogin.SharedPasswordWarning(), notice.LogWarning);
    }

    [Fact]
    public void For_AProviderLettingEveryAccountIn_WarnsOfOpenAccess()
    {
        Assert.Equal([AuthNotices.OidcOpenAccess], Codes(Provider(), PasswordLogin(true)));
        Assert.Empty(Codes(Provider(allowedGroups: "garage"), PasswordLogin(true)));
    }

    [Fact]
    public void For_APasswordLoginKeptBesideAProvider_WarnsOfTheSecondWayIn()
    {
        var passwordLogin = PasswordLogin(
            true,
            ("Auth:Username", "garage"),
            ("Auth:Password", "garage-secret"),
            ("Auth:PasswordLoginEnabled", "true"));

        Assert.Equal([AuthNotices.PasswordLoginAlongsideOidc], Codes(Provider(allowedGroups: "garage"), passwordLogin));
    }
}
