using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using MoneyCare.Models;

namespace MoneyCare.Services;

public sealed class BankSimApiException(string message) : Exception(message);

public sealed class BankSimApiClient
{
    private const string ProtectorPurpose = "MoneyCare.BankSim.AccessToken.v1";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IDataProtector _protector;
    private readonly IConfiguration _configuration;

    public BankSimApiClient(
        IHttpClientFactory httpClientFactory,
        IDataProtectionProvider dataProtectionProvider,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
        _configuration = configuration;
    }

    public async Task<BankSimTokenDto> AuthenticateAsync(BankSimLoginViewModel request)
    {
        using var response = await CreateClient().PostAsJsonAsync(
            "api/openbanking/authenticate",
            new { username = request.Username, password = request.Password });
        return await ReadResponseAsync<BankSimTokenDto>(response);
    }

    public async Task<BankSimAccountDto> ValidateLinkAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/openbanking/link/validate");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        return await ReadResponseAsync<BankSimAccountDto>(response);
    }

    public async Task<BankSimBalanceDto> GetBalanceAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/openbanking/balance");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        return await ReadResponseAsync<BankSimBalanceDto>(response);
    }

    public async Task<IReadOnlyList<BankSimTransactionDto>> GetTransactionsAsync(string accessToken)
    {
        const int pageSize = 100;
        const int maximumPages = 100;
        var transactions = new List<BankSimTransactionDto>();
        for (var page = 1; page <= maximumPages; page++)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"api/openbanking/transactions?page={page}&pageSize={pageSize}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await CreateClient().SendAsync(request);
            var batch = await ReadResponseAsync<IReadOnlyList<BankSimTransactionDto>>(response);
            transactions.AddRange(batch);
            if (batch.Count < pageSize)
                return transactions;
        }

        using (var request = new HttpRequestMessage(
                   HttpMethod.Get,
                   $"api/openbanking/transactions?page={maximumPages + 1}&pageSize={pageSize}"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await CreateClient().SendAsync(request);
            var extraBatch = await ReadResponseAsync<IReadOnlyList<BankSimTransactionDto>>(response);
            if (extraBatch.Count == 0)
                return transactions;
        }

        throw new BankSimApiException("BankSim có hơn 10.000 giao dịch; hãy đồng bộ lại để lấy phần còn lại.");
    }

    public async Task<BankSimTransactionDto> GetTransactionAsync(string accessToken, string referenceCode)
    {
        var encodedReference = Uri.EscapeDataString(referenceCode);
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"api/openbanking/transactions/{encodedReference}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        return await ReadResponseAsync<BankSimTransactionDto>(response);
    }

    public async Task<BankSimWebhookRegistrationDto> RegisterWebhookAsync(
        string accessToken,
        string callbackUrl)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/openbanking/webhooks/register")
        {
            Content = JsonContent.Create(new { callbackUrl })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        return await ReadResponseAsync<BankSimWebhookRegistrationDto>(response);
    }

    public async Task UnregisterWebhookAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/openbanking/webhooks/unregister");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        await ReadResponseAsync<JsonElement>(response);
    }

    public async Task RevokeAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/openbanking/revoke");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await CreateClient().SendAsync(request);
        await ReadResponseAsync<JsonElement>(response);
    }

    public string ProtectToken(string accessToken) => _protector.Protect(accessToken);

    public string UnprotectToken(string protectedToken) => _protector.Unprotect(protectedToken);

    public string ProtectWebhookSecret(string secret) => _protector.Protect(secret);

    public string UnprotectWebhookSecret(string protectedSecret) => _protector.Unprotect(protectedSecret);

    private HttpClient CreateClient()
    {
        var client = _httpClientFactory.CreateClient(nameof(BankSimApiClient));
        var baseAddress = _configuration["BankSim:BaseUrl"] ?? "http://localhost:5258/";
        if (!Uri.TryCreate(baseAddress, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Cấu hình BankSim:BaseUrl không hợp lệ.");
        if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
            throw new InvalidOperationException("BankSim:BaseUrl phải sử dụng HTTPS ngoài môi trường localhost.");

        client.BaseAddress = new Uri(uri.AbsoluteUri.EndsWith('/') ? uri.AbsoluteUri : uri.AbsoluteUri + "/");
        return client;
    }

    private static async Task<T> ReadResponseAsync<T>(HttpResponseMessage response)
    {
        BankSimApiResponse<T>? result;
        try
        {
            result = await response.Content.ReadFromJsonAsync<BankSimApiResponse<T>>();
        }
        catch (JsonException)
        {
            throw new BankSimApiException("BankSim trả về dữ liệu JSON không hợp lệ.");
        }

        if (!response.IsSuccessStatusCode || result?.Success != true || result.Data is null)
            throw new BankSimApiException(
                result?.Error?.Message ?? $"BankSim từ chối yêu cầu (HTTP {(int)response.StatusCode}).");

        return result.Data;
    }
}
