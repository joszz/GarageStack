using System.Globalization;
using GarageStack.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace GarageStack.Tests;

/// <summary>
/// Resolves the resx-backed localizers the same way the hosts do. A marker type in the wrong
/// namespace makes the localizer silently return the resource keys, which for English keys
/// that equal their values is invisible, so these tests always assert on the Dutch texts.
/// </summary>
public class LocalizedStringsTests
{
    private static IStringLocalizer<T> Resolve<T>() =>
        new ServiceCollection()
            .AddLogging()
            .AddLocalization(o => o.ResourcesPath = "Resources")
            .BuildServiceProvider()
            .GetRequiredService<IStringLocalizer<T>>();

    private static T WithUiCulture<T>(string culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try { return action(); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public void NotificationStrings_ResolveEnglishByDefault()
    {
        var strings = WorkerLocalizer.Notifications();

        var title = strings["EngineStartTitle"];

        Assert.False(title.ResourceNotFound);
        Assert.Equal("Engine started", title.Value);
    }

    [Fact]
    public void NotificationStrings_ResolveDutch_WhenUiCultureIsDutch()
    {
        var strings = WorkerLocalizer.Notifications();

        var (title, body) = WithUiCulture("nl", () => (strings["EngineStartTitle"], strings["DoorsOpenBody", "bestuurder"]));

        Assert.Equal("Motor gestart", title.Value);
        Assert.Equal("Portier(en) open terwijl geparkeerd: bestuurder", body.Value);
    }

    [Theory]
    [InlineData("es", "Motor arrancado")]
    [InlineData("fr", "Moteur d\u00e9marr\u00e9")]
    public void NotificationStrings_ResolveInTheUiCulture(string culture, string expected)
    {
        var strings = WorkerLocalizer.Notifications();

        var title = WithUiCulture(culture, () => strings["EngineStartTitle"]);

        Assert.False(title.ResourceNotFound);
        Assert.Equal(expected, title.Value);
    }

    [Fact]
    public void ChargeForDeparture_NamesTheDayInAFrenchSentence()
    {
        var strings = WorkerLocalizer.Notifications();

        var body = WithUiCulture("fr", () => strings["ChargeForDepartureBody", "mardi", "34", "31", "07:40"]);

        Assert.StartsWith("Vos trajets du mardi consomment g\u00e9n\u00e9ralement environ 34\u00a0%", body.Value);
    }

    // Plain "pt" is Brazilian Portuguese, so NOTIFICATION_LANGUAGE=pt from before pt-PT existed
    // keeps its texts, and pt-BR falls back to the same files.
    [Theory]
    [InlineData("pt", "Seu carro foi ligado.")]
    [InlineData("pt-BR", "Seu carro foi ligado.")]
    [InlineData("pt-PT", "O seu carro foi ligado.")]
    public void NotificationStrings_TellBrazilianFromEuropeanPortuguese(string culture, string expected)
    {
        var strings = WorkerLocalizer.Notifications();

        var body = WithUiCulture(culture, () => strings["EngineStartBody"]);

        Assert.False(body.ResourceNotFound);
        Assert.Equal(expected, body.Value);
    }

    [Theory]
    [InlineData("nl", "Vergrendeld")]
    [InlineData("es", "Bloqueado")]
    [InlineData("fr", "Verrouill\u00e9e")]
    public void WidgetStrings_ResolveInTheUiCulture(string culture, string expected)
    {
        var strings = Resolve<WidgetStrings>();

        var locked = WithUiCulture(culture, () => strings["Locked"]);

        Assert.False(locked.ResourceNotFound);
        Assert.Equal(expected, locked.Value);
    }

    [Theory]
    [InlineData("pt", "Carregando")]
    [InlineData("pt-BR", "Carregando")]
    [InlineData("pt-PT", "A carregar")]
    public void WidgetStrings_TellBrazilianFromEuropeanPortuguese(string culture, string expected)
    {
        var strings = Resolve<WidgetStrings>();

        var charging = WithUiCulture(culture, () => strings["ChargingYes"]);

        Assert.False(charging.ResourceNotFound);
        Assert.Equal(expected, charging.Value);
    }
}
