using System.Net;
using System.Net.Sockets;
using System.Text;
using Grubbling.Prices;
using Xunit;

namespace Grubbling.Tests.Prices;

// The documentation page becomes plain text, and only a domain of plain characters can go into its address.
public sealed class DocumentationTests
{
    [Fact]
    public async Task Handler_AnswersARedirectWithoutFollowingIt()
    {
        // A real local server, because the fake handler never follows redirects. If the client followed this one, its
        // second request would never be answered, and the call would end in the cancel below, not with the redirect.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = AnswerOnceWithRedirectAsync(listener);
            using var handler = DocumentationClient.CreateHandler();
            using var http = new HttpClient(handler);
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            using var response = await http.GetAsync($"http://127.0.0.1:{port}/integrations/nordpool/", cancel.Token);
            await server;

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }
        finally
        {
            listener.Stop();
        }
    }

    static async Task AnswerOnceWithRedirectAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync();
        using var stream = client.GetStream();

        // Read the request headers up to the empty line that ends them.
        using var reader = new StreamReader(stream, leaveOpen: true);
        string? line;
        do
        {
            line = await reader.ReadLineAsync();
        }
        while (!string.IsNullOrEmpty(line));

        var reply = "HTTP/1.1 302 Found\r\nLocation: /elsewhere/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
    }

    [Fact]
    public void FromHtml_KeepsTheText_AndDropsScriptsStylesAndTags()
    {
        const string html = "<html><head><style>p { color: red; }</style><script>var x = '<p>';</script></head>"
            + "<body><h1>Nord</h1>\n\n<p>Prices &amp; rates.</p></body></html>";

        Assert.Equal("Nord Prices & rates.", DocumentationText.FromHtml(html));
    }

    [Fact]
    public void FromHtml_KeepsOnlyTheFirst8000Characters()
    {
        var html = "<p>" + new string('a', 9000) + "</p>";

        Assert.Equal(8000, DocumentationText.FromHtml(html).Length);
    }

    [Theory]
    [InlineData("nordpool", true)]
    [InlineData("my_sensor_2", true)]
    [InlineData("nord-pool", false)]
    [InlineData("nord.pool", false)]
    [InlineData("nord/pool", false)]
    [InlineData("nordpool\n", false)]
    [InlineData("", false)]
    public void IsValidDomain_AllowsOnlyTheCharactersOfAnIntegrationDomain(string domain, bool valid)
    {
        Assert.Equal(valid, DocumentationClient.IsValidDomain(domain));
    }

    [Fact]
    public void IsValidDomain_RefusesNoDomain()
    {
        Assert.False(DocumentationClient.IsValidDomain(null));
    }
}
