# SPEC 02 — Entidad de dominio Product

> **Status:** implemented
> **Depends on:** —
> **Date:** 2026-12-07
> **Objective:** Crear la entidad `Product` en la carpeta `Domain/` con una factory que valida SKU, nombre, precio y stock, y devuelve todos los errores encontrados sin lanzar excepciones.

## Scope

**In:**

- Carpeta `ShopCoreBatchImportApi/Domain/` documentada en `CLAUDE.md` como parte de las reglas de arquitectura.
- Entidad `Product` con `Id` (`Guid`), `Sku`, `Name`, `Price` (`decimal`) y `Stock` (`int`), con setters privados.
- Factory `Product.Create(string sku, string name, decimal price, int stock)` que valida y normaliza.
- Record `ProductValidationError(string Field, string Code, string Message)`.
- Tipo de resultado `ProductCreationResult` con el `Product` creado o la lista de errores.
- Proyecto de tests xUnit `ShopCoreBatchImportApi.Tests`, añadido a `ShopCoreBatchImportApi.slnx`, con tests unitarios de `Product`.
- Comandos `dotnet test` y de un solo test documentados en `CLAUDE.md`.

**Out of scope (for future specs):**

- EF Core, Npgsql, `DbContext`, configuración Fluent API y migraciones.
- Validaciones que requieren base de datos (SKU ya existente). Irán en `Application/`, fuera del dominio.
- Detección de SKU duplicados dentro del mismo archivo CSV.
- Parseo del CSV y conversión de texto a `decimal`/`int` (incluidos sus errores de formato).
- Endpoints, DTOs y reporte de resultados.
- Métodos para modificar un producto existente (actualizar precio o stock).

## Data model

```csharp
// Domain/Product.cs
public sealed class Product
{
    public Guid Id { get; private set; }
    public string Sku { get; private set; }      // normalizado: trim + mayúsculas
    public string Name { get; private set; }     // trim
    public decimal Price { get; private set; }
    public int Stock { get; private set; }

    public static ProductCreationResult Create(string sku, string name, decimal price, int stock);
}

// Domain/ProductValidationError.cs
public sealed record ProductValidationError(string Field, string Code, string Message);

// Domain/ProductCreationResult.cs
// Éxito: Product != null y Errors vacío. Fallo: Product == null y Errors con al menos un elemento.
public sealed class ProductCreationResult
{
    public Product? Product { get; }
    public IReadOnlyList<ProductValidationError> Errors { get; }
    public bool IsSuccess => Product is not null;
}
```

Reglas de validación (se evalúan todas; los errores se acumulan):

| Campo | Normalización | Regla | Código de error |
| --- | --- | --- | --- |
| `Sku` | `Trim()` + `ToUpperInvariant()` | No vacío | `sku.required` |
| `Sku` | — | Longitud entre 3 y 50 | `sku.length` |
| `Sku` | — | Solo `A-Z`, `0-9` y `-` | `sku.format` |
| `Name` | `Trim()` | No vacío | `name.required` |
| `Name` | — | Máximo 200 caracteres | `name.length` |
| `Price` | — | Mayor que 0 | `price.not_positive` |
| `Price` | — | Máximo 2 decimales | `price.decimals` |
| `Stock` | — | Mayor o igual a 0 | `stock.negative` |

Convenciones:

- Un `sku` o `name` nulo se trata como vacío (`sku.required` / `name.required`).
- Un SKU vacío solo genera `sku.required`, no `sku.length` ni `sku.format`.
- El `Field` del error usa el nombre de la propiedad: `Sku`, `Name`, `Price`, `Stock`.
- Los mensajes (`Message`) van en español; los tests comprueban `Field` y `Code`, nunca el texto.
- `Id` se genera con `Guid.NewGuid()` dentro de `Create`.
- El dominio no tiene dependencias de EF Core, ASP.NET ni de ningún paquete externo.

## Implementation plan

1. Documentar en `CLAUDE.md` la carpeta `Domain/` (entidades y reglas de negocio puras, sin acceso a datos ni dependencias de infraestructura; las validaciones que requieren BD viven en `Application/`). Comprobación: `dotnet build` sigue pasando.
2. Crear `Domain/ProductValidationError.cs`, `Domain/ProductCreationResult.cs` y `Domain/Product.cs` con `Create` validando solo el SKU (normalización y los tres códigos `sku.*`). Comprobación: `dotnet build` sin errores.
3. Añadir a `Product.Create` las reglas de nombre, precio y stock de la tabla. Comprobación: `dotnet build` sin errores.
4. Crear el proyecto `ShopCoreBatchImportApi.Tests` (xUnit) con referencia al proyecto de la API, añadirlo a `ShopCoreBatchImportApi.slnx` y documentar `dotnet test` y el comando de un solo test en `CLAUDE.md`. Comprobación: `dotnet test` ejecuta sin errores.
5. Escribir los tests de `Product.Create`: caso válido, una prueba por cada código de error, normalización del SKU y acumulación de varios errores. Comprobación: `dotnet test` en verde.

