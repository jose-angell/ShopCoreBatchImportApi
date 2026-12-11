using ShopCoreBatchImportApi.Application;
using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Endpoints;

public sealed record ProductImportResponse(
    int TotalRows,
    int ImportedCount,
    int RejectedCount,
    IReadOnlyList<ImportedProductResponse> Imported,
    IReadOnlyList<RejectedProductResponse> Rejected)
{
    public static ProductImportResponse From(ProductImportReport report) => new(
        report.TotalRows,
        report.ImportedCount,
        report.RejectedCount,
        report.Imported
            .Select(i => new ImportedProductResponse(i.RowNumber, i.Id, i.Sku))
            .ToList(),
        report.Rejected
            .Select(r => new RejectedProductResponse(
                r.RowNumber,
                r.Sku,
                r.Errors.Select(ImportErrorResponse.From).ToList()))
            .ToList());
}

public sealed record ImportedProductResponse(int RowNumber, Guid Id, string Sku);

public sealed record RejectedProductResponse(int RowNumber, string Sku, IReadOnlyList<ImportErrorResponse> Errors);

public sealed record ImportErrorResponse(string Field, string Code, string Message)
{
    public static ImportErrorResponse From(ProductValidationError error) =>
        new(error.Field, error.Code, error.Message);
}
