using GarageStack.Core.Configuration;

namespace GarageStack.Api.Authentication;

/// <summary>
/// Whether this deployment lets an API token send commands to the car
/// (<see cref="Core.Models.ApiTokenScope.Commands"/>). Off until API_TOKEN_COMMANDS_ENABLED says so,
/// since such a token works without anyone signing in; switched off again, the tokens made for it
/// go on reading and send nothing. Demo mode has it on unless told not to: its car is not real.
/// </summary>
public sealed record ApiTokenOptions(bool CommandsEnabled)
{
    public const string CommandsSettingKey = "ApiTokens:CommandsEnabled";

    public static ApiTokenOptions From(IConfiguration configuration, bool isDemoMode) =>
        new(configuration.SwitchOrDefault(CommandsSettingKey, fallback: isDemoMode));
}
