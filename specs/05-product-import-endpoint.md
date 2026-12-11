# SPEC 05 — Endpoint HTTP de importación de productos desde CSV

> **Status:** implementado
> **Depends on:** SPEC 03, SPEC 04
> **Date:** 2026-12-11
> **Objective:** Exponer `ImportProductsUseCase` mediante `POST /api/products/import` (multipart, campo `file`), que devuelve el reporte de importación como JSON con códigos 200 / 400 / 409.

## Scope

**In:**

- `Endpoints/ProductImportEndpoints.cs` con el método de extensión `MapProductImportEndpoints(this IEndpointRouteBuilder)` y el endpoint `POST /api/products/import`.
- Recepción de `multipart/form-data` con un único campo `file` (`IFormFile?`). El endpoint llama a `.DisableAntiforgery()`.
- Validaciones de transporte en el endpoint: campo `file` ausente → 400 `file.missing`; nombre sin extensión `.csv` (sin distinguir mayúsculas) → 400 `file.extension`; tamaño > 5 MB → 400 `file.too_large`. Un archivo de 0 bytes llega al caso de uso (`file.empty`).
- DTOs de respuesta en `Endpoints/ProductImportResponse.cs`, con mapeo explícito desde `ProductImportReport`.
- Traducción de resultados: reporte sin `FileError` → 200; con `FileError` → 400 ProblemDetails con `code` = código `file.*`; `DbUpdateException` al guardar → 409 ProblemDetails con `code` = `sku.conflict`.
- Registro en `Program.cs` con `app.MapProductImportEndpoints()` y `public partial class Program;` para los tests.
- Retirada del endpoint de ejemplo `/weatherforecast` (`Program.cs`, record `WeatherForecast` y `.http`).
- Petición de ejemplo en `ShopCoreBatchImportApi.http`.
- Paquete `Microsoft.AspNetCore.Mvc.Testing` **solo en el proyecto de tests** (aprobado por el usuario).
- Tests de integración con `WebApplicationFactory<Program>` que sustituye Npgsql por SQLite en memoria.
- Actualización de `CLAUDE.md` (existe `Endpoints/`, hay endpoint, sin `/weatherforecast`).

**Out of scope (for future specs):**

- Documentación OpenAPI / Swagger.
- Autenticación y autorización.
- Importación asíncrona (cola, job en segundo plano, consulta de estado).
- Consulta o listado de productos (`GET`).
- Cuerpo `text/csv` en bruto o varios archivos por petición.
- Validación del `Content-Type` del archivo (solo se valida la extensión del nombre).
- Persistir el reporte o un historial de importaciones.
- Distinguir por `SqlState` la causa exacta de `DbUpdateException`.
- Cambios en `Application/` o `Domain/`.

## Data model

```csharp
// Endpoints/ProductImportResponse.cs
public sealed record ProductImportResponse(
    int TotalRows,
    int ImportedCount,
    int RejectedCount,
    IReadOnlyList<ImportedProductResponse> Imported,
    IReadOnlyList<RejectedProductResponse> Rejected);

public sealed record ImportedProductResponse(int RowNumber, Guid Id, string Sku);
public sealed record RejectedProductResponse(int RowNumber, string Sku, IReadOnlyList<ImportErrorResponse> Errors);
public sealed record ImportErrorResponse(string Field, string Code, string Message);

// Endpoints/ProductImportEndpoints.cs
public static class ProductImportEndpoints
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;
    public static IEndpointRouteBuilder MapProductImportEndpoints(this IEndpointRouteBuilder app);
}
```

Ejemplo de respuesta 200 (JSON camelCase, serializador por defecto):

```json
{
  "totalRows": 3,
  "importedCount": 2,
  "rejectedCount": 1,
  "imported": [{ "rowNumber": 2, "id": "…", "sku": "ABC-1" }],
  "rejected": [{ "rowNumber": 4, "sku": "x", "errors": [{ "field": "Price", "code": "price.format", "message": "…" }] }]
}
```

Ejemplo de respuesta 400 / 409 (`application/problem+json`):

```json
{ "status": 400, "title": "Archivo CSV rechazado", "detail": "<Message del error>", "code": "file.header" }
```

Tabla de respuestas:

| Situación | Status | `code` |
| --- | --- | --- |
| Archivo procesado (con o sin filas rechazadas) | 200 | — (cuerpo `ProductImportResponse`) |
| Sin campo `file` en el formulario | 400 | `file.missing` |
| `file.FileName` no termina en `.csv` (sin distinguir mayúsculas) | 400 | `file.extension` |
| `file.Length` > 5 MB | 400 | `file.too_large` |
| `report.FileError` no nulo | 400 | el de `FileError.Code` (`file.empty`, `file.header`, `file.no_rows`, `file.too_many_rows`) |
| `DbUpdateException` en `SaveChangesAsync` | 409 | `sku.conflict` |

Convenciones:

