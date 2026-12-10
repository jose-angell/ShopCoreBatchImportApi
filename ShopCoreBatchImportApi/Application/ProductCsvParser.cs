using System.Text;
using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Application;

public static class ProductCsvParser
{
    public const int MaxDataRows = 5000;

    private static readonly string[] ExpectedHeader = ["sku", "name", "price", "stock"];
    private const int ExpectedColumns = 4;

    public static async Task<ProductCsvParseResult> ParseAsync(Stream csv, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(csv, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, leaveOpen: true);

        var lineNumber = 0;
        var headerFound = false;
        var rows = new List<ProductCsvRow>();

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            lineNumber++;

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (!headerFound)
            {
                if (!IsValidHeader(line))
                {
                    return ProductCsvParseResult.Rejected(new ProductValidationError(
                        "File", "file.header", "La cabecera debe ser exactamente 'sku,name,price,stock'."));
                }

                headerFound = true;
                continue;
            }

            if (rows.Count >= MaxDataRows)
            {
                return ProductCsvParseResult.Rejected(new ProductValidationError(
                    "File", "file.too_many_rows", $"El archivo supera el máximo de {MaxDataRows} filas de datos."));
            }

            rows.Add(ParseRow(lineNumber, line));
        }

        if (!headerFound)
        {
            return ProductCsvParseResult.Rejected(new ProductValidationError(
                "File", "file.empty", "El archivo está vacío."));
        }

        if (rows.Count == 0)
        {
            return ProductCsvParseResult.Rejected(new ProductValidationError(
                "File", "file.no_rows", "El archivo solo contiene la cabecera, no hay filas de datos."));
        }

        return ProductCsvParseResult.Success(rows);
    }

    private static bool IsValidHeader(string line)
    {
        var (fields, error) = Tokenize(line);
        if (error is not null || fields.Count != ExpectedColumns)
        {
            return false;
        }

        for (var i = 0; i < ExpectedColumns; i++)
        {
            if (!string.Equals(fields[i].Trim(), ExpectedHeader[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static ProductCsvRow ParseRow(int rowNumber, string line)
    {
        var (fields, error) = Tokenize(line);

        if (error is null && fields.Count != ExpectedColumns)
        {
            error = new ProductValidationError(
                "Row", "row.columns", $"La fila tiene {fields.Count} campos y se esperaban {ExpectedColumns}.");
        }

        return new ProductCsvRow(rowNumber, fields, error);
    }

    /// <summary>
    /// Divide una línea por comas con comillas RFC 4180 básicas. Si hay un error de comillas,
    /// devuelve los campos completados hasta ese punto junto con el error <c>row.quotes</c>.
    /// </summary>
    private static (List<string> Fields, ProductValidationError? Error) Tokenize(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var i = 0;

        while (true)
        {
            current.Clear();

            if (i < line.Length && line[i] == '"')
            {
                i++;
                var closed = false;

                while (i < line.Length)
                {
                    if (line[i] == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i += 2;
                            continue;
                        }

                        closed = true;
                        i++;
                        break;
                    }

                    current.Append(line[i]);
                    i++;
                }

                if (!closed)
                {
                    return (fields, QuotesError("Hay una comilla sin cerrar."));
                }

                if (i < line.Length && line[i] != ',')
                {
                    return (fields, QuotesError("Hay texto después de la comilla de cierre."));
                }
            }
            else
            {
                while (i < line.Length && line[i] != ',')
                {
                    current.Append(line[i]);
                    i++;
                }
            }

            fields.Add(current.ToString());

            if (i >= line.Length)
            {
                return (fields, null);
            }

            i++; // salta la coma; si era la última del texto, queda un campo final vacío
        }
    }

    private static ProductValidationError QuotesError(string message) => new("Row", "row.quotes", message);
}
