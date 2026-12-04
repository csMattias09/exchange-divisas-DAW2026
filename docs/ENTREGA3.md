# Entrega 3 — Operación y entrega final (backend)

Esta carpeta y los archivos de la raíz que se agregaron en la Entrega 3. Todo se ejecuta con `docker compose`; en producción el despliegue lo hace Railway (ver el Word, puntos 12–16).

| Archivo | Para qué sirve |
|---|---|
| `.github/workflows/imagen.yml` | Pipeline: pruebas → imágenes `backend` y `nginx` → escaneo Trivy → publicación en GHCR (`X.Y.Z` y `sha-<commit>`). |
| `.github/workflows/verificar-despliegue.yml` | Se dispara con `deployment_status` cuando Railway termina un despliegue: `GET /health` debe reportar `sha-<commit>` en ambas réplicas; si Railway no desplegó, falla. Va aparte de `imagen.yml` para no bloquear a "Wait for CI" (evidencia 07). |
| `Dockerfile`, `nginx/Dockerfile` | Etiquetas OCI (`version`, `revision`, `source`), `APP_VERSION` y `HEALTHCHECK`. |
| `X-Chang.API/Program.cs` | `GET /health` ahora incluye `version`; la cola de correos se puede apagar por réplica (`BackgroundJobs__NotificacionesEnabled=false` en backend-2). |
| `nginx/default.conf.template` | Se agregó `/nginx-health` (salud del propio Nginx). |
| `docker-compose.yml` | Imágenes versionadas con `IMAGE_TAG`, `depends_on` con `service_healthy`, `name: xchang-backend`. |
| `docker-compose.demo-db.yml` | PostgreSQL local con el mismo esquema, para ensayar sin credenciales de Supabase. |
| `docker-compose.observability.yml` + `observability/` | Grafana + Loki + Promtail con el dashboard **X-Chang - Observabilidad** ya provisionado. |
| `database/init/` | Esquema (33 tablas, con `IDENTITY`) y catálogos para la base de demostración. |
| `scripts/smoke-test.sh` | Prueba de humo (salud, catálogo, registro, login, ruta protegida, logout). Sirve también contra producción. |
| `scripts/deploy.sh`, `scripts/rollback.sh` | Despliegan una versión etiquetada y vuelven a la anterior (automático si el despliegue falla). |
| `docs/evidencias/` | Salidas reales de los comandos usados en el informe. |

## Reproducir la demostración

```bash
cp .env.example .env     # completar GRAFANA_ADMIN_PASSWORD; SUPABASE_* pueden quedar vacíos en la demo
COMPOSE="-f docker-compose.yml -f docker-compose.demo-db.yml -f docker-compose.observability.yml"

docker compose $COMPOSE up -d --build            # backend-1, backend-2, nginx, PostgreSQL, Loki, Promtail, Grafana
bash scripts/smoke-test.sh                       # http://localhost:5198 -> todo OK
# Grafana: http://localhost:3000  (admin / GRAFANA_ADMIN_PASSWORD)  -> X-Chang -> X-Chang - Observabilidad

# Versionado y rollback (imágenes locales, sin registro):
IMAGE_TAG=1.0.0 docker compose $COMPOSE build
IMAGE_TAG=1.0.1 docker compose $COMPOSE build
export SKIP_PULL=1 COMPOSE_FILES="$COMPOSE"
bash scripts/deploy.sh 1.0.0 && bash scripts/deploy.sh 1.0.1
bash scripts/rollback.sh                         # vuelve a 1.0.0 y comprueba GET /health -> "version":"1.0.0"
```

## Producción (Railway) — equivalencias

| Acción | Local (este repo) | Railway |
|---|---|---|
| Desplegar | `scripts/deploy.sh X.Y.Z` | `git push` a `main` (Railway construye el Dockerfile; activar **Wait for CI**) |
| Verificar versión | `GET /health` → `version` | igual: `GET https://nginx-production-2603.up.railway.app/health` |
| Revertir | `scripts/rollback.sh [X.Y.Z]` | Servicio → **Deployments** → ⋮ del despliegue anterior → **Rollback** (repetir en nginx, backend-1 y backend-2) |
| Logs | Grafana / Loki | `railway logs --service backend-1` o el panel **Logs** de cada servicio |

Variables del repositorio en GitHub (**Settings → Secrets and variables → Actions → Variables**): `API_BASE_URL = https://nginx-production-2603.up.railway.app` (sin `/api`; activa el workflow `Verificar despliegue`).