- `Field`, `Code` y `Message` se copian tal cual desde `ProductValidationError` (son `string`; p. ej. `Field = "Price"`).
- El endpoint no contiene lógica de negocio: solo valida transporte, abre `file.OpenReadStream()`, llama a `ExecuteAsync` con el `CancellationToken` de la petición y mapea el resultado.
- Las validaciones de transporte ocurren antes de llamar al caso de uso, en este orden: `file.missing` → `file.extension` → `file.too_large`. En esos casos no se accede a la BD.
- La extensión se comprueba con `Path.GetExtension(file.FileName)` y `StringComparison.OrdinalIgnoreCase`. Un nombre vacío o sin extensión se rechaza.
- Los `title` y `detail` van en español; los tests comprueban `status` y `code`, nunca el texto.
- Una petición que no es `multipart/form-data` la rechaza el propio framework (415/400); no se personaliza.

## Implementation plan

1. Crear `Endpoints/ProductImportResponse.cs` con los cuatro records y un método de mapeo desde `ProductImportReport`. Comprobación: `dotnet build` sin errores.
2. Crear `Endpoints/ProductImportEndpoints.cs` con `POST /api/products/import`, `.DisableAntiforgery()`, validación `file.missing` / `file.extension` / `file.too_large`, llamada al caso de uso y respuestas 200 / 400 (`FileError`). Registrar `app.MapProductImportEndpoints()` en `Program.cs`. Comprobación: la API arranca con el perfil `http` y un POST con un CSV válido devuelve 200 contra PostgreSQL.
3. Añadir la captura de `DbUpdateException` → 409 `sku.conflict` en el endpoint. Comprobación: `dotnet build` sin errores.
4. Retirar `/weatherforecast` y el record `WeatherForecast` de `Program.cs`; añadir `public partial class Program;`. Sustituir la petición de ejemplo del `.http` por un `POST` multipart a `/api/products/import`. Comprobación: la API arranca y la petición del `.http` devuelve 200.
5. Añadir `Microsoft.AspNetCore.Mvc.Testing` (versión 10.0.x alineada con el SDK) a `ShopCoreBatchImportApi.Tests`. Crear `ShopCoreBatchImportApi.Tests/Endpoints/ProductImportApiFactory.cs`: `WebApplicationFactory<Program>` que elimina el registro de `ShopCoreDbContext` (opciones y `IDbContextOptionsConfiguration<ShopCoreDbContext>`), registra SQLite sobre una `SqliteConnection("DataSource=:memory:")` abierta por instancia y llama a `EnsureCreated()`. Comprobación: `dotnet build` y `dotnet test` en verde.
6. Crear `ShopCoreBatchImportApi.Tests/Endpoints/ProductImportEndpointsTests.cs` con los casos 200, 400 (`file.missing`, `file.extension` con `.txt` y con `.CSV` en mayúsculas aceptado, `file.too_large`, `file.header`, `file.empty`) y 200 con filas rechazadas. Comprobación: `dotnet test` en verde.
7. Añadir el test de 409: la factory admite un `SaveChangesInterceptor` de prueba que lanza `DbUpdateException`. Comprobación: `dotnet test` en verde.
8. Actualizar `CLAUDE.md`: existe `Endpoints/`, el endpoint `POST /api/products/import`, ya no hay `/weatherforecast`, y los tests de `Endpoints/` usan `WebApplicationFactory` + SQLite. Comprobación: lectura del archivo.

## Acceptance criteria

- [x] `dotnet build` desde la raíz no da errores.
- [x] `dotnet test` desde la raíz pasa todos los tests, incluidos los de SPEC 02 y SPEC 04.
- [x] `Microsoft.AspNetCore.Mvc.Testing` y `Microsoft.EntityFrameworkCore.Sqlite` solo aparecen en `ShopCoreBatchImportApi.Tests.csproj`.
- [x] `POST /api/products/import` con un CSV de 3 filas válidas devuelve 200 con `importedCount == 3`, `rejectedCount == 0` y la tabla tiene 3 productos.
- [x] Un CSV con 2 filas válidas y 1 con `price` = `abc` devuelve 200 con `importedCount == 2` y un rechazo con `code == "price.format"` y su `rowNumber`.
- [x] Una petición multipart sin campo `file` devuelve 400 con `code == "file.missing"`.
- [x] Un archivo llamado `productos.txt` devuelve 400 con `code == "file.extension"` y la tabla queda sin cambios. Uno llamado `PRODUCTOS.CSV` se procesa.
- [x] Un archivo `.txt` de más de 5 MB devuelve `file.extension` (la extensión se comprueba antes que el tamaño).
- [x] Un archivo `.csv` de más de 5 MB devuelve 400 con `code == "file.too_large"` y la tabla queda sin cambios.
- [x] Un CSV con cabecera `sku;name;price;stock` devuelve 400 con `code == "file.header"`.
- [x] Un archivo de 0 bytes devuelve 400 con `code == "file.empty"`.
- [x] Si `SaveChangesAsync` lanza `DbUpdateException`, la respuesta es 409 con `code == "sku.conflict"`.
- [x] Las respuestas 400 y 409 tienen `Content-Type: application/problem+json`.
- [x] El JSON del 200 usa camelCase y no incluye `fileError` ni `isFileRejected`.
- [x] `/weatherforecast` devuelve 404 y no queda rastro en `Program.cs` ni en el `.http`.
- [x] La petición de `ShopCoreBatchImportApi.http` devuelve 200 contra la BD local con `docker compose up -d`.
- [x] `ProductImportEndpoints` no usa `ShopCoreDbContext` ni contiene reglas de validación de filas.
- [x] Ningún archivo de `Domain/` ni de `Application/` cambia.

