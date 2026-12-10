# SPEC 04 — Caso de uso de importación de productos desde CSV

> **Status:** implementado
> **Depends on:** SPEC 02, SPEC 03
> **Date:** 2026-12-09
> **Objective:** Crear en `Application/` el caso de uso `ImportProductsUseCase`. Parsea un CSV de productos, guarda todas las filas válidas en un solo `SaveChanges` y devuelve un reporte con las filas importadas y las rechazadas con sus motivos.

## Scope

**In:**

- Parser manual de CSV `Application/ProductCsvParser.cs`, sin librerías. Soporta UTF-8 (con o sin BOM), separador `,` y comillas RFC 4180 básicas (`"a, b"` y `""` escapado). No admite saltos de línea dentro de un campo.
- Validación de archivo: cabecera exacta `sku,name,price,stock` (sin distinguir mayúsculas, se aplica trim a cada nombre). Archivo vacío, solo cabecera o más de 5000 filas de datos → archivo rechazado entero.
- Validación de fila: número de columnas, comillas mal cerradas, conversión de `price` (`decimal`) y `stock` (`int`) con `CultureInfo.InvariantCulture`, reglas de `Product.Create` (SPEC 02).
- Control de duplicados: SKU repetido dentro del archivo (la primera fila válida gana) y SKU ya existente en la tabla `products`.
- Guardado de todas las filas válidas con un único `SaveChangesAsync`.
- Reporte `ProductImportReport` con totales, filas importadas y filas rechazadas con todos sus errores.
- Registro de `ImportProductsUseCase` como `Scoped` en `Program.cs`.
- Paquete `Microsoft.EntityFrameworkCore.Sqlite` **solo en el proyecto de tests** (aprobado por el usuario).
- Tests xUnit del parser y del caso de uso.
- Actualización de `CLAUDE.md` (existe `Application/`).

**Out of scope (for future specs):**

- Endpoint HTTP (`POST` multipart), DTOs de request/response y códigos de estado (SPEC 05).
- Actualizar productos existentes (upsert).
- Reintento fila a fila si `SaveChanges` falla por concurrencia.
- Separador `;`, cultura `es-ES`, columnas en cualquier orden o columnas extra.
- Saltos de línea dentro de campos entrecomillados.
- Procesamiento en streaming o por lotes para archivos de más de 5000 filas.
- Persistir el reporte o un historial de importaciones.
- Retirar el endpoint de ejemplo `/weatherforecast`.

## Data model

```csharp
// Application/ProductCsvRow.cs
// Fields: valores ya sin comillas, sin trim. Error: problema estructural de la fila (row.columns, row.quotes).
public sealed record ProductCsvRow(int RowNumber, IReadOnlyList<string> Fields, ProductValidationError? Error);

// Application/ProductCsvParseResult.cs
public sealed class ProductCsvParseResult
{
    public ProductValidationError? FileError { get; }   // != null => Rows vacío
    public IReadOnlyList<ProductCsvRow> Rows { get; }
}

// Application/ProductCsvParser.cs
public static class ProductCsvParser
{
    public const int MaxDataRows = 5000;
    public static Task<ProductCsvParseResult> ParseAsync(Stream csv, CancellationToken cancellationToken);
}

// Application/ProductImportReport.cs
public sealed record ImportedProductRow(int RowNumber, Guid Id, string Sku);          // Sku normalizado
public sealed record RejectedProductRow(int RowNumber, string Sku, IReadOnlyList<ProductValidationError> Errors); // Sku crudo

public sealed class ProductImportReport
{
    public ProductValidationError? FileError { get; }
    public bool IsFileRejected => FileError is not null;
    public int TotalRows { get; }                       // filas de datos no vacías
    public int ImportedCount => Imported.Count;
    public int RejectedCount => Rejected.Count;
    public IReadOnlyList<ImportedProductRow> Imported { get; }
    public IReadOnlyList<RejectedProductRow> Rejected { get; }
}

// Application/ImportProductsUseCase.cs
public sealed class ImportProductsUseCase(ShopCoreDbContext dbContext)
{
    public Task<ProductImportReport> ExecuteAsync(Stream csv, CancellationToken cancellationToken);
}
```

