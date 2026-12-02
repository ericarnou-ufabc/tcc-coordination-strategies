using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Equivalence.Tests.Harness;

/// <summary>Body of the 202 answer of <c>POST /intake</c> (V0.md contract 1).</summary>
public sealed record IntakeAccepted(Guid FineId);

/// <summary>
/// Sends <c>fines.jsonl</c> to <c>POST /intake</c> one line at a time, in file order, so that arrival order equals
/// file order (the R4 duplicate rule depends on arrival order; T-01). Records line → fineId from each 202 body.
/// Same driver for E1, E2 and E3.
/// </summary>
public static class LoadDriver
{
    public static async Task<IReadOnlyDictionary<Guid, int>> SendAsync(HttpClient fineService, string finesJsonl, CancellationToken ct)
    {
        var lineByFineId = new Dictionary<Guid, int>();
        var line = 0;
        foreach (var payload in await File.ReadAllLinesAsync(finesJsonl, ct))
        {
            line++;
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await fineService.PostAsync(new Uri("intake", UriKind.Relative), content, ct);
            if (response.StatusCode != HttpStatusCode.Accepted)
            {
                throw new InvalidOperationException(
                    $"line {line}: /intake answered {(int)response.StatusCode}, expected 202: {await response.Content.ReadAsStringAsync(ct)}");
            }

            var accepted = await response.Content.ReadFromJsonAsync<IntakeAccepted>(BuildingBlocks.Serialization.JsonDefaults.Options, ct)
                ?? throw new InvalidOperationException($"line {line}: empty 202 body");
            lineByFineId[accepted.FineId] = line;
        }

        return lineByFineId;
    }
}
