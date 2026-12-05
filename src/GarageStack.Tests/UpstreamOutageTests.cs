using System.Net;
using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class UpstreamOutageTests
{
    // A week of Overpass outages was a few dozen copies of the same stack trace.
    public static TheoryData<Exception, string> Outages() => new()
    {
        { new HttpRequestException("Bad Gateway", null, HttpStatusCode.BadGateway), "answered 502 BadGateway" },
        { new HttpRequestException("Busy", null, HttpStatusCode.TooManyRequests), "answered 429 TooManyRequests" },
        { new HttpRequestException(HttpRequestError.NameResolutionError), "could not be reached" },
        { new HttpRequestException(HttpRequestError.ConnectionError), "could not be reached" },
        { new TaskCanceledException("Timeout", new TimeoutException()), "did not answer in time" },
    };

    [Theory]
    [MemberData(nameof(Outages))]
    public void AnUpstreamDownOrSlow_IsOneLineWithoutAStackTrace(Exception ex, string reason)
    {
        Assert.Null(UpstreamOutage.StackWorthy(ex));
        Assert.Equal(reason, UpstreamOutage.Describe(ex));
    }

    [Fact]
    public void AnythingElse_KeepsItsStackTrace()
    {
        var notFound = new HttpRequestException("Not Found", null, HttpStatusCode.NotFound);
        var bug = new InvalidOperationException("Sequence contains no elements");

        Assert.Same(notFound, UpstreamOutage.StackWorthy(notFound));
        Assert.Same(bug, UpstreamOutage.StackWorthy(bug));
        Assert.Equal("Sequence contains no elements", UpstreamOutage.Describe(bug));
    }
}
