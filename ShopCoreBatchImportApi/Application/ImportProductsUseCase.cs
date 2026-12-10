using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ShopCoreBatchImportApi.Domain;
using ShopCoreBatchImportApi.Infrastructure;

namespace ShopCoreBatchImportApi.Application;

public sealed class ImportProductsUseCase(ShopCoreDbContext dbContext)
{
    private const NumberStyles PriceStyles =
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign |
        NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

    private const NumberStyles StockStyles = NumberStyles.Integer;

    // Valores de relleno válidos para Product.Create cuando price/stock no se pueden convertir.
    private const decimal PricePlaceholder = 1m;
    private const int StockPlaceholder = 0;

    public async Task<ProductImportReport> ExecuteAsync(Stream csv, CancellationToken cancellationToken)
    {
        var parsed = await ProductCsvParser.ParseAsync(csv, cancellationToken);

        if (parsed.FileError is not null)
        {
            return new ProductImportReport(parsed.FileError, 0, [], []);
        }

        var rejected = new List<RejectedProductRow>();
        var candidates = new List<(ProductCsvRow Row, Product Product)>();
        var firstRowBySku = new Dictionary<string, int>();

        foreach (var row in parsed.Rows)
        {
            // Fase 1: estructura.
            if (row.Error is not null)
            {
                rejected.Add(Reject(row, [row.Error]));
                continue;
            }

            // Fase 2: formato + dominio.
            var errors = new List<ProductValidationError>();
            var price = ParsePrice(row.Fields[2], errors);
            var stock = ParseStock(row.Fields[3], errors);

            var creation = Product.Create(row.Fields[0], row.Fields[1], price, stock);
            errors.AddRange(creation.Errors);

            if (errors.Count > 0)
            {
                rejected.Add(Reject(row, errors));
                continue;
            }

            var product = creation.Product!;

            // Fase 3: duplicado dentro del archivo (gana la primera fila válida).
            if (firstRowBySku.TryGetValue(product.Sku, out var firstRowNumber))
            {
                rejected.Add(Reject(row, [new ProductValidationError(
                    "Sku", "sku.duplicated_in_file",
                    $"El SKU '{product.Sku}' ya aparece en la fila {firstRowNumber}.")]));
                continue;
            }

            firstRowBySku[product.Sku] = row.RowNumber;
            candidates.Add((row, product));
        }

        // Fase 4: existencia en BD (una sola consulta).
        if (candidates.Count > 0)
        {
            var skus = candidates.Select(c => c.Product.Sku).ToList();
            var existing = (await dbContext.Products
                    .Where(p => skus.Contains(p.Sku))
                    .Select(p => p.Sku)
                    .ToListAsync(cancellationToken))
                .ToHashSet();

            if (existing.Count > 0)
            {
                foreach (var (row, product) in candidates.Where(c => existing.Contains(c.Product.Sku)))
                {
                    rejected.Add(Reject(row, [new ProductValidationError(
                        "Sku", "sku.already_exists",
                        $"El SKU '{product.Sku}' ya existe en la base de datos.")]));
                }

                candidates.RemoveAll(c => existing.Contains(c.Product.Sku));
            }
        }

        var imported = candidates
            .Select(c => new ImportedProductRow(c.Row.RowNumber, c.Product.Id, c.Product.Sku))
            .ToList();

        if (candidates.Count > 0)
        {
            dbContext.Products.AddRange(candidates.Select(c => c.Product));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        rejected.Sort((a, b) => a.RowNumber.CompareTo(b.RowNumber));

        return new ProductImportReport(null, parsed.Rows.Count, imported, rejected);
    }

    private static RejectedProductRow Reject(ProductCsvRow row, IReadOnlyList<ProductValidationError> errors) =>
        new(row.RowNumber, row.Fields.Count > 0 ? row.Fields[0] : string.Empty, errors);

    private static decimal ParsePrice(string value, List<ProductValidationError> errors)
    {
        if (decimal.TryParse(value, PriceStyles, CultureInfo.InvariantCulture, out var price))
        {
            return price;
        }

        errors.Add(new ProductValidationError("Price", "price.format", "El precio no tiene un formato numérico válido."));
        return PricePlaceholder;
    }

    private static int ParseStock(string value, List<ProductValidationError> errors)
    {
        if (int.TryParse(value, StockStyles, CultureInfo.InvariantCulture, out var stock))
        {
            return stock;
        }

        errors.Add(new ProductValidationError("Stock", "stock.format", "El stock no tiene un formato entero válido."));
        return StockPlaceholder;
    }
}
