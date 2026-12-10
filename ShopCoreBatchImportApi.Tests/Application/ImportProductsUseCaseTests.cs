using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ShopCoreBatchImportApi.Application;
using ShopCoreBatchImportApi.Domain;
using ShopCoreBatchImportApi.Infrastructure;

namespace ShopCoreBatchImportApi.Tests.Application;

public class ImportProductsUseCaseTests : IDisposable
{
    private const string Header = "sku,name,price,stock";

    private readonly SqliteConnection _connection;
    private readonly SaveCounter _saveCounter = new();
    private readonly ShopCoreDbContext _context;
    private readonly ImportProductsUseCase _useCase;

    public ImportProductsUseCaseTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _context = NewContext(_saveCounter);
        _context.Database.EnsureCreated();
        _useCase = new ImportProductsUseCase(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private ShopCoreDbContext NewContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<ShopCoreDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options;
        return new ShopCoreDbContext(options);
    }

    private async Task<ProductImportReport> ImportAsync(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return await _useCase.ExecuteAsync(stream, CancellationToken.None);
    }

    private static string Csv(params string[] rows) => Header + "\n" + string.Join("\n", rows) + "\n";

    private async Task<List<Product>> StoredProductsAsync()
    {
        using var context = NewContext();
        return await context.Products.AsNoTracking().ToListAsync();
    }

    private async Task SeedAsync(string sku)
    {
        using var context = NewContext();
        context.Products.Add(Product.Create(sku, "Existente", 10m, 1).Product!);
        await context.SaveChangesAsync();
    }

    private static void AssertErrorCodes(RejectedProductRow row, params string[] expected)
    {
        Assert.Equal(
            expected.OrderBy(c => c),
            row.Errors.Select(e => e.Code).OrderBy(c => c));
    }

    [Fact]
    public async Task ThreeValidRows_AreImported()
    {
        var report = await ImportAsync(Csv("abc-1,Camiseta,19.99,5", "abc-2,Pantalón,29.50,3", "abc-3,Gorra,9,0"));

        Assert.Null(report.FileError);
        Assert.Equal(3, report.ImportedCount);
        Assert.Equal(0, report.RejectedCount);
        Assert.Equal(3, report.TotalRows);
        Assert.Equal(3, (await StoredProductsAsync()).Count);
        Assert.Equal(["ABC-1", "ABC-2", "ABC-3"], report.Imported.Select(i => i.Sku));
        Assert.Equal([2, 3, 4], report.Imported.Select(i => i.RowNumber));
    }

    [Fact]
    public async Task InvalidPriceFormat_IsRejectedWithOnlyFormatError()
    {
        var report = await ImportAsync(Csv("abc-1,Camiseta,19.99,5", "abc-2,Pantalón,abc,3", "abc-3,Gorra,9,0"));

        Assert.Equal(2, report.ImportedCount);
        var rejected = Assert.Single(report.Rejected);
        Assert.Equal(3, rejected.RowNumber);
        AssertErrorCodes(rejected, "price.format");
        Assert.Equal("Price", rejected.Errors[0].Field);
        Assert.Equal(2, (await StoredProductsAsync()).Count);
    }

    [Fact]
    public async Task EmptySkuAndInvalidStock_AccumulateExactlyTwoErrors()
    {
        var report = await ImportAsync(Csv(",Camiseta,19.99,x"));

        var rejected = Assert.Single(report.Rejected);
        AssertErrorCodes(rejected, "sku.required", "stock.format");
    }

    [Fact]
    public async Task InvalidPriceAndInvalidName_ReportsFormatAndNameErrorsOnly()
    {
        var report = await ImportAsync(Csv("abc-1,,abc,1"));

        AssertErrorCodes(Assert.Single(report.Rejected), "name.required", "price.format");
    }

    [Fact]
    public async Task ZeroPrice_IsRejectedByDomainRule()
    {
        var report = await ImportAsync(Csv("abc-1,Camiseta,0,5"));

        AssertErrorCodes(Assert.Single(report.Rejected), "price.not_positive");
        Assert.Empty(await StoredProductsAsync());
    }

