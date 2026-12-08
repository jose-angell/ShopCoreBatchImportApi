namespace ShopCoreBatchImportApi.Domain;

public sealed class ProductCreationResult
{
    private ProductCreationResult(Product? product, IReadOnlyList<ProductValidationError> errors)
    {
        Product = product;
        Errors = errors;
    }

    public Product? Product { get; }

    public IReadOnlyList<ProductValidationError> Errors { get; }

    public bool IsSuccess => Product is not null;

    internal static ProductCreationResult Success(Product product) => new(product, []);

    internal static ProductCreationResult Failure(IReadOnlyList<ProductValidationError> errors) => new(null, errors);
}
