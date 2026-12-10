using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Application;

public sealed record ImportedProductRow(int RowNumber, Guid Id, string Sku);

public sealed record RejectedProductRow(int RowNumber, string Sku, IReadOnlyList<ProductValidationError> Errors);

public sealed class ProductImportReport
{
    public ProductImportReport(
        ProductValidationError? fileError,
        int totalRows,
        IReadOnlyList<ImportedProductRow> imported,
        IReadOnlyList<RejectedProductRow> rejected)
    {
        FileError = fileError;
        TotalRows = totalRows;
        Imported = imported;
        Rejected = rejected;
    }

    public ProductValidationError? FileError { get; }

    public bool IsFileRejected => FileError is not null;

    public int TotalRows { get; }

    public int ImportedCount => Imported.Count;

    public int RejectedCount => Rejected.Count;

    public IReadOnlyList<ImportedProductRow> Imported { get; }

    public IReadOnlyList<RejectedProductRow> Rejected { get; }
}