Códigos de error nuevos (se reutiliza `ProductValidationError(Field, Code, Message)` de SPEC 02):

| Nivel | `Field` | `Code` | Cuándo |
| --- | --- | --- | --- |
| Archivo | `File` | `file.empty` | El archivo no tiene ninguna línea no vacía |
| Archivo | `File` | `file.header` | La primera línea no vacía no es `sku,name,price,stock` |
| Archivo | `File` | `file.no_rows` | Hay cabecera pero ninguna fila de datos |
| Archivo | `File` | `file.too_many_rows` | Más de 5000 filas de datos |
| Fila | `Row` | `row.columns` | La fila no tiene exactamente 4 campos |
| Fila | `Row` | `row.quotes` | Comilla sin cerrar o texto tras la comilla de cierre |
| Fila | `Price` | `price.format` | `price` no se puede convertir a `decimal` con cultura invariante |
| Fila | `Stock` | `stock.format` | `stock` no se puede convertir a `int` con cultura invariante |
| Fila | `Sku` | `sku.duplicated_in_file` | El SKU normalizado ya apareció en una fila válida anterior (el mensaje cita esa fila) |
| Fila | `Sku` | `sku.already_exists` | El SKU normalizado ya existe en la tabla `products` |

Además se usan los códigos de dominio de SPEC 02 (`sku.*`, `name.*`, `price.not_positive`, `price.decimals`, `stock.negative`).

Convenciones:

- `RowNumber` es el número de línea física del archivo. La cabecera es la línea 1.
- Las líneas vacías o con solo espacios se ignoran. No cuentan en `TotalRows` ni en el límite, pero sí en la numeración.
- `price` admite punto decimal y signo (`NumberStyles.AllowDecimalPoint | AllowLeadingSign | AllowLeadingWhite | AllowTrailingWhite`). No admite separador de miles.
- `stock` admite `NumberStyles.Integer`.
- Si `price` o `stock` tienen error de formato, se llama a `Product.Create` con un valor válido de relleno (`1m` / `0`) solo para ese campo. Así se acumulan los errores de `Sku` y `Name`. El reporte muestra el error de formato, nunca el error del valor de relleno.
- Solo las filas que superan la validación de dominio reclaman un SKU para el control de duplicados en el archivo.
- Orden de comprobación por fila: estructura → formato + dominio → duplicado en archivo → existencia en BD. Una fila rechazada en una fase no pasa a la siguiente.
- La existencia en BD se comprueba con una sola consulta (`Products.Where(p => skus.Contains(p.Sku))`).
- `RejectedProductRow.Sku` es el primer campo tal como vino (cadena vacía si la fila no tiene campos). `ImportedProductRow.Sku` es el normalizado.
- Si hay `FileError`, no se accede a la base de datos y las listas van vacías.
- Si `SaveChangesAsync` lanza (p. ej. `DbUpdateException` por carrera en el índice único), no se guarda nada y la excepción se propaga al llamador.
- Los mensajes van en español; los tests comprueban `Field` y `Code`, nunca el texto.

## Implementation plan

1. Crear `Application/ProductImportReport.cs` con `ProductImportReport`, `ImportedProductRow` y `RejectedProductRow`. Comprobación: `dotnet build` sin errores.
2. Crear `Application/ProductCsvRow.cs`, `Application/ProductCsvParseResult.cs` y `Application/ProductCsvParser.cs`. Incluye lectura con `StreamReader` (UTF-8, detección de BOM), tokenizado de una línea con comillas, validación de cabecera, salto de líneas vacías y los cuatro errores `file.*`. Comprobación: `dotnet build` sin errores.
3. Crear `ShopCoreBatchImportApi.Tests/Application/ProductCsvParserTests.cs`. Cubre cabecera válida e inválida, `file.empty`, `file.no_rows`, `file.too_many_rows` (5001 filas), campo con coma entre comillas, `""` escapado, `row.quotes`, `row.columns`, BOM y numeración con líneas vacías. Comprobación: `dotnet test` en verde.
4. Crear `Application/ImportProductsUseCase.cs` con parseo, conversión de números, `Product.Create`, duplicados en archivo, `AddRange` y un único `SaveChangesAsync`. Registrar `builder.Services.AddScoped<ImportProductsUseCase>()` en `Program.cs`. Comprobación: `dotnet build` y la API arranca con el perfil `http`.
5. Añadir al caso de uso la consulta de SKU existentes en BD y el error `sku.already_exists`. Comprobación: `dotnet build` sin errores.
6. Añadir `Microsoft.EntityFrameworkCore.Sqlite` (versión alineada con EF Core del proyecto) a `ShopCoreBatchImportApi.Tests`. Crear `ShopCoreBatchImportApi.Tests/Application/ImportProductsUseCaseTests.cs` con un `SqliteConnection("DataSource=:memory:")` abierto por test y `EnsureCreated()`. Cubre los casos de los criterios de aceptación. Comprobación: `dotnet test` en verde.
7. Actualizar `CLAUDE.md`: `Application/` existe y contiene el caso de uso de importación. Los tests de `Application/` usan SQLite en memoria. Se corrige la línea obsoleta "No test project or linter is configured yet". Comprobación: lectura del archivo.

