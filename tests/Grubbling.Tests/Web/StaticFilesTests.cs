using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class StaticFilesTests
{
    // An absolute address starts with a slash right after a quote, such as "/api" or href="/". Under Home Assistant
    // ingress that would point at Home Assistant instead of Grubbling. Two are allowed: the Roboto font paths, and the
    // link to a rule's automation, which is absolute on purpose so it opens Home Assistant's own page in the top window.
    static readonly Regex AbsoluteAddress = new("[\"'`]/(?!static/fonts/|config/automation/edit/)");

    [Fact]
    public async Task Root_ServesTheWebPage()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Grubbling", html);
    }

    [Theory]
    [InlineData("/js/instruction-page.js")]
    [InlineData("/css/app.css")]
    [InlineData("/index.html")]
    public async Task WebFiles_AreServedWithNoCache_SoANewVersionIsNotHeldBackByTheBrowser(string path)
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Stylesheet_IsServed()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/css/app.css");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task WebFiles_UseOnlyRelativeAddresses()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        var webRoot = factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;

        // Guards against an empty or wrong folder, which would make the scan below pass for no reason.
        Assert.True(File.Exists(Path.Combine(webRoot, "index.html")), $"No index.html in {webRoot}.");

        var offenders = FindAbsoluteAddresses(webRoot);

        Assert.Empty(offenders);
    }

    static List<string> FindAbsoluteAddresses(string webRoot)
    {
        var offenders = new List<string>();
        var files = Directory.EnumerateFiles(webRoot, "*", SearchOption.AllDirectories)
            .Where(IsWebFile);

        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var number = 0; number < lines.Length; number++)
            {
                if (AbsoluteAddress.IsMatch(lines[number]))
                {
                    offenders.Add($"{Path.GetRelativePath(webRoot, file)}:{number + 1}: {lines[number].Trim()}");
                }
            }
        }

        return offenders;
    }

    static bool IsWebFile(string path)
    {
        var extension = Path.GetExtension(path);
        return extension is ".html" or ".js" or ".css";
    }
}
