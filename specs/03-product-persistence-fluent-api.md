# SPEC 03 — Persistencia de Product con EF Core y Fluent API

> **Status:** implementado
> **Depends on:** SPEC 01, SPEC 02
> **Date:** 2026-12-08
> **Objective:** Conectar la API a PostgreSQL con EF Core, mapear la entidad `Product` mediante una configuración Fluent API y crear la tabla `products` con una migración inicial aplicada manualmente con `dotnet ef`.

## Scope

**In:**

- Paquetes NuGet `Npgsql.EntityFrameworkCore.PostgreSQL` y `Microsoft.EntityFrameworkCore.Design` en `ShopCoreBatchImportApi.csproj` (aprobados por el usuario).
- Herramienta `dotnet-ef` como tool local en `.config/dotnet-tools.json`.
- `Infrastructure/ShopCoreDbContext.cs` con `DbSet<Product> Products`.
- `Infrastructure/Configurations/ProductConfiguration.cs` (`IEntityTypeConfiguration<Product>`), cargada con `ApplyConfigurationsFromAssembly`.
- Connection string `ConnectionStrings:ShopCore` en `appsettings.Development.json`.
- Registro de `ShopCoreDbContext` en `Program.cs` con `AddDbContext` + `UseNpgsql`.
- Migración inicial `InitialCreate` en `Migrations/`.
- Documentación en `CLAUDE.md` y `README.md` de `dotnet tool restore` y `dotnet ef database update`.

**Out of scope (for future specs):**

- Casos de uso que lean o escriban productos (`Application/`).
- Control de SKU duplicados en `Application/` y traducción de la violación del índice único a un error del reporte.
- Endpoints, DTOs, parseo del CSV y reporte.
- Aplicar migraciones automáticamente al arrancar (`Database.Migrate()`).
- Tests automáticos de la configuración (de metadatos o de integración).
- Healthcheck de base de datos.
- Connection string de entornos distintos de Development.
- Retirar el endpoint de ejemplo `/weatherforecast`.

## Data model

La entidad `Product` de SPEC 02 no cambia. Se añade su mapeo:

```csharp
// Infrastructure/ShopCoreDbContext.cs
public sealed class ShopCoreDbContext(DbContextOptions<ShopCoreDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    // OnModelCreating: modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShopCoreDbContext).Assembly);
}

// Infrastructure/Configurations/ProductConfiguration.cs
public sealed class ProductConfiguration : IEntityTypeConfiguration<Product> { /* Configure(...) */ }
```

Tabla resultante `products`:

| Propiedad | Columna | Tipo PostgreSQL | Restricciones |
| --- | --- | --- | --- |
| `Id` | `id` | `uuid` | PK, `ValueGeneratedNever()` |
| `Sku` | `sku` | `varchar(50)` | `NOT NULL`, índice único `ix_products_sku` |
| `Name` | `name` | `varchar(200)` | `NOT NULL` |
| `Price` | `price` | `numeric(18,2)` | `NOT NULL` |
| `Stock` | `stock` | `integer` | `NOT NULL` |

```json
// appsettings.Development.json
"ConnectionStrings": {
  "ShopCore": "Host=localhost;Port=5432;Database=shopcore;Username=shopcore;Password=change_me"
}
```

Convenciones:

- Nombres en snake_case escritos de forma explícita con `ToTable` y `HasColumnName`, sin paquete de convenciones.
- Las longitudes (50 y 200) coinciden con las reglas de `Product.Create` de SPEC 02.
- `Id` lo genera el dominio (`Guid.NewGuid()`); la BD nunca genera la clave.
- Sin data annotations: todo el mapeo vive en `ProductConfiguration`.
- `Domain/` sigue sin `using` de EF Core; EF materializa `Product` con su constructor privado.
- La connection string usa los valores de `.env.example`. Si `.env` cambia, se sobrescribe con la variable de entorno `ConnectionStrings__ShopCore`.

## Implementation plan

1. Añadir los paquetes `Npgsql.EntityFrameworkCore.PostgreSQL` y `Microsoft.EntityFrameworkCore.Design` al proyecto de la API, con la versión compatible con .NET 10. Crear el manifiesto de tools local e instalar `dotnet-ef`. Comprobación: `dotnet build` pasa y `dotnet tool restore` + `dotnet ef --version` responden.
2. Crear `Infrastructure/ShopCoreDbContext.cs` y `Infrastructure/Configurations/ProductConfiguration.cs` con el mapeo de la tabla del modelo de datos. Comprobación: `dotnet build` sin errores.
3. Añadir `ConnectionStrings:ShopCore` a `appsettings.Development.json` y registrar `ShopCoreDbContext` en `Program.cs` con `UseNpgsql(builder.Configuration.GetConnectionString("ShopCore"))`. Comprobación: la API arranca con `dotnet run --project ShopCoreBatchImportApi --launch-profile http` y `/weatherforecast` responde.
4. Generar la migración con `dotnet ef migrations add InitialCreate --project ShopCoreBatchImportApi --output-dir Migrations`. Comprobación: existe `Migrations/*_InitialCreate.cs` y crea la tabla `products` con las columnas e índice del modelo.
5. Documentar en `CLAUDE.md` (Project state, Commands) y en `README.md` los comandos `dotnet tool restore`, `dotnet ef database update --project ShopCoreBatchImportApi` y `dotnet ef migrations add <Nombre> --project ShopCoreBatchImportApi --output-dir Migrations`. Comprobación: los comandos documentados funcionan copiados tal cual.

