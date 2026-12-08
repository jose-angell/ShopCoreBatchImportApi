using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Tests.Domain;

public class ProductTests
{
    private static ProductCreationResult CreateValid(
        string? sku = "ABC-1", string? name = "Camiseta", decimal price = 19.99m, int stock = 5)
        => Product.Create(sku, name, price, stock);

    private static void AssertSingleError(ProductCreationResult result, string field, string code)
    {
        Assert.False(result.IsSuccess);
        Assert.Null(result.Product);
        var error = Assert.Single(result.Errors);
        Assert.Equal(field, error.Field);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void Create_ValidData_ReturnsNormalizedProduct()
    {
        var result = Product.Create(" abc-1 ", " Camiseta ", 19.99m, 5);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Product);
        Assert.Equal("ABC-1", result.Product.Sku);
        Assert.Equal("Camiseta", result.Product.Name);
        Assert.Equal(19.99m, result.Product.Price);
        Assert.Equal(5, result.Product.Stock);
        Assert.NotEqual(Guid.Empty, result.Product.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_EmptyOrNullSku_ReturnsOnlySkuRequired(string? sku)
        => AssertSingleError(CreateValid(sku: sku), "Sku", "sku.required");

    [Fact]
    public void Create_SkuOf2Chars_ReturnsSkuLength()
        => AssertSingleError(CreateValid(sku: "AB"), "Sku", "sku.length");

    [Fact]
    public void Create_SkuOf3Chars_IsValid()
        => Assert.True(CreateValid(sku: "ABC").IsSuccess);

    [Fact]
    public void Create_SkuOf50Chars_IsValid()
        => Assert.True(CreateValid(sku: new string('A', 50)).IsSuccess);

    [Fact]
    public void Create_SkuOf51Chars_ReturnsSkuLength()
        => AssertSingleError(CreateValid(sku: new string('A', 51)), "Sku", "sku.length");

    [Theory]
    [InlineData("AB_1")]
    [InlineData("AB 1")]
    [InlineData("AB#1")]
    public void Create_SkuWithInvalidCharacters_ReturnsSkuFormat(string sku)
        => AssertSingleError(CreateValid(sku: sku), "Sku", "sku.format");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_EmptyOrNullName_ReturnsNameRequired(string? name)
        => AssertSingleError(CreateValid(name: name), "Name", "name.required");

    [Fact]
    public void Create_NameOf200Chars_IsValid()
        => Assert.True(CreateValid(name: new string('x', 200)).IsSuccess);

    [Fact]
    public void Create_NameOf201Chars_ReturnsNameLength()
        => AssertSingleError(CreateValid(name: new string('x', 201)), "Name", "name.length");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_ZeroOrNegativePrice_ReturnsPriceNotPositive(double price)
        => AssertSingleError(CreateValid(price: (decimal)price), "Price", "price.not_positive");

    [Fact]
    public void Create_PriceWithMoreThanTwoDecimals_ReturnsPriceDecimals()
        => AssertSingleError(CreateValid(price: 1.999m), "Price", "price.decimals");

    [Fact]
    public void Create_PriceWithTwoDecimals_IsValid()
        => Assert.True(CreateValid(price: 0.01m).IsSuccess);

    [Fact]
    public void Create_NegativeStock_ReturnsStockNegative()
        => AssertSingleError(CreateValid(stock: -1), "Stock", "stock.negative");

    [Fact]
    public void Create_ZeroStock_IsValid()
        => Assert.True(CreateValid(stock: 0).IsSuccess);

    [Fact]
    public void Create_MultipleInvalidFields_AccumulatesAllErrors()
    {
        var result = Product.Create("", "Camiseta", 0m, -1);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Product);
        Assert.Equal(3, result.Errors.Count);
        Assert.Equal(
            new[] { "price.not_positive", "sku.required", "stock.negative" },
            result.Errors.Select(e => e.Code).Order().ToArray());
    }
}
