# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project state

ShopCoreBatchImportApi is an early-stage ASP.NET Core minimal API (.NET 10, `Microsoft.NET.Sdk.Web`, nullable + implicit usings enabled). `ShopCoreBatchImportApi/Program.cs` registers the services and maps a single endpoint, `POST /api/products/import` (spec 05); the sample `/weatherforecast` endpoint was removed. There are no controllers. The tests live in `ShopCoreBatchImportApi.Tests` (xUnit). The README only documents starting the local database.

A local PostgreSQL 16 database is defined in `docker-compose.yml` (spec 01). The API connects to it with EF Core + Npgsql (spec 03): `Infrastructure/ShopCoreDbContext.cs` with the `Product` mapping in `Infrastructure/Configurations/ProductConfiguration.cs`, the connection string `ConnectionStrings:ShopCore` in `appsettings.Development.json` (override with the env var `ConnectionStrings__ShopCore` if `.env` differs from `.env.example`), and the `InitialCreate` migration in `Migrations/`. Migrations are applied manually; the API does not run them at startup.

The import use case (spec 04) lives in `Application/`: `ImportProductsUseCase` (concrete class using `ShopCoreDbContext` directly, registered as `Scoped` in `Program.cs`, no interface), the manual CSV parser `ProductCsvParser` and the `ProductImportReport` result. Invalid rows are reported, not thrown; a single `SaveChangesAsync` persists all valid rows. Tests in `ShopCoreBatchImportApi.Tests/Application/` use in-memory SQLite (`Microsoft.EntityFrameworkCore.Sqlite`, referenced only by the test project) because it enforces the unique index on `sku`.

The HTTP endpoint (spec 05) lives in `Endpoints/`: `ProductImportEndpoints` (`MapProductImportEndpoints`) and the response DTOs in `ProductImportResponse.cs`, mapped explicitly from `ProductImportReport`. `POST /api/products/import` takes `multipart/form-data` with a single `file` field (`.DisableAntiforgery()`). Transport checks run before the use case, in this order: `file.missing`, `file.extension` (must end in `.csv`, case-insensitive), `file.too_large` (> 5 MB), all 400. A `FileError` from the report is also a 400, with its `file.*` code. Otherwise it returns 200 with the report, even if some rows were rejected. A `DbUpdateException` on save is a 409 with code `sku.conflict`. 400/409 bodies are ProblemDetails with an extra `code` field. Tests in `ShopCoreBatchImportApi.Tests/Endpoints/` use `WebApplicationFactory<Program>` (`Microsoft.AspNetCore.Mvc.Testing`, test project only) through `ProductImportApiFactory`, which swaps Npgsql for in-memory SQLite; set its `ThrowOnSave` to simulate a save failure.

The API documentation (spec 06) is configured in `Program.cs` and in the endpoint metadata of `ProductImportEndpoints`. `Microsoft.AspNetCore.OpenApi` generates the OpenAPI document at `/openapi/v1.json` (`AddOpenApi` with a document transformer for `info`), and `Swashbuckle.AspNetCore.SwaggerUI` (UI only, not the generator) serves Swagger UI at `/swagger`. Both routes are mapped only when the environment is Development (404 otherwise); `AddOpenApi()` itself is registered in every environment. The 400/409 response descriptions list the possible `code` values via an operation transformer; the `code` field is not in the ProblemDetails schema. `launchSettings.json` sets `launchUrl: swagger` but `launchBrowser` stays `false`. Tests are in `ShopCoreBatchImportApi.Tests/Endpoints/OpenApiDocumentTests.cs`.

The solution file is `ShopCoreBatchImportApi.slnx` (new XML solution format) at the repo root; the single project lives in `ShopCoreBatchImportApi/`.

All the folders described in "Architecture rules" below exist: `Domain/`, `Endpoints/`, `Application/`, `Infrastructure/` and `Migrations/`.

## Project goal

API that imports products from CSV files: it validates each record, controls duplicates, and generates a report with the processing results (records imported, records rejected, and the reason for each rejection).

## Architecture rules

Single project (`ShopCoreBatchImportApi/`), separated by folders (not by projects):

- `Domain/` — entities and pure business rules (e.g. `Product` and its validation). No data access and no dependencies on EF Core, ASP.NET or other infrastructure. Validations that need a database query live in `Application/`, not here.
- `Endpoints/` — classes that map the Minimal API endpoints (extension methods `MapXxxEndpoints` on `IEndpointRouteBuilder`) and their request/response DTOs.
- `Application/` — use cases / business logic (CSV parsing and validation, duplicate control, report building).
- `Infrastructure/` — `DbContext` and entity configurations using Fluent API (`IEntityTypeConfiguration<T>`), no data annotations.
- `Migrations/` — EF Core migrations generated with `dotnet ef`; do not hand-edit unless justified.

Rules:

- Endpoints only translate HTTP ⇄ use case; no business logic and no direct data access.
- Do NOT introduce patterns (Repository, Unit of Work, Mediator/CQRS, etc.) without prior user approval, only if the project justifies it. By default, use cases use the `DbContext` directly.
- New libraries or extra layers also require prior user approval.

## Commands

Run from the repo root:

- Build: `dotnet build`
- Run (HTTP on :5054): `dotnet run --project ShopCoreBatchImportApi --launch-profile http`
- Run (HTTPS on :7054, HTTP on :5054): `dotnet run --project ShopCoreBatchImportApi --launch-profile https`
- Test (all): `dotnet test`
- Test (single): `dotnet test --filter "FullyQualifiedName~ProductTests.MethodName"` (the filter matches a substring of the fully qualified test name)
- Manual requests: `ShopCoreBatchImportApi/ShopCoreBatchImportApi.http`
- API docs (Development only, with the API running): Swagger UI at `http://localhost:5054/swagger`, OpenAPI JSON at `http://localhost:5054/openapi/v1.json`
- Database setup (first time): copy `.env.example` to `.env` (git-ignored; holds `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_PORT` = host port)
- Start PostgreSQL: `docker compose up -d`
- Stop PostgreSQL: `docker compose down` (data persists in the `postgres_data` volume; `docker compose down -v` deletes it, and is needed for user/password changes to take effect)
- Restore local tools (`dotnet-ef`, first time): `dotnet tool restore`
- Apply migrations to the database: `dotnet ef database update --project ShopCoreBatchImportApi`
- Create a migration: `dotnet ef migrations add <Name> --project ShopCoreBatchImportApi --output-dir Migrations`

Tests live in `ShopCoreBatchImportApi.Tests` (xUnit); the single-test command is listed above. No linter is configured yet.

## Agent skills

`.claude/skills/` and `.agents/skills/` (untracked) hold skills installed via `skills-lock.json` from `Klerith/fernando-skills` (`spec`, `spec-impl`), a spec-driven workflow. Check these before starting feature work.

Specs live in `specs/` (e.g. `specs/01-docker-compose-postgres.md`) and are written in Spanish. Implementation happens on a `spec-NN-slug` branch, one plan step at a time, and `/spec-impl` only works on specs whose status is approved.
