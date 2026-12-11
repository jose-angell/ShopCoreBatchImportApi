# SPEC 06 — Documentación OpenAPI y Swagger UI

> **Status:** implementado
> **Depends on:** SPEC 05
> **Date:** 2026-12-11
> **Objective:** Generar el documento OpenAPI de la API con `Microsoft.AspNetCore.OpenApi` en `/openapi/v1.json` y servir Swagger UI en `/swagger`, ambos solo en Development, con `POST /api/products/import` documentado por completo.

## Scope

**In:**

- Paquete `Microsoft.AspNetCore.OpenApi` (10.0.x) en el proyecto de la API (aprobado por el usuario).
- Paquete `Swashbuckle.AspNetCore.SwaggerUI` en el proyecto de la API (aprobado por el usuario). Solo la UI; el documento lo genera `Microsoft.AspNetCore.OpenApi`.
- `builder.Services.AddOpenApi()` con un document transformer que fija `info`: título `ShopCore Batch Import API`, versión `v1` y una descripción breve en español.
- `app.MapOpenApi()` (ruta por defecto `/openapi/v1.json`) y `app.UseSwaggerUI(...)` apuntando a ese documento, ambos dentro de `if (app.Environment.IsDevelopment())`.
- Metadatos de `POST /api/products/import` en `ProductImportEndpoints`: `WithName`, `WithTags`, `WithSummary`, `WithDescription`, `Produces<ProductImportResponse>(200)`, `ProducesProblem(400)`, `ProducesProblem(409)` y descripción de las respuestas 400/409 con la lista de valores de `code`.
- Cuerpo `multipart/form-data` con el campo `file` (binario) visible en el documento.
- `"launchUrl": "swagger"` en los perfiles `http` y `https` de `launchSettings.json`, sin cambiar `launchBrowser` (sigue en `false`).
- Tests de integración del documento y de la exposición por entorno.
- Actualización de `CLAUDE.md`.

**Out of scope (for future specs):**

- Autenticación de la UI o del documento.
- Exponer el documento o la UI fuera de Development.
- Ejemplos JSON de respuesta (operation transformers con `example`).
- Añadir la propiedad `code` al esquema de ProblemDetails (schema transformer).
- Generar el JSON en tiempo de build (`Microsoft.Extensions.ApiDescription.Server`) o generar clientes (NSwag, Kiota).
- Versionado de la API (`v2`, `Asp.Versioning`).
- Scalar, ReDoc u otras UIs.
- Cambios de comportamiento del endpoint, de `Application/` o de `Domain/`.

## Data model

No se introducen datos ni DTOs nuevos. Se reutiliza `ProductImportResponse` (SPEC 05) como esquema de la respuesta 200 y `ProblemDetails` como esquema de 400/409.

Rutas nuevas (solo en Development):

| Ruta | Contenido |
| --- | --- |
| `GET /openapi/v1.json` | Documento OpenAPI generado por `Microsoft.AspNetCore.OpenApi` |
| `GET /swagger` (`/swagger/index.html`) | Swagger UI cargando `/openapi/v1.json` |

Metadatos del endpoint:

| Campo | Valor |
| --- | --- |
| `operationId` (`WithName`) | `ImportProducts` |
| Tag | `Products` |
| Summary | Texto breve en español ("Importa productos desde un archivo CSV") |
| Description | Formato del CSV (cabecera `sku,name,price,stock`, separador `,`, cultura invariante, máximo 5000 filas y 5 MB) y que 200 se devuelve aunque haya filas rechazadas |
| 200 | `ProductImportResponse`, `application/json` |
| 400 | `ProblemDetails`, `application/problem+json`; la descripción lista `file.missing`, `file.extension`, `file.too_large`, `file.empty`, `file.header`, `file.no_rows`, `file.too_many_rows` |
| 409 | `ProblemDetails`, `application/problem+json`; la descripción indica `sku.conflict` |

Convenciones:

