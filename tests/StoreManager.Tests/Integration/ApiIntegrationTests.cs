using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Tests.Integration;

/// <summary>
/// The real app, but with its database swapped for a throwaway SQLite file
/// so integration tests never touch the demo store.db. Also caches one admin
/// login so the auth rate limiter (5/min) is never tripped by the tests.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sm-test-{Guid.NewGuid():N}.db");
    private string? _adminToken;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor is not null)
                services.Remove(descriptor);

            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseSqlite($"Data Source={_dbPath}");
                options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
            });
        });
    }

    public async Task<string> GetAdminTokenAsync(HttpClient client)
    {
        if (_adminToken is not null)
            return _adminToken;

        await _tokenLock.WaitAsync();
        try
        {
            if (_adminToken is not null)
                return _adminToken;

            using var login = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "admin@storemanager.local",
                password = "Admin123!"
            });
            login.EnsureSuccessStatusCode();
            var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            _adminToken = doc.RootElement.GetProperty("token").GetString()!;
            return _adminToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }
}

public class ApiIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ApiIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient(); // never gets an Authorization header
    }

    /// <summary>A fresh client authenticated as the seeded admin.</summary>
    private async Task<HttpClient> AdminClientAsync()
    {
        var token = await _factory.GetAdminTokenAsync(_client);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task FullFlow_RegisterLoginCreateProductCreateOrder_StockDecreases()
    {
        var admin = await AdminClientAsync();

        // Create a product as admin.
        using var createProduct = await admin.PostAsJsonAsync("/api/products", new
        {
            name = "Integration Test Speaker",
            description = "Created by an integration test",
            sku = "INT-9001",
            price = 59.99m,
            stockQuantity = 10,
            categoryId = 1
        });
        Assert.Equal(HttpStatusCode.Created, createProduct.StatusCode);
        var product = JsonDocument.Parse(await createProduct.Content.ReadAsStringAsync()).RootElement;
        var productId = product.GetProperty("id").GetInt32();

        // Create an order for 3 of them.
        using var createOrder = await admin.PostAsJsonAsync("/api/orders", new
        {
            customerId = 1,
            items = new[] { new { productId, quantity = 3 } }
        });
        Assert.Equal(HttpStatusCode.Created, createOrder.StatusCode);
        var order = JsonDocument.Parse(await createOrder.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(179.97m, order.GetProperty("totalAmount").GetDecimal());

        // Stock went from 10 to 7.
        using var getProduct = await admin.GetAsync($"/api/products/{productId}");
        var after = JsonDocument.Parse(await getProduct.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(7, after.GetProperty("stockQuantity").GetInt32());
    }

    [Fact]
    public async Task Register_ThenWriteAsCustomer_Returns403()
    {
        var email = $"itest-{Guid.NewGuid():N}@example.com";
        using var register = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Secret123"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var doc = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("token").GetString()!;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/products");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new
        {
            name = "Should Fail",
            description = "x",
            sku = "INT-9002",
            price = 10m,
            stockQuantity = 1,
            categoryId = 1
        });
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_WithoutToken_Returns401()
    {
        using var response = await _client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateProduct_InvalidPayload_Returns400()
    {
        var admin = await AdminClientAsync();
        using var response = await admin.PostAsJsonAsync("/api/products", new
        {
            name = "Bad Product",
            description = "negative price",
            sku = "INT-9003",
            price = -5m,
            stockQuantity = 1,
            categoryId = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task VersionedRoute_Returns200()
    {
        var admin = await AdminClientAsync();
        using var response = await admin.GetAsync("/api/v1/products");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("totalCount").GetInt32() >= 12);
    }

    [Fact]
    public async Task Health_ReturnsHealthy()
    {
        using var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Healthy", body);
    }

    [Fact]
    public async Task Audit_AfterCreate_ContainsEntry()
    {
        var admin = await AdminClientAsync();
        using var create = await admin.PostAsJsonAsync("/api/products", new
        {
            name = "Audit Test Item",
            description = "for the audit test",
            sku = "INT-9004",
            price = 9.99m,
            stockQuantity = 2,
            categoryId = 1
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        using var audit = await admin.GetAsync("/api/audit?entityName=Product&action=Created&pageSize=100");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var doc = JsonDocument.Parse(await audit.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("totalCount").GetInt32() >= 1);
    }
}
