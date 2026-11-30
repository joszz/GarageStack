using System.Net;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Tells a public service being down or slow (Overpass answering 502, a fetch timing out) from a
/// failure on GarageStack's side. The first says all it has to say in a few words: its stack
/// trace, the same each time, buried a week of logs under a few dozen copies of it. The second
/// keeps its stack trace, which is what finds the bug.
/// </summary>
public static class UpstreamOutage
{
    /// <summary>The exception to log with the line: null when upstream was down or slow.</summary>
    public static Exception? StackWorthy(Exception ex) => Reason(ex) is null ? ex : null;

    /// <summary>What went wrong, in a few words for the log line.</summary>
    public static string Describe(Exception ex) => Reason(ex) ?? ex.Message;

    // The cancellation of the caller's own token is caught before this: a TaskCanceledException
    // here is HttpClient's timeout.
    private static string? Reason(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } when (int)status >= 500 =>
            $"answered {(int)status} {status}",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => "answered 429 TooManyRequests",
        HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError } =>
            "could not be reached",
        TaskCanceledException or TimeoutException => "did not answer in time",
        _ => null,
    };
}