- Los textos del documento (`info.description`, summary, description, descripciones de respuesta) van en español. Los tests comprueban estructura (rutas, códigos, content types, `operationId`), nunca el texto.
- La descripción de cada respuesta se fija sobre la operación con un operation transformer local al endpoint (`AddOpenApiOperationTransformer`) o el mecanismo equivalente de `Microsoft.AspNetCore.OpenApi` 10; no se crea una carpeta ni capa nueva.
- La configuración de OpenAPI vive en `Program.cs` (registro + document transformer) y los metadatos del endpoint en `Endpoints/ProductImportEndpoints.cs`. Si el transformer de `info` pasa de unas líneas, se extrae a un método estático privado en `Program.cs`, no a una clase nueva.
- `AddOpenApi()` se registra en todos los entornos; solo el mapeo de rutas (`MapOpenApi`, `UseSwaggerUI`) depende de Development.
- Se mantiene la versión OpenAPI por defecto del paquete (3.1).

## Implementation plan

1. Añadir `Microsoft.AspNetCore.OpenApi` (10.0.x) al proyecto de la API. Registrar `builder.Services.AddOpenApi(...)` con el document transformer de `info` y `app.MapOpenApi()` dentro de `IsDevelopment()`. Comprobación: `dotnet build` sin errores y, con el perfil `http`, `GET http://localhost:5054/openapi/v1.json` devuelve 200 con el endpoint.
2. Añadir a `MapPost("/api/products/import", ...)` `WithName("ImportProducts")`, `WithTags("Products")`, `WithSummary`, `WithDescription`, `Produces<ProductImportResponse>(200)`, `ProducesProblem(400)`, `ProducesProblem(409)` y las descripciones de las respuestas 400/409 con los `code`. Comprobación: el JSON muestra las tres respuestas, el `requestBody` `multipart/form-data` con `file` binario y los textos.
3. Añadir `Swashbuckle.AspNetCore.SwaggerUI` y `app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "ShopCore Batch Import API v1"))` dentro de `IsDevelopment()`. Añadir `"launchUrl": "swagger"` a ambos perfiles de `launchSettings.json`. Comprobación: `/swagger` carga la UI y "Try it out" sube un CSV y devuelve 200 contra la BD local.
4. Crear `ShopCoreBatchImportApi.Tests/Endpoints/OpenApiDocumentTests.cs` usando `ProductImportApiFactory`: el documento en Development (200, `info.title`, ruta, `operationId`, respuestas 200/400/409 con sus content types, `multipart/form-data` con `file`), `/swagger/index.html` 200 en Development, y `/openapi/v1.json` y `/swagger/index.html` 404 con `WithWebHostBuilder(b => b.UseEnvironment("Production"))`. Comprobación: `dotnet test` en verde.
5. Actualizar `CLAUDE.md`: OpenAPI en `/openapi/v1.json` y Swagger UI en `/swagger`, solo en Development; paquetes `Microsoft.AspNetCore.OpenApi` y `Swashbuckle.AspNetCore.SwaggerUI`. Comprobación: lectura del archivo.

## Acceptance criteria

- [x] `dotnet build` desde la raíz no da errores.
- [x] `dotnet test` desde la raíz pasa todos los tests, incluidos los de SPEC 02, 04 y 05.
- [x] El proyecto de la API referencia `Microsoft.AspNetCore.OpenApi` y `Swashbuckle.AspNetCore.SwaggerUI`, y ningún otro paquete `Swashbuckle.*`, NSwag ni Scalar.
- [x] En Development, `GET /openapi/v1.json` devuelve 200 con `info.title == "ShopCore Batch Import API"` e `info.version == "v1"`.
- [x] El documento contiene `paths./api/products/import.post` con `operationId == "ImportProducts"` y el tag `Products`.
- [x] La operación declara la respuesta 200 con `application/json` y un esquema que referencia `ProductImportResponse`.
- [x] La operación declara 400 y 409 con `application/problem+json`; sus descripciones mencionan los `code` posibles.
- [x] El `requestBody` declara `multipart/form-data` con la propiedad `file` de formato binario.
- [x] En Development, `GET /swagger/index.html` devuelve 200.
- [x] En Production, `GET /openapi/v1.json` y `GET /swagger/index.html` devuelven 404.
- [x] Los perfiles `http` y `https` tienen `"launchUrl": "swagger"` y `launchBrowser` sigue en `false`.
- [x] Con la API en el perfil `http` y `docker compose up -d`, subir un CSV válido desde Swagger UI devuelve 200.
- [x] El comportamiento de `POST /api/products/import` no cambia: los tests de SPEC 05 pasan sin modificarse.
- [x] Ningún archivo de `Application/`, `Domain/`, `Infrastructure/` ni `Migrations/` cambia.

