using System.Text.RegularExpressions;

namespace ShopCoreBatchImportApi.Domain;

public sealed partial class Product
{
    private const int SkuMinLength = 3;
    private const int SkuMaxLength = 50;
    private const int NameMaxLength = 200;
    private const int PriceMaxDecimals = 2;

    private Product(Guid id, string sku, string name, decimal price, int stock)
    {
        Id = id;
        Sku = sku;
        Name = name;
        Price = price;
        Stock = stock;
    }

    public Guid Id { get; private set; }

    public string Sku { get; private set; }

    public string Name { get; private set; }

    public decimal Price { get; private set; }

    public int Stock { get; private set; }

    public static ProductCreationResult Create(string? sku, string? name, decimal price, int stock)
    {
        var errors = new List<ProductValidationError>();

        var normalizedSku = (sku ?? string.Empty).Trim().ToUpperInvariant();
        ValidateSku(normalizedSku, errors);

        var normalizedName = (name ?? string.Empty).Trim();
        ValidateName(normalizedName, errors);

        ValidatePrice(price, errors);
        ValidateStock(stock, errors);

        if (errors.Count > 0)
        {
            return ProductCreationResult.Failure(errors);
        }

        return ProductCreationResult.Success(
            new Product(Guid.NewGuid(), normalizedSku, normalizedName, price, stock));
    }

    private static void ValidateSku(string sku, List<ProductValidationError> errors)
    {
        if (sku.Length == 0)
        {
            errors.Add(new ProductValidationError(nameof(Sku), "sku.required", "El SKU es obligatorio."));
            return;
        }

        if (sku.Length < SkuMinLength || sku.Length > SkuMaxLength)
        {
            errors.Add(new ProductValidationError(
                nameof(Sku), "sku.length", $"El SKU debe tener entre {SkuMinLength} y {SkuMaxLength} caracteres."));
        }

        if (!SkuFormatRegex().IsMatch(sku))
        {
            errors.Add(new ProductValidationError(
                nameof(Sku), "sku.format", "El SKU solo puede contener letras, dígitos y guiones."));
        }
    }

    private static void ValidateName(string name, List<ProductValidationError> errors)
    {
        if (name.Length == 0)
        {
            errors.Add(new ProductValidationError(nameof(Name), "name.required", "El nombre es obligatorio."));
            return;
        }

        if (name.Length > NameMaxLength)
        {
            errors.Add(new ProductValidationError(
                nameof(Name), "name.length", $"El nombre no puede superar {NameMaxLength} caracteres."));
        }
    }

    private static void ValidatePrice(decimal price, List<ProductValidationError> errors)
    {
        if (price <= 0)
        {
            errors.Add(new ProductValidationError(nameof(Price), "price.not_positive", "El precio debe ser mayor que 0."));
        }

        if (decimal.Round(price, PriceMaxDecimals) != price)
        {
            errors.Add(new ProductValidationError(
                nameof(Price), "price.decimals", $"El precio admite como máximo {PriceMaxDecimals} decimales."));
        }
    }

    private static void ValidateStock(int stock, List<ProductValidationError> errors)
    {
        if (stock < 0)
        {
            errors.Add(new ProductValidationError(nameof(Stock), "stock.negative", "El stock no puede ser negativo."));
        }
    }

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex SkuFormatRegex();
}
