using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Application;

/// <summary>
/// Fila de datos del CSV. <paramref name="Fields"/> contiene los valores ya sin comillas y sin trim.
/// <paramref name="Error"/> es un problema estructural de la fila (row.columns, row.quotes).
/// </summary>
public sealed record ProductCsvRow(int RowNumber, IReadOnlyList<string> Fields, ProductValidationError? Error);
