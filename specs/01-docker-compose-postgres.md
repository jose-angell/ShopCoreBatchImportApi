# SPEC 01 — Docker Compose para PostgreSQL

> **Status:** implemented
> **Depends on:** —
> **Date:** 2026-12-06
> **Objective:** Levantar una base de datos PostgreSQL local con `docker compose`, con credenciales y puerto leídos de `.env` y los datos persistidos en un volumen nombrado.

## Scope

**In:**

- `docker-compose.yml` en la raíz del repo con un único servicio `postgres`.
- Imagen `postgres:16-alpine`.
- `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` y el puerto del host leídos de `.env`.
- Volumen nombrado `postgres_data` montado en `/var/lib/postgresql/data`.
- `.env.example` versionado con valores de ejemplo.
- `.env` añadido a `.gitignore`.

**Out of scope (for future specs):**

- Conectar la API a la base de datos (connection string, Npgsql, EF Core).
- Migraciones o scripts SQL de inicialización.
- Healthcheck, `restart` y `container_name`.
- Contenerizar la propia API.
- Herramientas de administración (pgAdmin, Adminer).

## Data model

Esta feature no introduce estructuras de datos de la aplicación. Solo define variables de entorno:

```dotenv
# .env.example
POSTGRES_DB=shopcore
POSTGRES_USER=shopcore
POSTGRES_PASSWORD=change_me
POSTGRES_PORT=5432
```

Convenciones:

- `POSTGRES_PORT` es el puerto del **host**. El puerto del contenedor siempre es `5432`, así que el mapeo queda `"${POSTGRES_PORT}:5432"`.
- El volumen se llama `postgres_data`.

## Implementation plan

1. Añadir `.env` a `.gitignore`. Comprobación: `git check-ignore .env` devuelve `.env`.
2. Crear `.env.example` con las cuatro variables del modelo de datos.
3. Crear `docker-compose.yml` con el servicio `postgres` (`image: postgres:16-alpine`), las variables `${POSTGRES_DB}`, `${POSTGRES_USER}` y `${POSTGRES_PASSWORD}` en `environment`, el puerto `"${POSTGRES_PORT}:5432"` y el volumen `postgres_data:/var/lib/postgresql/data`. Declarar `postgres_data` en la sección `volumes:` de primer nivel.
4. Documentar en `README.md` el arranque: copiar `.env.example` a `.env` y ejecutar `docker compose up -d`.

## Acceptance criteria

- [x] `docker compose config` con un `.env` copiado de `.env.example` no da errores y muestra los valores sustituidos.
- [x] `docker compose up -d` levanta un contenedor de `postgres:16-alpine` en estado `running`.
- [x] `docker compose exec postgres psql -U <POSTGRES_USER> -d <POSTGRES_DB> -c "select 1"` devuelve `1`.
- [x] El puerto del host coincide con `POSTGRES_PORT` de `.env`.
- [x] Una tabla creada sigue existiendo tras `docker compose down` + `docker compose up -d`.
- [x] `git status` no muestra `.env`, y `.env.example` sí está versionado.
- [x] `docker-compose.yml` no contiene ninguna credencial escrita a mano.

## Decisions

- **Yes:** `postgres:16-alpine`. Lo eligió el usuario: versión probada y con una imagen ligera.
- **No:** `postgres:17`. Descartada a favor de la 16.
- **Yes:** volumen nombrado. Evita problemas de permisos y de sincronización de OneDrive en Windows.
- **No:** bind mount `./postgres-data`. El repo vive en OneDrive y sincronizaría los archivos de la BD.
- **Yes:** `.env` ignorado + `.env.example` versionado. Las credenciales no llegan a git y la plantilla documenta las variables.
- **Yes:** `docker-compose.yml` en la raíz, solo con la BD. La integración con la API va en otra spec.
- **Yes:** una sola variable `POSTGRES_PORT` para el puerto del host. El puerto interno queda fijo en `5432`.

## Risks

| Risk | Mitigation |
| --- | --- |
| El puerto 5432 ya está ocupado por un PostgreSQL local | Cambiar `POSTGRES_PORT` en `.env`. |
| Cambiar `POSTGRES_USER`/`POSTGRES_PASSWORD` no tiene efecto con un volumen ya inicializado | Ejecutar `docker compose down -v` para recrear el volumen. Se documenta en el README. |
| Falta `.env` y las variables quedan vacías | El README indica copiar `.env.example` primero. |

## What is **not** in this spec

- Conexión de la API a la BD (Npgsql / EF Core / connection string).
- Migraciones y scripts de inicialización.
- Healthcheck, restart policy y container_name.
- Dockerizar la API.
- pgAdmin u otras herramientas de administración.

Cada una de esas, si llega, irá en su propia spec.
