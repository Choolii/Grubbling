using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Grubbling.Prices;

// Reads the public documentation page of one integration on home-assistant.io. Nothing about the home is sent: the
// request is a plain GET, and the User-Agent is only the name of the app.
public sealed class DocumentationClient(HttpClient http)
{
    // A page that takes longer than this is not worth waiting for. Learning goes on without it.
    static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(15);

    // Documentation pages are far smaller than this. A bigger one is refused before any of it is read.
    const long MaxContentLength = 2_000_000;

    // Reading stops after this many characters. The text is cut to 8000 later anyway, so nothing useful is lost.
    const int MaxPageCharacters = 1_000_000;

    const int ReadChunk = 8192;

    // The domain goes into the page address, so only the characters that an integration domain uses are allowed.
    // Anything else, such as a slash or a dot, could point the request at another page. "$" would also accept a
    // newline at the end, so the pattern ends with \z.
    static readonly Regex DomainPattern = new("^[a-z0-9_]+\\z");

    public static bool IsValidDomain([NotNullWhen(true)] string? domain)
    {
        return domain is not null && DomainPattern.IsMatch(domain);
    }

    // The handler does not follow redirects. A redirect answer is a failed lookup like any other, so the only page that is
    // ever read is the one the address names. Program gives the typed client this handler.
    public static HttpMessageHandler CreateHandler()
    {
        return new SocketsHttpHandler { AllowAutoRedirect = false };
    }

    // The page as plain text. Throws DocumentationLookupFailedException when the page cannot be read in time or at all.
    public async Task<string> ReadAsync(string domain, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(LookupTimeout);

        try
        {
            using var response = await http.GetAsync($"https://www.home-assistant.io/integrations/{domain}/", timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new DocumentationLookupFailedException($"the page answered {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > MaxContentLength)
            {
                throw new DocumentationLookupFailedException("the page is too large");
            }

            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var html = await ReadPageAsync(stream, timeout.Token);
            return DocumentationText.FromHtml(html);
        }
        catch (HttpIOException)
        {
            throw new DocumentationLookupFailedException("the page could not be read");
        }
        catch (HttpRequestException)
        {
            throw new DocumentationLookupFailedException("the page could not be reached");
        }
        catch (IOException)
        {
            throw new DocumentationLookupFailedException("the page could not be read");
        }
        catch (RegexMatchTimeoutException)
        {
            throw new DocumentationLookupFailedException("the page could not be turned into text");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Only the timeout cancels here. A cancelled learning is not a failed lookup, so it is not caught.
            throw new DocumentationLookupFailedException("the page took longer than 15 seconds");
        }
    }

    // Reads at most MaxPageCharacters characters and then stops, so a page that never ends cannot fill the memory.
    static async Task<string> ReadPageAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var page = new StringBuilder();
        var chunk = new char[ReadChunk];

        while (page.Length < MaxPageCharacters)
        {
            var wanted = Math.Min(chunk.Length, MaxPageCharacters - page.Length);
            var read = await reader.ReadAsync(chunk.AsMemory(0, wanted), ct);
            if (read == 0)
            {
                break;
            }

            page.Append(chunk, 0, read);
        }

        return page.ToString();
    }
}

// The lookup did not give a page. A failed lookup is not an error for the user: learning goes on without it.
public sealed class DocumentationLookupFailedException(string reason) : Exception(reason);
