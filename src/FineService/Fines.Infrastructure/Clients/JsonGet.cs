using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Serialization;

namespace Fines.Infrastructure.Clients;

internal static class JsonGet
{
    /// <summary>GET with the shared <see cref="JsonDefaults.Options"/> (EQ3): 404 → null, other errors throw <see cref="HttpRequestException"/>.</summary>
    public static async Task<T?> OrNullAsync<T>(HttpClient http, string relativeUrl, CancellationToken ct)
        where T : class
    {
        using var response = await http.GetAsync(new Uri(relativeUrl, UriKind.Relative), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Options, ct)
            ?? throw new HttpRequestException($"Empty body from {relativeUrl}.");
    }
}
