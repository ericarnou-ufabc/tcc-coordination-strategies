using System.Net;

namespace Fines.Infrastructure.Clients;

/// <summary>
/// The single retry policy of the auxiliary-service clients, identical in E1, E2 and E3 (configured,
/// not exercised in the experiment): up to <see cref="MaxRetries"/> retries after a connection failure
/// or a 502/503/504, with a fixed delay. Other statuses, including 404 and 500, are returned as is.
/// </summary>
public sealed class TransientRetryHandler : DelegatingHandler
{
    public const int MaxRetries = 2;

    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(100);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpResponseMessage response;
            try
            {
                response = await base.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException) when (attempt < MaxRetries && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(Delay, cancellationToken);
                continue;
            }

            if (attempt == MaxRetries || !IsTransient(response.StatusCode))
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(Delay, cancellationToken);
        }
    }

    private static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
}
