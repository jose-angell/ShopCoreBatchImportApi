using Microsoft.EntityFrameworkCore;
using ShopCoreBatchImportApi.Application;
using ShopCoreBatchImportApi.Endpoints;
using ShopCoreBatchImportApi.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddDbContext<ShopCoreDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("ShopCore")));

builder.Services.AddScoped<ImportProductsUseCase>();

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new()
        {
            Title = "ShopCore Batch Import API",
            Version = "v1",
            Description = "API para importar productos desde archivos CSV: valida cada fila, controla SKU duplicados y devuelve un reporte con las filas importadas y rechazadas."
        };
        return Task.CompletedTask;
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/openapi/v1.json", "ShopCore Batch Import API v1"));
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.MapProductImportEndpoints();

app.Run();

public partial class Program;