## Acceptance criteria

- [x] `dotnet build` desde la raíz no da errores.
- [x] `dotnet test` desde la raíz sigue pasando todos los tests de SPEC 02.
- [x] `dotnet tool restore` seguido de `dotnet ef --version` funciona en un clon limpio.
- [x] Con `docker compose up -d`, `dotnet ef database update --project ShopCoreBatchImportApi` termina sin errores.
- [x] `docker compose exec postgres psql -U shopcore -d shopcore -c "\d products"` muestra `id uuid`, `sku character varying(50)`, `name character varying(200)`, `price numeric(18,2)` y `stock integer`, todas `not null`.
- [x] La salida de `\d products` muestra la PK sobre `id` y el índice único `ix_products_sku` sobre `sku`.
- [x] Insertar dos filas con el mismo `sku` en `psql` falla por violación de unicidad.
- [x] La API arranca con el perfil `http` y `/weatherforecast` sigue respondiendo.
- [x] Ningún archivo de `Domain/` tiene `using Microsoft.EntityFrameworkCore`.
- [x] `Product` no tiene data annotations; el mapeo está solo en `ProductConfiguration`.
- [x] `CLAUDE.md` documenta los comandos de `dotnet ef` y ya no dice que la API no está conectada a la BD.

## Decisions

- **Yes:** spec completa (DbContext, configuración, connection string, registro y migración). Permite verificar el mapeo contra la BD real.
- **No:** solo DbContext y configuración. Quedaría sin forma de comprobar el esquema resultante.
- **Yes:** `Npgsql.EntityFrameworkCore.PostgreSQL` + `Microsoft.EntityFrameworkCore.Design`. Aprobados por el usuario; Design es necesario para `dotnet ef migrations`.
- **No:** `EFCore.NamingConventions`. Una dependencia más para cinco columnas.
- **Yes:** snake_case explícito (`products`, `sku`...). Idiomático en PostgreSQL y evita comillas en SQL manual.
- **No:** nombres por defecto de EF (PascalCase). Obliga a comillas dobles en cada consulta manual.
- **Yes:** tipos alineados al dominio: `varchar(50)`, `varchar(200)`, `numeric(18,2)`. La BD refuerza las mismas reglas que `Product.Create`.
- **Yes:** índice único en `sku`. Última barrera contra duplicados aunque `Application/` los controle antes.
- **No:** sin índice único. La unicidad dependería solo del código.
- **Yes:** `Id` con `ValueGeneratedNever()`. El dominio genera el `Guid` en `Create`.
- **Yes:** connection string en `appsettings.Development.json` con las credenciales de ejemplo. Son credenciales locales y públicas en `.env.example`.
- **No:** `dotnet user-secrets` o variable de entorno obligatoria. Más pasos de setup para credenciales de ejemplo.
- **Yes:** migraciones aplicadas a mano con `dotnet ef database update`. El arranque de la API no depende del estado de la BD.
- **No:** `Database.Migrate()` al arrancar.
- **Yes:** `dotnet-ef` como tool local. Todos usan la misma versión con `dotnet tool restore`.
- **No:** tool global.
- **No:** tests automáticos de la configuración. Decisión del usuario; la verificación es manual con `\d products`.
- **Yes:** `ApplyConfigurationsFromAssembly`. Las futuras configuraciones se cargan sin tocar el `DbContext`.

## Risks

| Risk | Mitigation |
| --- | --- |
| `.env` usa un puerto o credenciales distintos de `.env.example` y la conexión falla | Sobrescribir con la variable de entorno `ConnectionStrings__ShopCore`. Se documenta en el README. |
| La versión de los paquetes EF no es compatible con .NET 10 | Usar la versión mayor de EF Core que corresponde a .NET 10 para los tres (Npgsql, Design, dotnet-ef). |
| EF no puede materializar `Product` por su constructor privado | Los parámetros del constructor coinciden con las propiedades; si falla, se añade un constructor privado sin parámetros, sin tocar las reglas de `Create`. |
| Sin tests, un cambio futuro en la configuración rompe el esquema sin aviso | Cada cambio de esquema genera una migración nueva que se revisa en el PR. |
| `price.decimals` del dominio y `numeric(18,2)` divergen si cambia una regla | Ambas reglas apuntan a 2 decimales; cambiarlas exige tocar las dos y generar migración. |

## What is **not** in this spec

- Casos de uso de lectura o escritura de productos.
- Control de duplicados en `Application/`.
- Endpoints, DTOs, parseo del CSV y reporte.
- Migraciones automáticas al arrancar.
- Tests de la configuración.
- Healthcheck y entornos distintos de Development.

Cada una de esas, si llega, irá en su propia spec.
