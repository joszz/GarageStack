using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Why the car did not carry out a command, in the notification language. The gateway passes on
/// what MG answers, in English; a reason not known here stays in those words. The app does the same
/// (frontend/src/utils/commandReason.ts).
/// </summary>
internal static class CommandReason
{
    public static string Describe(string detail, IStringLocalizer<NotificationStrings> strings) =>
        KeyFor(detail) is { } key ? strings[key].Value : detail;

    private static string? KeyFor(string detail)
    {
        // MG gives code 8 for several refusals, which only the text tells apart.
        if (detail.StartsWith(CommandAnswer.CarBusyPrefix, StringComparison.Ordinal))
            return Says(detail, "in progress") ? "CommandReasonBusy"
                : Says(detail, "not locked") ? "CommandReasonNotLocked"
                : null;
        if (detail.StartsWith(CommandAnswer.InstructionFailedPrefix, StringComparison.Ordinal))
            return "CommandReasonUnreachable";
        if (detail.StartsWith("return code: 6,", StringComparison.Ordinal)) return "CommandReasonUnavailable";
        if (detail.StartsWith("return code: 401,", StringComparison.Ordinal)
            || detail.StartsWith("return code: 403,", StringComparison.Ordinal)
            || detail.StartsWith("relogin failed", StringComparison.Ordinal)) return "CommandReasonSignIn";
        return detail.StartsWith("return code: 500,", StringComparison.Ordinal) || detail == "unexpected error"
            ? "CommandReasonNoReply"
            : null;
    }

    private static bool Says(string detail, string words) => detail.Contains(words, StringComparison.OrdinalIgnoreCase);
}
