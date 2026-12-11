using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using ShopCoreBatchImportApi.Application;

namespace ShopCoreBatchImportApi.Endpoints;

public static class ProductImportEndpoints
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    public static IEndpointRouteBuilder MapProductImportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/products/import", ImportAsync)
            .DisableAntiforgery()
            .WithName("ImportProducts")
            .WithTags("Products")
            .WithSummary("Importa productos desde un archivo CSV")
            .WithDescription(
                "Recibe un archivo `.csv` (máximo 5 MB y 5000 filas de datos) en el campo `file` de un formulario `multipart/form-data`. " +
                "La cabecera debe ser exactamente `sku,name,price,stock`, con separador `,` y números en cultura invariante (punto decimal). " +
                "Cada fila se valida y los SKU duplicados (en el archivo o ya existentes) se rechazan. " +
                "Devuelve 200 con el reporte aunque haya filas rechazadas; solo se devuelve 400 si el archivo entero es inválido.")
            .Produces<ProductImportResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                SetResponseDescription(operation, "200", "Archivo procesado. El reporte indica las filas importadas y las rechazadas.");
                SetResponseDescription(operation, "400",
                    "Archivo rechazado entero. El campo `code` del ProblemDetails es uno de: " +
                    "`file.missing`, `file.extension`, `file.too_large`, `file.empty`, `file.header`, `file.no_rows`, `file.too_many_rows`.");
                SetResponseDescription(operation, "409",
                    "Otro proceso insertó un SKU durante la importación y no se guardó nada. El campo `code` es `sku.conflict`.");
                return Task.CompletedTask;
            });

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

    private static void SetResponseDescription(OpenApiOperation operation, string statusCode, string description)
    {
        if (operation.Responses is not null
            && operation.Responses.TryGetValue(statusCode, out var response)
            && response is OpenApiResponse concrete)
        {
            concrete.Description = description;
        }
    }

    private static IResult RejectedFile(string code, string detail) =>
        Results.Problem(
            title: "Archivo CSV rechazado",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