## Decisions

- **Yes:** `Microsoft.AspNetCore.OpenApi` como generador. Es el paquete oficial de .NET 10 y el que usan las plantillas actuales. Aprobado por el usuario.
- **No:** Swashbuckle completo (`Swashbuckle.AspNetCore`) como generador. Microsoft lo retiró de las plantillas desde .NET 9; dos generadores sería redundante.
- **No:** NSwag. Generación de clientes y más peso sin necesidad actual.
- **Yes:** Swagger UI con `Swashbuckle.AspNetCore.SwaggerUI` (solo la UI) en `/swagger`. Interfaz conocida que permite subir el CSV. Aprobado por el usuario.
- **No:** Scalar. Válido, pero el usuario eligió Swagger UI.
- **No:** solo JSON sin UI. El `.http` ya cubre peticiones manuales, pero la UI facilita explorar el contrato.
- **Yes:** documento y UI solo en Development. La API no tiene autenticación; no se publica el contrato en producción.
- **Yes:** documentación completa del endpoint (nombre, tag, summary, description, 200/400/409, multipart). El endpoint tiene muchos códigos de error; sin descripción el documento no explica cuándo ocurren.
- **No:** ejemplos JSON en el documento. Más código para mantener; SPEC 05 ya fija los ejemplos.
- **Yes:** códigos `code` listados en la descripción de las respuestas 400/409. Sin transformers de esquema.
- **No:** propiedad `code` en el esquema de ProblemDetails. Más preciso, pero más código; se puede añadir en otra spec.
- **Yes:** `info` personalizado con título, versión y descripción. Coste mínimo y el documento se identifica bien.
- **Yes:** `launchUrl: swagger` sin abrir el navegador. Los IDE lo usan si se activa; `dotnet run` no cambia.
- **Yes:** tests de documento y de entorno con `WebApplicationFactory`. Protegen el contrato documentado y que no se exponga fuera de Development.
- **No:** generar el JSON en build ni clientes. Fuera de la necesidad actual.
- **Yes:** OpenAPI 3.1 (versión por defecto del paquete). Se cambia a 3.0 solo si Swagger UI no lo renderiza bien (ver riesgos).

## Risks

| Risk | Mitigation |
| --- | --- |
| Swagger UI no renderiza bien algún detalle de OpenAPI 3.1 | Configurar `options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0` en `AddOpenApi` y anotarlo como decisión. |
| `IFormFile?` no aparece como `multipart/form-data` con `file` binario en el documento | Añadir `.Accepts<IFormFile>("multipart/form-data")` al endpoint; el test del `requestBody` lo detecta. |
| La versión de `Swashbuckle.AspNetCore.SwaggerUI` no es compatible con .NET 10 | Usar la última versión estable que declare `net10.0` o `netstandard`; es solo middleware de archivos estáticos. |
| `WithWebHostBuilder` con entorno Production intenta usar la connection string de Npgsql | La factory sustituye el `DbContext` en cualquier entorno; los tests de 404 no tocan la BD. |
| `UseHttpsRedirection` redirige `/swagger` en tests | Sin puerto HTTPS configurado en tests no redirige (igual que en SPEC 05). |
| Los metadatos (`ProducesProblem`, etc.) alteran las respuestas reales | Solo afectan al documento; los tests de SPEC 05 deben pasar sin cambios. |

## What is **not** in this spec

- Autenticación de la documentación o exposición fuera de Development.
- Ejemplos de respuesta y propiedad `code` en el esquema.
- Generación del documento en build o de clientes.
- Versionado de la API.
- Otras UIs (Scalar, ReDoc).
- Cambios de comportamiento del endpoint o en `Application/`, `Domain/`, `Infrastructure/`, `Migrations/`.

Cada una de esas, si llega, irá en su propia spec.
