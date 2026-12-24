using Hub36.Common;

namespace Hub36.Gateway;

internal static class VisualStudioStartup
{
    public static async Task WaitForServices(WebApplication app, IEnumerable<string> services)
    {
        if (!app.Environment.IsEnvironment("Hub36VisualStudio")) return;

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var pending = services.ToHashSet();
        try
        {
            while (pending.Count > 0)
            {
                var checks = pending.Select(async service =>
                    (Service: service, Ready: await IsReady(client, Services.Address(app.Configuration, service),
                        deadline.Token)));
                foreach (var result in await Task.WhenAll(checks))
                    if (result.Ready) pending.Remove(result.Service);
                if (pending.Count > 0) await Task.Delay(350, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                "Dịch vụ chưa sẵn sàng trong Visual Studio: " + string.Join(", ", pending));
        }
    }

    private static async Task<bool> IsReady(HttpClient client, string address, CancellationToken deadline)
    {
        try
        {
            using var response = await client.GetAsync(address + "/health", deadline);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!deadline.IsCancellationRequested) { return false; }
    }
}
