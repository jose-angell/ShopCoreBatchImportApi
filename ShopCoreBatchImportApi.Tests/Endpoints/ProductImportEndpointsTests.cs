using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ShopCoreBatchImportApi.Endpoints;
using ShopCoreBatchImportApi.Infrastructure;

namespace ShopCoreBatchImportApi.Tests.Endpoints;

public sealed class ProductImportEndpointsTests : IDisposable
{
    private const string Url = "/api/products/import";
    private const string Header = "sku,name,price,stock";

    private readonly ProductImportApiFactory _factory = new();
    private readonly HttpClient _client;

    public ProductImportEndpointsTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Valid_csv_returns_200_and_persists_products()
    {
        var csv = $"{Header}\nABC-1,Camiseta,19.99,10\nABC-2,Gorra,5.50,3\nABC-3,Taza,7,0\n";

        var response = await PostCsvAsync(csv);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var root = json.RootElement;
        Assert.Equal(3, root.GetProperty("totalRows").GetInt32());
        Assert.Equal(3, root.GetProperty("importedCount").GetInt32());
        Assert.Equal(0, root.GetProperty("rejectedCount").GetInt32());
        Assert.Equal(3, root.GetProperty("imported").GetArrayLength());
        Assert.Equal(0, root.GetProperty("rejected").GetArrayLength());
        Assert.Equal(3, CountProducts());
    }

    [Fact]
    public async Task Response_is_camel_case_without_file_error_properties()
    {
        var response = await PostCsvAsync($"{Header}\nABC-1,Camiseta,19.99,10\n");

        using var json = await ReadJsonAsync(response);
        var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Contains("totalRows", names);
        Assert.Contains("importedCount", names);
        Assert.DoesNotContain("fileError", names, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("isFileRejected", names, StringComparer.OrdinalIgnoreCase);
        var imported = json.RootElement.GetProperty("imported")[0];
        Assert.Equal(2, imported.GetProperty("rowNumber").GetInt32());
        Assert.Equal("ABC-1", imported.GetProperty("sku").GetString());
        Assert.NotEqual(Guid.Empty, imported.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Csv_with_invalid_row_returns_200_with_rejected_row()
    {
        var csv = $"{Header}\nABC-1,Camiseta,19.99,10\nABC-2,Gorra,abc,3\nABC-3,Taza,7,0\n";

        var response = await PostCsvAsync(csv);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var root = json.RootElement;
        Assert.Equal(2, root.GetProperty("importedCount").GetInt32());
        Assert.Equal(1, root.GetProperty("rejectedCount").GetInt32());
        var rejected = root.GetProperty("rejected")[0];
        Assert.Equal(3, rejected.GetProperty("rowNumber").GetInt32());
        var error = rejected.GetProperty("errors")[0];
        Assert.Equal("price.format", error.GetProperty("code").GetString());
        Assert.Equal("Price", error.GetProperty("field").GetString());
        Assert.Equal(2, CountProducts());
    }

    [Fact]
    public async Task Save_failure_returns_409_sku_conflict_and_does_not_persist()
    {
        _factory.ThrowOnSave = true;

        var response = await PostCsvAsync($"{Header}\nABC-1,Camiseta,19.99,10\n");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "sku.conflict");
        Assert.Equal(0, CountProducts());
    }

    [Fact]
    public async Task Missing_file_field_returns_400_file_missing()
    {
        using var content = new MultipartFormDataContent { { new StringContent("1"), "other" } };

        var response = await _client.PostAsync(Url, content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.missing");
    }

    [Fact]
    public async Task Non_csv_extension_returns_400_file_extension_and_does_not_persist()
    {
        var response = await PostCsvAsync($"{Header}\nABC-1,Camiseta,19.99,10\n", fileName: "productos.txt");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.extension");
        Assert.Equal(0, CountProducts());
    }

    [Fact]
    public async Task Uppercase_csv_extension_is_accepted()
    {
        var response = await PostCsvAsync($"{Header}\nABC-1,Camiseta,19.99,10\n", fileName: "PRODUCTOS.CSV");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, CountProducts());
    }

    [Fact]
    public async Task File_larger_than_5mb_returns_400_file_too_large_and_does_not_persist()
    {
        var bytes = new byte[ProductImportEndpoints.MaxFileSizeBytes + 1];
        Array.Fill(bytes, (byte)'a');

        var response = await PostBytesAsync(bytes, "grande.csv");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.too_large");
        Assert.Equal(0, CountProducts());
    }

    [Fact]
    public async Task Extension_is_checked_before_size()
    {
        var bytes = new byte[ProductImportEndpoints.MaxFileSizeBytes + 1];
        Array.Fill(bytes, (byte)'a');

        var response = await PostBytesAsync(bytes, "grande.txt");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.extension");
    }

    [Fact]
    public async Task Semicolon_header_returns_400_file_header()
    {
        var response = await PostCsvAsync("sku;name;price;stock\nABC-1;Camiseta;19.99;10\n");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.header");
        Assert.Equal(0, CountProducts());
    }

    [Fact]
    public async Task Empty_file_returns_400_file_empty()
    {
        var response = await PostBytesAsync([], "vacio.csv");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file.empty");
    }

    private Task<HttpResponseMessage> PostCsvAsync(string csv, string fileName = "products.csv") =>
        PostBytesAsync(Encoding.UTF8.GetBytes(csv), fileName);

    private async Task<HttpResponseMessage> PostBytesAsync(byte[] bytes, string fileName)
    {
        using var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        using var content = new MultipartFormDataContent { { fileContent, "file", fileName } };

        return await _client.PostAsync(Url, content);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = await ReadJsonAsync(response);
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }

    private int CountProducts()
    {
        using var scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ShopCoreDbContext>().Products.Count();
    }
}
