using Microsoft.EntityFrameworkCore;
using ShopCoreBatchImportApi.Application;
using ShopCoreBatchImportApi.Endpoints;
using ShopCoreBatchImportApi.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddDbContext<ShopCoreDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("ShopCore")));

builder.Services.AddScoped<ImportProductsUseCase>();

var app = builder.Build();

// Configure the HTTP request pipeline.

app.UseHttpsRedirection();

app.MapProductImportEndpoints();

app.Run();

public partial class Program;