    [Fact]
    public async Task PriceWithCommaDecimal_IsRejectedAsFormat()
    {
        var report = await ImportAsync(Csv("abc-1,Camiseta,\"19,99\",5"));

        AssertErrorCodes(Assert.Single(report.Rejected), "price.format");
    }

    [Fact]
    public async Task DuplicateSkuInFile_FirstValidWins()
    {
        var report = await ImportAsync(Csv("abc-1,Camiseta,19.99,5", " ABC-1 ,Otra,5,1"));

        var imported = Assert.Single(report.Imported);
        Assert.Equal(2, imported.RowNumber);
        var rejected = Assert.Single(report.Rejected);
        Assert.Equal(3, rejected.RowNumber);
        AssertErrorCodes(rejected, "sku.duplicated_in_file");
        Assert.Equal(" ABC-1 ", rejected.Sku);
        Assert.Single(await StoredProductsAsync());
    }

    [Fact]
    public async Task InvalidRowDoesNotClaimSku()
    {
        var report = await ImportAsync(Csv("ABC-1,Camiseta,0,5", "ABC-1,Camiseta,10,5"));

        var imported = Assert.Single(report.Imported);
        Assert.Equal(3, imported.RowNumber);
        AssertErrorCodes(Assert.Single(report.Rejected), "price.not_positive");
    }

    [Fact]
    public async Task ExistingSkuInDatabase_IsRejectedAndOthersImported()
    {
        await SeedAsync("ABC-1");

        var report = await ImportAsync(Csv("abc-1,Camiseta,19.99,5", "abc-2,Pantalón,29.50,3"));

        Assert.Equal(1, report.ImportedCount);
        Assert.Equal("ABC-2", report.Imported[0].Sku);
        var rejected = Assert.Single(report.Rejected);
        Assert.Equal(2, rejected.RowNumber);
        AssertErrorCodes(rejected, "sku.already_exists");
        Assert.Equal(2, (await StoredProductsAsync()).Count);
    }

    [Fact]
    public async Task DuplicateInFile_TakesPrecedenceOverExistingInDatabase()
    {
        await SeedAsync("ABC-2");

        var report = await ImportAsync(Csv("abc-1,A,1,1", "abc-1,B,1,1", "abc-2,C,1,1"));

        Assert.Equal(["sku.duplicated_in_file", "sku.already_exists"],
            report.Rejected.Select(r => r.Errors.Single().Code));
    }

    [Fact]
    public async Task RejectedRows_AreOrderedByRowNumber()
    {
        await SeedAsync("ABC-2");

        var report = await ImportAsync(Csv("abc-2,A,1,1", "abc-1,B,0,1", "abc-3,C,1,1"));

        Assert.Equal([2, 3], report.Rejected.Select(r => r.RowNumber));
    }

    [Fact]
    public async Task QuotedNameWithComma_IsImported()
    {
        var report = await ImportAsync(Csv("abc-1,\"Camiseta, talla M\",19.99,5"));

        Assert.Equal(1, report.ImportedCount);
        Assert.Equal("Camiseta, talla M", (await StoredProductsAsync()).Single().Name);
    }

    [Theory]
    [InlineData("abc-1,Camiseta,19.99")]
    [InlineData("abc-1,Camiseta,19.99,5,extra")]
    public async Task WrongColumnCount_IsRejectedWithRowColumns(string line)
    {
        var report = await ImportAsync(Csv(line));

        var rejected = Assert.Single(report.Rejected);
        AssertErrorCodes(rejected, "row.columns");
        Assert.Equal("abc-1", rejected.Sku);
    }

    [Fact]
    public async Task BadQuotes_IsRejectedWithRowQuotes()
    {
        var report = await ImportAsync(Csv("abc-1,\"Camiseta,19.99,5"));

        AssertErrorCodes(Assert.Single(report.Rejected), "row.quotes");
    }

