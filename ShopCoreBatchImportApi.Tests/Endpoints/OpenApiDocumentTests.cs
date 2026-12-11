using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ShopCoreBatchImportApi.Tests.Endpoints;

public sealed class OpenApiDocumentTests : IDisposable
{
    private const string DocumentUrl = "/openapi/v1.json";
    private const string SwaggerUrl = "/swagger/index.html";

    private readonly ProductImportApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Document_in_development_has_expected_info()
    {
        using var document = await GetDocumentAsync();

        var info = document.RootElement.GetProperty("info");
        Assert.Equal("ShopCore Batch Import API", info.GetProperty("title").GetString());
        Assert.Equal("v1", info.GetProperty("version").GetString());
    }

    [Fact]
    public async Task Document_describes_import_operation()
    {
        using var document = await GetDocumentAsync();

        var post = GetImportOperation(document);
        Assert.Equal("ImportProducts", post.GetProperty("operationId").GetString());
        Assert.Contains(
            post.GetProperty("tags").EnumerateArray(),
            tag => tag.GetString() == "Products");
    }

    [Fact]
    public async Task Document_declares_200_response_with_import_response_schema()
    {
        using var document = await GetDocumentAsync();

        var ok = GetImportOperation(document).GetProperty("responses").GetProperty("200");
        var schema = ok.GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.EndsWith("/ProductImportResponse", schema.GetProperty("$ref").GetString());
    }

    [Theory]
    [InlineData("400", "file.too_large")]
    [InlineData("409", "sku.conflict")]
    public async Task Document_declares_problem_responses_with_codes_in_description(string status, string code)
    {
        using var document = await GetDocumentAsync();

        var response = GetImportOperation(document).GetProperty("responses").GetProperty(status);
        Assert.True(response.GetProperty("content").TryGetProperty("application/problem+json", out _));
        Assert.Contains(code, response.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Document_declares_multipart_request_with_binary_file()
    {
        using var document = await GetDocumentAsync();

        var schema = GetImportOperation(document)
            .GetProperty("requestBody")
            .GetProperty("content")
            .GetProperty("multipart/form-data")
            .GetProperty("schema");
        var file = schema.GetProperty("properties").GetProperty("file");

        // El esquema de IFormFile puede ir en línea o como $ref a components/schemas.
        if (file.TryGetProperty("$ref", out var reference))
        {
            var name = reference.GetString()!.Split('/')[^1];
            file = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name);
        }

        Assert.Equal("binary", file.GetProperty("format").GetString());
    }

    [Fact]
    public async Task Swagger_ui_in_development_returns_200()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(SwaggerUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(DocumentUrl)]
    [InlineData(SwaggerUrl)]
    public async Task Document_and_swagger_ui_are_not_exposed_in_production(string url)
    {
        using var production = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = production.CreateClient();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<JsonDocument> GetDocumentAsync()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(DocumentUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static JsonElement GetImportOperation(JsonDocument document) =>
        document.RootElement
            .GetProperty("paths")
            .GetProperty("/api/products/import")
            .GetProperty("post");
}