## Acceptance criteria

- [x] `dotnet build` desde la raíz no da errores.
- [x] `dotnet test` desde la raíz pasa todos los tests, incluidos los de SPEC 02.
- [x] `Microsoft.EntityFrameworkCore.Sqlite` solo aparece en `ShopCoreBatchImportApi.Tests.csproj`, no en el proyecto de la API.
- [x] Un CSV con cabecera y 3 filas válidas de SKU distinto devuelve `ImportedCount == 3` y `RejectedCount == 0`, y la tabla tiene 3 productos.
- [x] Un CSV con 2 filas válidas y 1 con `price` = `abc` importa 2 y rechaza la fila con `price.format`, con su `RowNumber` correcto.
- [x] Una fila con SKU vacío y `stock` = `x` se rechaza con exactamente `sku.required` y `stock.format`.
- [x] Una fila con `price` = `0` se rechaza con `price.not_positive` (regla de dominio aplicada).
- [x] Dos filas válidas con SKU `abc-1` y ` ABC-1 ` importan la primera; la segunda se rechaza con `sku.duplicated_in_file`.
- [x] Una fila inválida con SKU `ABC-1` seguida de una válida con `ABC-1` importa la válida.
- [x] Una fila cuyo SKU ya existe en la tabla se rechaza con `sku.already_exists` y el resto de filas válidas se importa.
- [x] `"Camiseta, talla M"` entre comillas se importa con `Name == "Camiseta, talla M"`.
- [x] Una fila con 3 o 5 campos se rechaza con `row.columns`.
- [x] Un archivo vacío devuelve `file.empty`. Uno con cabecera `sku;name;price;stock` devuelve `file.header`. Uno con solo cabecera devuelve `file.no_rows`. Uno con 5001 filas devuelve `file.too_many_rows`. En los cuatro casos la tabla queda sin cambios.
- [x] Con 5000 filas válidas el archivo se procesa (no se rechaza por límite).
- [x] `RowNumber` coincide con la línea física del archivo aunque haya líneas vacías intermedias.
- [x] `TotalRows == ImportedCount + RejectedCount` en todo reporte sin `FileError`.
- [x] Una importación con filas válidas ejecuta un solo `SaveChangesAsync`. Uno sin filas válidas no llama a `SaveChangesAsync`.
- [x] `ImportProductsUseCase` está registrado como `Scoped` en `Program.cs`. No existen interfaces, repositorios ni mediadores nuevos.
- [x] Ningún archivo de `Domain/` cambia.

## Decisions