    [Theory]
    [InlineData("", "file.empty")]
    [InlineData(Header + "\n", "file.no_rows")]
    [InlineData("sku;name;price;stock\nabc-1;x;1;1\n", "file.header")]
    public async Task FileErrors_RejectWholeFileAndLeaveTableUnchanged(string content, string code)
    {
        await SeedAsync("ZZZ-1");

        var report = await ImportAsync(content);

        Assert.True(report.IsFileRejected);
        Assert.Equal("File", report.FileError!.Field);
        Assert.Equal(code, report.FileError.Code);
        Assert.Empty(report.Imported);
        Assert.Empty(report.Rejected);
        Assert.Equal(0, report.TotalRows);
        Assert.Single(await StoredProductsAsync());
    }

    [Fact]
    public async Task TooManyRows_RejectsWholeFileAndLeavesTableUnchanged()
    {
        var report = await ImportAsync(BuildFile(ProductCsvParser.MaxDataRows + 1));

        Assert.Equal("file.too_many_rows", report.FileError?.Code);
        Assert.Empty(await StoredProductsAsync());
        Assert.Equal(0, _saveCounter.Count);
    }

    [Fact]
    public async Task MaxRowsValid_AreAllImported()
    {
        var report = await ImportAsync(BuildFile(ProductCsvParser.MaxDataRows));

        Assert.Null(report.FileError);
        Assert.Equal(ProductCsvParser.MaxDataRows, report.ImportedCount);
        Assert.Equal(ProductCsvParser.MaxDataRows, (await StoredProductsAsync()).Count);
    }

    private static string BuildFile(int dataRows)
    {
        var sb = new StringBuilder(Header).Append('\n');
        for (var i = 1; i <= dataRows; i++)
        {
            sb.Append($"sku-{i},Producto {i},1.00,1\n");
        }

        return sb.ToString();
    }

    [Fact]
    public async Task RowNumbers_MatchPhysicalLinesWithBlankLines()
    {
        var report = await ImportAsync($"{Header}\n\nabc-1,A,1,1\n\n\nabc-2,B,0,1\n  \nabc-3,C,1,1\n");

        Assert.Equal([3, 8], report.Imported.Select(i => i.RowNumber));
        Assert.Equal(6, Assert.Single(report.Rejected).RowNumber);
        Assert.Equal(3, report.TotalRows);
    }

    [Fact]
    public async Task TotalRows_EqualsImportedPlusRejected()
    {
        await SeedAsync("ABC-5");

        var report = await ImportAsync(Csv(
            "abc-1,A,1,1", "abc-1,A,1,1", "abc-2,B,0,1", "abc-3,C", "abc-5,E,1,1", "abc-4,D,1,1"));

        Assert.Equal(6, report.TotalRows);
        Assert.Equal(report.TotalRows, report.ImportedCount + report.RejectedCount);
    }

    [Fact]
    public async Task ValidRows_TriggerExactlyOneSaveChanges()
    {
        await ImportAsync(Csv("abc-1,A,1,1", "abc-2,B,1,1", "abc-3,C,1,1"));

        Assert.Equal(1, _saveCounter.Count);
    }

    [Fact]
    public async Task NoValidRows_DoNotCallSaveChanges()
    {
        await ImportAsync(Csv("abc-1,A,0,1", "abc-2"));

        Assert.Equal(0, _saveCounter.Count);
    }

    [Fact]
    public async Task AllRowsExistingInDatabase_DoNotCallSaveChanges()
    {
        await SeedAsync("ABC-1");

        var report = await ImportAsync(Csv("abc-1,A,1,1"));

        Assert.Equal(0, report.ImportedCount);
        Assert.Equal(0, _saveCounter.Count);
    }

    [Fact]
    public async Task PersistedProduct_MatchesImportedId()
    {
        var report = await ImportAsync(Csv(" abc-1 , Camiseta ,19.99,5"));

        var stored = Assert.Single(await StoredProductsAsync());
        Assert.Equal(report.Imported[0].Id, stored.Id);
        Assert.Equal("ABC-1", stored.Sku);
        Assert.Equal("Camiseta", stored.Name);
        Assert.Equal(19.99m, stored.Price);
        Assert.Equal(5, stored.Stock);
    }

    private sealed class SaveCounter : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
