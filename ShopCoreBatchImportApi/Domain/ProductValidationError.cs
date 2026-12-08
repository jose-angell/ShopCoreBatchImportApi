namespace ShopCoreBatchImportApi.Domain;

public sealed record ProductValidationError(string Field, string Code, string Message);
