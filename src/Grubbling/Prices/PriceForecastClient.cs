namespace Grubbling.Prices;

// Downloads a price forecast. Nothing about the home is sent: the request is a plain GET of the forecast address, and the
// User-Agent is only the name of the app. The address carries the price area, which the user chose to share.
public sealed class PriceForecastClient(HttpClient http)
{
    // A forecast that takes longer than this is not worth waiting for. The day plan goes on without it.
    static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(15);

    // A five-day forecast in 15-minute slots is about 100 kB. A much bigger answer is refused.
    const long MaxContentLength = 2_000_000;

    // The handler does not follow redirects, so the only address ever read is the one the source names.
    public static HttpMessageHandler CreateHandler()
    {
        return new SocketsHttpHandler { AllowAutoRedirect = false };
    }

    // The answer as text. Throws PriceForecastFailedException when it cannot be read in time or at all.
    public async Task<string> ReadAsync(string address, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReadTimeout);

        try
        {
            using var response = await http.GetAsync(address, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new PriceForecastFailedException($"the forecast answered {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > MaxContentLength)
            {
                throw new PriceForecastFailedException("the forecast is too large");
            }

            return await response.Content.ReadAsStringAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PriceForecastFailedException("the forecast took too long to answer");
        }
        catch (HttpRequestException ex)
        {
            throw new PriceForecastFailedException(ex.Message);
        }
    }
}

public sealed class PriceForecastFailedException(string message) : Exception(message);
