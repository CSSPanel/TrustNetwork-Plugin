using System.Net;
using System.Text.Json;
using TrustNetwork.Models;

namespace TrustNetwork.Services;

/// <summary>
/// Thin async client over the TrustNetwork reputation API.
/// One shared <see cref="HttpClient"/> for the plugin's lifetime.
/// </summary>
public sealed class TrustApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    private readonly HttpClient _http;

    public TrustApiClient()
    {
        _http = new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TrustNetwork-CS2-Plugin/1.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>
    /// Looks up a player. Returns the parsed response, or <c>null</c> on any
    /// failure (timeout, network error, non-2xx, bad JSON) so callers can
    /// "fail open" and never punish a player because the API was unreachable.
    /// </summary>
    public async Task<TrustResponse?> GetPlayerAsync(string baseUrl, ulong steamId64, int timeoutSeconds)
    {
        try
        {
            var root = NormalizeBaseUrl(baseUrl);
            var url = $"{root}/players/{steamId64}";

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 30)));
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseContentRead, cts.Token);

            if (resp.StatusCode is HttpStatusCode.NotFound)
                return null; // unknown player / no data

            resp.EnsureSuccessStatusCode();

            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
            return await JsonSerializer.DeserializeAsync<TrustResponse>(stream, JsonOptions, cts.Token);
        }
        catch
        {
            // Swallow everything: networking from a game server is best-effort.
            return null;
        }
    }

    private static string NormalizeBaseUrl(string baseUrl)
    {
        var url = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(url)) url = "https://rep.csspanel.dev";
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }
        return url;
    }

    public void Dispose() => _http.Dispose();
}
