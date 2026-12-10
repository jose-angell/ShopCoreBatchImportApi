using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Application;

public sealed class ProductCsvParseResult
{
    private ProductCsvParseResult(ProductValidationError? fileError, IReadOnlyList<ProductCsvRow> rows)
    {
        FileError = fileError;
        Rows = rows;
    }

    /// <summary>Si no es null, el archivo se rechaza entero y <see cref="Rows"/> está vacío.</summary>
    public ProductValidationError? FileError { get; }

    public IReadOnlyList<ProductCsvRow> Rows { get; }

    public static ProductCsvParseResult Rejected(ProductValidationError fileError) =>
        new(fileError, []);

    public static ProductCsvParseResult Success(IReadOnlyList<ProductCsvRow> rows) =>
        new(null, rows);
}