## Acceptance criteria

- [x] `dotnet build` desde la raíz no da errores.
- [x] `dotnet test` desde la raíz pasa todos los tests.
- [x] `Product.Create(" abc-1 ", " Camiseta ", 19.99m, 5)` devuelve éxito con `Sku == "ABC-1"` y `Name == "Camiseta"`.
- [x] `Product.Create` con un SKU vacío o nulo devuelve únicamente el error `sku.required` para `Sku`.
- [x] Un SKU de 2 caracteres devuelve `sku.length`; uno de 51 también.
- [x] Un SKU con espacios o símbolos distintos de `-` (p. ej. `AB_1`) devuelve `sku.format`.
- [x] Un nombre vacío devuelve `name.required`; uno de 201 caracteres devuelve `name.length`.
- [x] Un precio de `0` o negativo devuelve `price.not_positive`; un precio de `1.999m` devuelve `price.decimals`.
- [x] Un stock de `-1` devuelve `stock.negative`; un stock de `0` es válido.
- [x] Una llamada con SKU vacío, precio `0` y stock `-1` devuelve exactamente tres errores.
- [x] Un resultado fallido tiene `Product == null`; uno exitoso tiene `Errors` vacío.
- [x] Los archivos de `Domain/` no tienen `using` de `Microsoft.EntityFrameworkCore` ni de `Microsoft.AspNetCore`.
- [x] `CLAUDE.md` documenta `Domain/` y el comando de un solo test.

## Decisions

- **Yes:** carpeta `Domain/` dentro del proyecto único, documentada en `CLAUDE.md`. Mantiene la separación por carpetas ya definida y deja la regla escrita para futuras specs.
- **No:** crear la carpeta sin documentarla. Las reglas de arquitectura quedarían incompletas.
- **Yes:** factory `Product.Create` que devuelve un resultado con la lista de errores. El reporte del CSV necesita todos los motivos de rechazo de una fila, no solo el primero.
- **No:** constructor que lanza excepción. Informa un solo error por fila y usa excepciones para un caso esperado.
- **No:** entidad anémica con el validador en `Application/`. Las reglas que no necesitan BD pertenecen al dominio.
- **Yes:** `ProductValidationError(Field, Code, Message)`. El reporte puede agrupar por código y los tests no dependen del texto.
- **No:** lista de strings como errores. Frágil para tests y para agrupar.
- **Yes:** `Create` recibe tipos ya convertidos (`decimal`, `int`). El dominio no conoce detalles del CSV como la cultura o el separador decimal.
- **No:** `Create` con strings crudos del CSV. Mezcla parseo con reglas de negocio.
- **Yes:** `Id` de tipo `Guid` y SKU como clave de negocio. Un cambio de SKU no obligaría a cambiar la clave primaria.
- **No:** SKU como clave primaria.
- **Yes:** persistencia en otra spec. Mantiene esta spec pequeña y verificable sin base de datos.
- **Yes:** SKU normalizado (`Trim` + mayúsculas) con formato `A-Z`, `0-9` y `-`, longitud 3–50. Evita duplicados como `abc-1` y `ABC-1 `.
- **Yes:** precio mayor que 0 con máximo 2 decimales; stock mayor o igual a 0. Descartado permitir precio 0.
- **Yes:** proyecto xUnit nuevo. Aprobado por el usuario como nueva librería de tests.
- **No:** sin tests. Las reglas de validación necesitan verificación automática.

## Risks

| Risk | Mitigation |
| --- | --- |
| El parser del CSV entrega un precio con más de 2 decimales (p. ej. `10.999`) y se rechaza la fila | Es el comportamiento buscado (`price.decimals`); el reporte lo mostrará como motivo de rechazo. |
| La normalización a mayúsculas hace que dos SKU distintos en el CSV colisionen (`abc-1` y `ABC-1`) | La detección de duplicados (otra spec) debe comparar el SKU ya normalizado de `Product`. |
| El orden de los códigos de error en la lista cambia y rompe tests o el reporte | Los tests comprueban el conjunto de `Field` y `Code`, no el orden. |

## What is **not** in this spec

- EF Core, `DbContext`, Fluent API y migraciones.
- Validaciones con consulta a base de datos y detección de duplicados.
- Parseo del CSV y conversión de texto a número.
- Endpoints, DTOs y reporte de resultados.
- Modificación de productos existentes.

Cada una de esas, si llega, irá en su propia spec.
