using Microsoft.EntityFrameworkCore;
using ShopCoreBatchImportApi.Application;

namespace ShopCoreBatchImportApi.Endpoints;

public static class ProductImportEndpoints
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    public static IEndpointRouteBuilder MapProductImportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/products/import", ImportAsync)
            .DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> ImportAsync(
        IFormFile? file,
        ImportProductsUseCase useCase,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return RejectedFile("file.missing", "Falta el campo 'file' con el archivo CSV.");
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
        {
            return RejectedFile("file.extension", "El archivo debe tener la extensión .csv.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return RejectedFile("file.too_large", "El archivo supera el tamaño máximo de 5 MB.");
        }

        await using var stream = file.OpenReadStream();

        ProductImportReport report;
        try
        {
            report = await useCase.ExecuteAsync(stream, cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Results.Problem(
                title: "Conflicto al guardar los productos",
                detail: "Otro proceso insertó uno de los SKU durante la importación. No se guardó ningún producto; reintenta la importación.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = "sku.conflict" });
        }

        if (report.FileError is not null)
        {
            return RejectedFile(report.FileError.Code, report.FileError.Message);
        }

        return Results.Ok(ProductImportResponse.From(report));
    }

    private static IResult RejectedFile(string code, string detail) =>
        Results.Problem(
            title: "Archivo CSV rechazado",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
