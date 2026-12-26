#if NET10_0_OR_GREATER
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RetailERP.Services;

// Single-shop upload contract. No redirects, ambient cookies or persisted credentials.
public sealed class HttpsSync : ISyncTransport, IDisposable
{
    readonly HttpClient client;
    readonly Uri endpoint;
    readonly string shop;
    public HttpsSync(string url, string shopId, string token)
        : this(url, shopId, token, new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { }

    public HttpsSync(string url, string shopId, string token, HttpMessageHandler handler)
    {
        endpoint = new Uri(url, UriKind.Absolute);
        if (endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo != "" || endpoint.Query != "" || endpoint.Fragment != "" ||
           string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(shopId))
            throw new ArgumentException("An HTTPS endpoint for this business and access token are required.");
        shop = shopId;
        client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 16384 };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
    public async Task<SyncReceipt> PushAsync(SyncPage page, CancellationToken token)
    {
        if (page.ShopId != shop) throw new InvalidOperationException("Different business.");
        using var response = await client.PostAsJsonAsync(endpoint, page, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Conflict)
            return new SyncReceipt { ShopId = shop, Previous = page.Previous, Conflict = true };
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<SyncReceipt>(cancellationToken: token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Missing acknowledgement.");
    }
    public void Dispose() => client.Dispose();
}
#endif
