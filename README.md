# ShopCoreBatchImportApi

## Base de datos local (PostgreSQL)

La base de datos se levanta con `docker compose` usando la imagen `postgres:16-alpine`.

1. Copia la plantilla de variables de entorno (el archivo `.env` está ignorado por git):

   ```bash
   cp .env.example .env
   ```

   En PowerShell: `Copy-Item .env.example .env`

2. Ajusta los valores de `.env` si lo necesitas (`POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` y `POSTGRES_PORT`, que es el puerto del host).

3. Levanta el contenedor:

   ```bash
   docker compose up -d
   ```

Los datos se guardan en el volumen nombrado `postgres_data`, así que sobreviven a `docker compose down`.

### Migraciones (EF Core)

Con el contenedor levantado, restaura las herramientas locales (`dotnet-ef`) y aplica las migraciones:

```bash
dotnet tool restore
dotnet ef database update --project ShopCoreBatchImportApi
```

Para crear una migración nueva tras cambiar el modelo:

```bash
dotnet ef migrations add <Nombre> --project ShopCoreBatchImportApi --output-dir Migrations
```

La connection string `ConnectionStrings:ShopCore` está en `ShopCoreBatchImportApi/appsettings.Development.json` con los valores de `.env.example`. Si tu `.env` usa otro puerto o credenciales, sobrescríbela con la variable de entorno `ConnectionStrings__ShopCore`, por ejemplo en PowerShell:

```powershell
$env:ConnectionStrings__ShopCore = "Host=localhost;Port=5433;Database=shopcore;Username=shopcore;Password=otra_clave"
```

### Notas

- Si el puerto `5432` ya está ocupado por un PostgreSQL local, cambia `POSTGRES_PORT` en `.env`.
- Cambiar `POSTGRES_USER` o `POSTGRES_PASSWORD` no tiene efecto sobre un volumen ya inicializado. Para recrearlo (**borra todos los datos**): `docker compose down -v`.