## Decisions

- **Yes:** `POST /api/products/import` con `multipart/form-data` y campo `file`. Estándar para subir archivos; anunciado en SPEC 04.
- **No:** cuerpo `text/csv` en bruto o ambos formatos. Más superficie y más tests sin necesidad actual.
- **Yes:** `.DisableAntiforgery()`. Minimal API con `IFormFile` exige antiforgery por defecto; esta API no usa cookies ni formularios de navegador.
- **Yes:** 200 aunque haya filas rechazadas. El archivo se procesó; el detalle está en el reporte.
- **No:** 207 Multi-Status. Poco usado fuera de WebDAV.
- **Yes:** 400 para `FileError` y validaciones de transporte. El archivo entero es inválido.
- **No:** 422. Elegido 400 por simplicidad; un solo código para "petición inválida".
- **Yes:** 409 ante `DbUpdateException`. Es la carrera en el índice único que SPEC 04 dejó para esta spec.
- **No:** inspeccionar `SqlState` de Npgsql. Acopla el endpoint al proveedor; la única escritura posible es el insert de productos.
- **Yes:** ProblemDetails (RFC 9457) con extensión `code`. Estándar y reutiliza los códigos del reporte.
- **Yes:** límite de 5 MB comprobado con `file.Length`. Holgado para 5000 filas y corta archivos absurdos antes de leerlos.
- **Yes:** validar la extensión `.csv` del nombre (sin distinguir mayúsculas) con 400 `file.extension`. Decisión del usuario; da un error claro ante archivos equivocados (`.xlsx`, `.txt`) antes de leerlos.
- **No:** validar el `Content-Type` del archivo. Lo fija el cliente y varía entre sistemas (`text/csv`, `application/vnd.ms-excel`, `application/octet-stream`); la cabecera la valida el caso de uso.
- **Yes:** DTO propio en `Endpoints/` con mapeo explícito. El contrato HTTP no depende de la forma interna de `ProductImportReport`.
- **No:** serializar `ProductImportReport` directamente.
- **Yes:** tests con `WebApplicationFactory` + SQLite en memoria. Prueban el pipeline real (binding, antiforgery, status, JSON). Paquete aprobado por el usuario, solo en tests.
- **No:** solo verificación manual. No protege contra regresiones del contrato HTTP.
- **Yes:** test de 409 con un `SaveChangesInterceptor` que lanza `DbUpdateException`. Reproducir la carrera real no es determinista.
- **Yes:** retirar `/weatherforecast`. Ya existe un endpoint real.
- **No:** OpenAPI en esta spec. Paquete nuevo; el `.http` documenta la petición.
- **Yes:** sin interfaz para `ImportProductsUseCase`. Los tests usan la clase real con SQLite; no hace falta mockear.

## Risks

| Risk | Mitigation |
| --- | --- |
| La factory deja registrados Npgsql y SQLite a la vez ("multiple database providers") | Eliminar también `IDbContextOptionsConfiguration<ShopCoreDbContext>` antes de registrar SQLite (EF Core 9+). |
| La conexión SQLite en memoria se cierra y se pierde el esquema entre peticiones | Una `SqliteConnection` abierta por instancia de factory, cerrada en `Dispose`. |
| `UseHttpsRedirection` redirige las peticiones del `HttpClient` de test | Sin puerto HTTPS configurado en tests el middleware no redirige; si lo hiciera, se usa `BaseAddress` https en el cliente. |
| Kestrel o el límite de formularios cortan archivos grandes antes que el endpoint | Los límites por defecto (≈28,6 MB cuerpo, 128 MB multipart) superan los 5 MB; el test de `file.too_large` usa un archivo de algo más de 5 MB. |
| La extensión `.csv` no garantiza que el contenido sea CSV (y un CSV válido sin extensión se rechaza) | El caso de uso sigue validando cabecera y filas; la extensión es solo un filtro de transporte. |
| `DbUpdateException` por una causa distinta al SKU se reporta como 409 | Única escritura del endpoint es el insert de productos; documentado como decisión. |
| La connection string de Development no existe en el entorno de test | La factory sustituye el registro del `DbContext`; `UseNpgsql` nunca se ejecuta. |

## What is **not** in this spec

- OpenAPI / Swagger.
- Autenticación y autorización.
- Importación asíncrona o en segundo plano.
- Endpoints de consulta de productos.
- Cuerpo `text/csv`, varios archivos o validación del `Content-Type`.
- Persistencia del reporte.
- Cambios en `Application/` o `Domain/`.

Cada una de esas, si llega, irá en su propia spec.
