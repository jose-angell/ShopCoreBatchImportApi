using System.Text.RegularExpressions;

namespace ShopCoreBatchImportApi.Domain;

public sealed partial class Product
{
    private const int SkuMinLength = 3;
    private const int SkuMaxLength = 50;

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

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex SkuFormatRegex();
}
