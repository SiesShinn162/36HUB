using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Hub36.Common;

public sealed class ApiError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public static class Services
{
    public static string Address(IConfiguration config, string service)
    {
        int port = service switch
        {
            "Identity" => 5101,
            "Computer" => 5102,
            "Session" => 5103,
            "Food" => 5104,
            "Billing" => 5105,
            _ => throw new ArgumentException("Dịch vụ không hợp lệ.", nameof(service))
        };
        return config[$"Services:{service}"]?.TrimEnd('/') ?? $"http://127.0.0.1:{port}";
    }
}

public sealed class PeerClient(HttpClient client, IConfiguration configuration)
{
    public Task<T> Get<T>(string service, string path) => Send<T>(service, path, HttpMethod.Get, null);
    public Task<T> Post<T>(string service, string path, object body) => Send<T>(service, path, HttpMethod.Post, body);

    private async Task<T> Send<T>(string service, string path, HttpMethod method, object? body)
    {
        var uri = new Uri(Services.Address(configuration, service) + path);
        if (!path.StartsWith("/internal/", StringComparison.Ordinal) ||
            !uri.AbsolutePath.StartsWith("/internal/", StringComparison.Ordinal))
            throw new ArgumentException("Đường dẫn nội bộ không hợp lệ.", nameof(path));

        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("X-Internal-Key", configuration["InternalKey"]);
        if (body is not null) request.Content = JsonContent.Create(body);
        try
        {
            using var response = await client.SendAsync(request);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<T>() ??
                    throw new ApiError(502, $"Dịch vụ {service} chưa trả dữ liệu.");

            var error = await response.Content.ReadFromJsonAsync<PeerError>();
            throw new ApiError((int)response.StatusCode, error?.Message ?? $"Lỗi dịch vụ {service}.");
        }
        catch (OperationCanceledException)
        {
            throw new ApiError(504, $"Dịch vụ {service} phản hồi quá chậm.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            throw new ApiError(502, $"Không thể nhận dữ liệu từ dịch vụ {service}.");
        }
    }

    private record PeerError(string Message);
}
