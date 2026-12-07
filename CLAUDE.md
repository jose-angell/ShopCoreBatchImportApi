# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project state

ShopCoreBatchImportApi is an early-stage ASP.NET Core minimal API (.NET 10, `Microsoft.NET.Sdk.Web`, nullable + implicit usings enabled). It is currently the unmodified `dotnet new webapi` template: `ShopCoreBatchImportApi/Program.cs` contains only the sample `/weatherforecast` endpoint. There are no tests, no controllers, and no layered structure yet. The README is just the title.

The solution file is `ShopCoreBatchImportApi.slnx` (new XML solution format) at the repo root; the single project lives in `ShopCoreBatchImportApi/`.

## Commands

Run from the repo root:

- Build: `dotnet build`
- Run (HTTP on :5054): `dotnet run --project ShopCoreBatchImportApi --launch-profile http`
- Run (HTTPS on :7054, HTTP on :5054): `dotnet run --project ShopCoreBatchImportApi --launch-profile https`
- Manual requests: `ShopCoreBatchImportApi/ShopCoreBatchImportApi.http`

No test project or linter is configured yet; if one is added, document the single-test command here.

## Agent skills

`.claude/skills/` and `.agents/skills/` (untracked) hold skills installed via `skills-lock.json` from `Klerith/fernando-skills` (`spec`, `spec-impl`), a spec-driven workflow. Check these before starting feature work.
