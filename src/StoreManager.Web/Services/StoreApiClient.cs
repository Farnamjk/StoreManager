using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using StoreManager.Web.Models;

namespace StoreManager.Web.Services;

public sealed class UnauthorizedException : Exception
{
    public UnauthorizedException() : base("Not authorized. Please log in again.") { }
}

/// <summary>
/// Server-side client for the StoreManager API. Calls run from the web server,
/// so no browser CORS is involved. On a 401 it tries one silent token refresh.
/// </summary>
public sealed class StoreApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AuthState _auth;
    private readonly IConfiguration _config;

    public StoreApiClient(IHttpClientFactory httpClientFactory, AuthState auth, IConfiguration config)
    {
        _httpClientFactory = httpClientFactory;
        _auth = auth;
        _config = config;
    }

    public async Task<PagedProducts> GetProductsAsync(string? search, CancellationToken ct = default)
    {
        await EnsureDemoLoginAsync(ct);
        var url = "api/Products?page=1&pageSize=20&sortDir=asc";
        if (!string.IsNullOrWhiteSpace(search))
        {
            url += "&search=" + Uri.EscapeDataString(search.Trim());
        }

        var result = await GetAuthorizedAsync<PagedProducts>(url, ct);
        return result ?? new PagedProducts([], 0, 1, 20, 0);
    }

    public async Task<ProductDto?> GetProductAsync(int id, CancellationToken ct = default)
    {
        await EnsureDemoLoginAsync(ct);
        return await GetAuthorizedAsync<ProductDto>($"api/Products/{id}", ct);
    }

    /// <summary>
    /// Product reads require any authenticated user. The storefront signs in
    /// automatically as the demo customer so visitors can browse right away;
    /// the Login page still lets the user switch to the admin account.
    /// </summary>
    private async Task EnsureDemoLoginAsync(CancellationToken ct)
    {
        if (_auth.IsLoggedIn)
        {
            return;
        }

        var email = _config["Api:DemoCustomerEmail"] ?? "user@storemanager.local";
        var password = _config["Api:DemoCustomerPassword"] ?? "User123!";
        var auth = await LoginAsync(email, password, ct);
        _auth.Set(auth, isDemo: true);
    }

    private async Task<T?> GetAuthorizedAsync<T>(string url, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("StoreApi");
        var response = await client.SendAsync(BuildRequest(HttpMethod.Get, url, null, _auth.Token), ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && _auth.RefreshToken is not null
            && await TryRefreshAsync(ct))
        {
            response = await client.SendAsync(BuildRequest(HttpMethod.Get, url, null, _auth.Token), ct);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Response status code does not indicate success: {(int)response.StatusCode} ({response.StatusCode}).");
        }

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
    }

    public async Task<AuthResponse> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient("StoreApi");
        var response = await client.PostAsJsonAsync("api/Auth/login", new LoginRequest(email, password), ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Login failed ({(int)response.StatusCode}).");
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions, ct);
        return auth ?? throw new InvalidOperationException("Empty login response.");
    }

    public async Task<OrderDto> CreateOrderAsync(int customerId, IReadOnlyList<CreateOrderItem> items, CancellationToken ct = default)
    {
        var response = await SendAuthorizedAsync(
            HttpMethod.Post, "api/Orders", () => JsonContent.Create(new CreateOrderRequest(customerId, items)), ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new UnauthorizedException();
        }

        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(ct);
            if (detail.Length > 300)
            {
                detail = detail[..300];
            }
            throw new HttpRequestException($"Order failed ({(int)response.StatusCode}): {detail}");
        }

        var order = await response.Content.ReadFromJsonAsync<OrderDto>(JsonOptions, ct);
        return order ?? throw new InvalidOperationException("Empty order response.");
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        HttpMethod method, string url, Func<HttpContent> contentFactory, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("StoreApi");
        var response = await client.SendAsync(BuildRequest(method, url, contentFactory(), _auth.Token), ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && _auth.RefreshToken is not null)
        {
            if (await TryRefreshAsync(ct))
            {
                response = await client.SendAsync(BuildRequest(method, url, contentFactory(), _auth.Token), ct);
            }
        }

        return response;
    }

    private static HttpRequestMessage BuildRequest(HttpMethod method, string url, HttpContent? content, string? token)
    {
        var request = new HttpRequestMessage(method, url);
        if (content is not null)
        {
            request.Content = content;
        }
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return request;
    }

    private async Task<bool> TryRefreshAsync(CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("StoreApi");
            var response = await client.PostAsJsonAsync(
                "api/Auth/refresh", new RefreshRequest(_auth.RefreshToken!), ct);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions, ct);
            if (auth is null)
            {
                return false;
            }

            _auth.Set(auth);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
