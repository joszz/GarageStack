using System.Globalization;
using GarageStack.Core.Models;
using GarageStack.Worker.Services;

namespace GarageStack.Tests;

public class CommandReasonTests
{
    [Theory]
    [InlineData("return code: 4, message: The remote control instruction failed, please try again later.", "it could not be reached")]
    [InlineData("return code: 6, message: Service unavailable", "MG's service was not available")]
    [InlineData("return code: 8, message: Other remote command in progress. Please try again later.(3)", "it was still busy with another command")]
    [InlineData("return code: 8, message: The vehicle is not locked", "it was not locked")]
    [InlineData("return code: 401, message: Unauthorized", "GarageStack could not sign in to MG")]
    [InlineData("relogin failed (return code: 6, message: Service unavailable)", "GarageStack could not sign in to MG")]
    [InlineData("return code: 500, message: API call failed unexpectedly", "MG's service gave no usable answer")]
    [InlineData("unexpected error", "MG's service gave no usable answer")]
    // Not known: in the gateway's own words.
    [InlineData("return code: 8, message: Something new", "return code: 8, message: Something new")]
    [InlineData("return code: 40, message: x", "return code: 40, message: x")]
    public void Describe_SaysWhatIsKnown_AndPassesOnTheRest(string detail, string expected) =>
        InLanguage("en", () => Assert.Equal(expected, CommandReason.Describe(detail, WorkerLocalizer.Notifications())));

    [Fact]
    public void ThePushForARefusal_IsInOneLanguage() =>
        InLanguage("pt", () => Assert.Equal(
            "O carro não voltou a ligar a climatização, então ela parou após os 10 minutos: não foi possível alcançá-lo",
            ClimateRunService.BuildFailedNotification(
                ClimateRunEnd.RestartFailed,
                "return code: 4, message: The remote control instruction failed, please try again later.",
                WorkerLocalizer.Notifications()).Body));

    private static void InLanguage(string language, Action check)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            check();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
