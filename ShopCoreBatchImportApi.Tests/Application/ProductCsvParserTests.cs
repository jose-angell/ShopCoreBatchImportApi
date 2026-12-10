using System.Text;
using ShopCoreBatchImportApi.Application;

namespace ShopCoreBatchImportApi.Tests.Application;

public class ProductCsvParserTests
{
    private const string Header = "sku,name,price,stock";

    private static Task<ProductCsvParseResult> ParseAsync(string content, bool withBom = false)
    {
        var bytes = new UTF8Encoding(withBom).GetPreamble().Concat(Encoding.UTF8.GetBytes(content)).ToArray();
        return ParseAsync(bytes);
    }

    private static Task<ProductCsvParseResult> ParseAsync(byte[] bytes) =>
        ProductCsvParser.ParseAsync(new MemoryStream(bytes), CancellationToken.None);

    private static void AssertFileError(ProductCsvParseResult result, string code)
    {
        Assert.NotNull(result.FileError);
        Assert.Equal("File", result.FileError.Field);
        Assert.Equal(code, result.FileError.Code);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public async Task ValidHeader_ParsesRows()
    {
        var result = await ParseAsync($"{Header}\nabc-1,Camiseta,19.99,5\nabc-2,Pantalón,29.50,3\n");

        Assert.Null(result.FileError);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(["abc-1", "Camiseta", "19.99", "5"], result.Rows[0].Fields);
        Assert.Null(result.Rows[0].Error);
        Assert.Equal(["abc-2", "Pantalón", "29.50", "3"], result.Rows[1].Fields);
    }

    [Fact]
    public async Task Header_IsCaseInsensitiveAndTrimmed()
    {
        var result = await ParseAsync(" SKU , Name,PRICE , Stock\nabc-1,Camiseta,1,1");

        Assert.Null(result.FileError);
        Assert.Single(result.Rows);
    }

    [Theory]
    [InlineData("sku;name;price;stock\nabc-1;x;1;1")]
    [InlineData("sku,name,price\nabc-1,x,1")]
    [InlineData("sku,name,stock,price\nabc-1,x,1,1")]
    [InlineData("sku,name,price,stock,extra\nabc-1,x,1,1,z")]
    [InlineData("abc-1,Camiseta,19.99,5")]
    public async Task InvalidHeader_ReturnsFileHeaderError(string content)
    {
        AssertFileError(await ParseAsync(content), "file.header");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("   \r\n  \r\n")]
    public async Task EmptyFile_ReturnsFileEmptyError(string content)
    {
        AssertFileError(await ParseAsync(content), "file.empty");
    }

    [Theory]
    [InlineData(Header)]
    [InlineData(Header + "\n")]
    [InlineData(Header + "\n\n  \n")]
    public async Task OnlyHeader_ReturnsFileNoRowsError(string content)
    {
        AssertFileError(await ParseAsync(content), "file.no_rows");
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
    public async Task MoreThanMaxRows_ReturnsFileTooManyRowsError()
    {
        AssertFileError(await ParseAsync(BuildFile(ProductCsvParser.MaxDataRows + 1)), "file.too_many_rows");
    }

    [Fact]
    public async Task ExactlyMaxRows_IsAccepted()
    {
        var result = await ParseAsync(BuildFile(ProductCsvParser.MaxDataRows));

        Assert.Null(result.FileError);
        Assert.Equal(ProductCsvParser.MaxDataRows, result.Rows.Count);
    }

    [Fact]
    public async Task QuotedFieldWithComma_IsKeptAsSingleField()
    {
        var result = await ParseAsync($"{Header}\nabc-1,\"Camiseta, talla M\",19.99,5");

        var row = Assert.Single(result.Rows);
        Assert.Null(row.Error);
        Assert.Equal(["abc-1", "Camiseta, talla M", "19.99", "5"], row.Fields);
    }

    [Fact]
    public async Task EscapedQuotes_AreUnescaped()
    {
        var result = await ParseAsync($"{Header}\nabc-1,\"Pulgada 5\"\" y media\",19.99,5");

        var row = Assert.Single(result.Rows);
        Assert.Null(row.Error);
        Assert.Equal("Pulgada 5\" y media", row.Fields[1]);
    }

    [Theory]
    [InlineData("abc-1,\"Camiseta,19.99,5")]
    [InlineData("abc-1,\"Camiseta\"x,19.99,5")]
    public async Task BadQuotes_ReturnRowQuotesError(string line)
    {
        var result = await ParseAsync($"{Header}\n{line}");

        var row = Assert.Single(result.Rows);
        Assert.NotNull(row.Error);
        Assert.Equal("Row", row.Error.Field);
        Assert.Equal("row.quotes", row.Error.Code);
    }

    [Theory]
    [InlineData("abc-1,Camiseta,19.99")]
    [InlineData("abc-1,Camiseta,19.99,5,extra")]
    [InlineData("abc-1")]
    public async Task WrongColumnCount_ReturnsRowColumnsError(string line)
    {
        var result = await ParseAsync($"{Header}\n{line}");

        var row = Assert.Single(result.Rows);
        Assert.NotNull(row.Error);
        Assert.Equal("Row", row.Error.Field);
        Assert.Equal("row.columns", row.Error.Code);
    }

    [Fact]
    public async Task BadRow_DoesNotAffectOtherRows()
    {
        var result = await ParseAsync($"{Header}\nabc-1,x,1,1\nabc-2,\"x,1,1\nabc-3,x,1,1");

        Assert.Equal(3, result.Rows.Count);
        Assert.Null(result.Rows[0].Error);
        Assert.Equal("row.quotes", result.Rows[1].Error?.Code);
        Assert.Null(result.Rows[2].Error);
    }

    [Fact]
    public async Task Utf8Bom_IsIgnored()
    {
        var result = await ParseAsync($"{Header}\nabc-1,Camiseta,19.99,5", withBom: true);

        Assert.Null(result.FileError);
        Assert.Single(result.Rows);
    }

    [Fact]
    public async Task WindowsLineEndings_AreHandled()
    {
        var result = await ParseAsync($"{Header}\r\nabc-1,Camiseta,19.99,5\r\nabc-2,Pantalón,1,1\r\n");

        Assert.Null(result.FileError);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("5", result.Rows[0].Fields[3]);
    }

    [Fact]
    public async Task RowNumbers_CountEmptyLines()
    {
        var result = await ParseAsync($"\n{Header}\nabc-1,x,1,1\n\n   \nabc-2,x,1,1\n");

        Assert.Equal([3, 6], result.Rows.Select(r => r.RowNumber));
    }

    [Fact]
    public async Task HeaderOnLineOne_DataStartsAtLineTwo()
    {
        var result = await ParseAsync($"{Header}\nabc-1,x,1,1");

        Assert.Equal(2, Assert.Single(result.Rows).RowNumber);
    }

    [Fact]
    public async Task Fields_AreNotTrimmed()
    {
        var result = await ParseAsync($"{Header}\n abc-1 , Camiseta ,1,1");

        Assert.Equal([" abc-1 ", " Camiseta ", "1", "1"], result.Rows[0].Fields);
    }
}
