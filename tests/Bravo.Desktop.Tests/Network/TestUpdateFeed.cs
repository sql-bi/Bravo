namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// The update feed of the network tests. Its URL has a host name that only a test proxy, on the loopback address,
/// responds for: a request for it never leaves the machine.
/// </summary>
internal static class TestUpdateFeed
{
    public const string Address = "http://feed.bravo.test/currentversion.json";

    public const string Document = """{"version":"1.0.9805.22885","download":"https://github.com/sql-bi/Bravo/releases/download/v1.0.14/Bravo.1.0.14.x64.msi","changelog":"https://github.com/sql-bi/Bravo/releases"}""";

    /// <summary>
    /// The route of the API that reads the feed.
    /// </summary>
    public const string LatestReleaseRoute = "/releases/latest";
}