- **Yes:** clase concreta `ImportProductsUseCase` que usa `ShopCoreDbContext` directamente, registrada como `Scoped`, sin interfaz. Hay un solo caso de uso y un solo origen de datos, y `DbContext` ya actúa como Repository + Unit of Work. Los tests usan una BD real (SQLite), así que no hace falta mockear. Aprobado por el usuario.
- **No:** Repository / Unit of Work. Duplicarían lo que ya da EF Core sin un segundo origen de datos que lo justifique.
- **No:** Mediator / CQRS (MediatR). Añade librería e indirección para un único caso de uso.
- **No:** interfaz `IImportProductsUseCase`. Solo serviría para mockear en un endpoint que aún no existe; se puede extraer si SPEC 05 lo necesita.
- **Yes:** objeto resultado (`ProductImportReport`) en lugar de excepciones para filas inválidas. Sigue el mismo estilo que `Product.Create` (SPEC 02). Una fila inválida es un caso esperado.
- **Yes:** reutilizar `ProductValidationError` para errores de archivo y de fila. Un solo formato `{Field, Code, Message}` en todo el reporte.
- **Yes:** parser manual con RFC 4180 básico. Nombres con comas son realistas y no hace falta aprobar una librería.
- **No:** CsvHelper. Paquete nuevo para un formato fijo de 4 columnas.
- **No:** split simple por coma. Rompe con nombres que contienen comas.
- **Yes:** parser como clase estática sin estado en `Application/`. No tiene dependencias que inyectar.
- **Yes:** cabecera obligatoria y fija `sku,name,price,stock`, separador `,`, cultura invariante. Formato predecible; los errores de cultura se detectan como `*.format`.
- **No:** separador `;` / cultura `es-ES` / columnas en cualquier orden.
- **Yes:** SKU existente en BD → fila rechazada (`sku.already_exists`). Coherente con el índice único y con que `Product` no tiene métodos de modificación.
- **No:** upsert.
- **Yes:** duplicado en archivo → la primera fila válida gana. Las demás se rechazan con referencia a la fila original.
- **No:** rechazar todas las ocurrencias.
- **Yes:** límite de 5000 filas con rechazo del archivo completo. Todo cabe en memoria y en un solo `SaveChanges`.
- **Yes:** un único `SaveChangesAsync` (transacción implícita). Si falla, la excepción se propaga y no se guarda nada.
- **No:** reintento fila a fila ante `DbUpdateException`. Complejidad para un caso de concurrencia poco probable.
- **Yes:** valores de relleno en `Product.Create` cuando `price`/`stock` no parsean. Permite reportar todos los errores de la fila sin tocar el dominio.
- **Yes:** endpoint en SPEC 05. Esta spec queda en `Application/` y se verifica con tests.
- **Yes:** tests con SQLite en memoria (`Microsoft.EntityFrameworkCore.Sqlite`, solo en el proyecto de tests). Aprobado por el usuario. Respeta el índice único de `sku`.
- **No:** EF InMemory. No aplica índices únicos.
- **No:** Testcontainers. Lento y requiere Docker para `dotnet test`.

## Risks

| Risk | Mitigation |
| --- | --- |
| Carrera: otro proceso inserta el mismo SKU entre la consulta y el `SaveChanges` | El índice único `ix_products_sku` lo impide; `DbUpdateException` se propaga y no se guarda nada. SPEC 05 decidirá el código HTTP. |
| SQLite y PostgreSQL difieren (p. ej. `decimal` se guarda como texto en SQLite) | Los tests comprueban el comportamiento del caso de uso, no el esquema. El esquema real ya se verificó en SPEC 03. |
| `Contains` con hasta 5000 SKU genera una consulta grande | Npgsql traduce `Contains` a `= ANY(@array)`, un único parámetro; 5000 está dentro de lo razonable. |
| Un archivo con saltos de línea dentro de comillas se interpreta mal | Se detecta como `row.quotes` en la línea con la comilla sin cerrar; está fuera de alcance y documentado. |
| Archivos con BOM o finales de línea `\r\n` rompen la cabecera | `StreamReader` detecta el BOM y `ReadLineAsync` maneja `\r\n`; hay tests para ambos casos. |
| Los valores de relleno se filtran al reporte como errores falsos | `1m` y `0` cumplen todas las reglas de dominio; un test comprueba que solo aparece el error `*.format`. |

## What is **not** in this spec

- Endpoint HTTP, DTOs y códigos de estado.
- Upsert de productos existentes.
- Reintento fila a fila ante fallos de concurrencia.
- Otros separadores, culturas, orden libre de columnas o saltos de línea en campos.
- Archivos de más de 5000 filas o procesamiento por lotes.
- Persistencia del reporte.

Cada una de esas, si llega, irá en su propia spec.
