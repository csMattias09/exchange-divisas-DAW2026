# Entrega 3 — Operación y entrega final (backend)

Esta carpeta y los archivos de la raíz que se agregaron en la Entrega 3. Todo se ejecuta con `docker compose`; en producción el despliegue lo hace Railway (ver el Word, puntos 12–16).

| Archivo | Para qué sirve |
|---|---|
| `.github/workflows/imagen.yml` | Pipeline: pruebas → imágenes `backend` y `nginx` → escaneo Trivy → publicación en GHCR (`X.Y.Z` y `sha-<commit>`). |
| `.github/workflows/verificar-despliegue.yml` | Se dispara con `deployment_status` cuando Railway termina un despliegue: `GET /health` debe reportar `sha-<commit>` en ambas réplicas; si Railway informa un despliegue fallido, deja un aviso sin fallar (un check en rojo haría que "Wait for CI" saltara los redespliegues de ese commit). Va aparte de `imagen.yml` para no bloquear a "Wait for CI" (evidencia 07). |
| `Dockerfile`, `nginx/Dockerfile` | Etiquetas OCI (`version`, `revision`, `source`), `APP_VERSION` y `HEALTHCHECK`. |
| `X-Chang.API/Program.cs` | `GET /health` ahora incluye `version`; la cola de correos se puede apagar por réplica (`BackgroundJobs__NotificacionesEnabled=false` en backend-2). |
| `nginx/default.conf.template` | Se agregó `/nginx-health` (salud del propio Nginx). |
| `docker-compose.yml` | Imágenes versionadas con `IMAGE_TAG`, `depends_on` con `service_healthy`, `name: xchang-backend`. |
| `docker-compose.demo-db.yml` | PostgreSQL local con el mismo esquema, para ensayar sin credenciales de Supabase. |
| `docker-compose.observability.yml` + `observability/` | Grafana + Loki + Promtail con el dashboard **X-Chang - Observabilidad** ya provisionado. |
| `X-Chang.API/Helpers/Telemetria.cs` + `observability/grafana-cloud/` | Producción: la API envía trazas, métricas y logs a **Grafana Cloud** con OpenTelemetry (OTLP), como en la práctica `grafana-node-demo`. Dashboard importable **X-Chang - Produccion (Grafana Cloud)**. |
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
| Logs, métricas y trazas | Grafana / Loki locales | **Grafana Cloud** (ver abajo); además `railway logs --service backend-1` o el panel **Logs** de cada servicio |

Variables del repositorio en GitHub (**Settings → Secrets and variables → Actions → Variables**): `API_BASE_URL = https://nginx-production-2603.up.railway.app` (sin `/api`; activa el workflow `Verificar despliegue`).

## Observabilidad en producción: Grafana Cloud

Mismo enfoque que la práctica del curso (`grafana-node-demo`): la API envía **trazas, métricas y logs** directamente a Grafana Cloud con OpenTelemetry, sin agentes ni contenedores extra. Sin las variables `OTEL_*` (desarrollo, pruebas, CI) no se envía nada.

1. En Grafana Cloud: **Connections → Add new connection → OpenTelemetry (OTLP)** → generar un token. Copiar el **OTLP endpoint** (termina en `/otlp`) y el valor `Authorization=Basic <base64>`.
2. En Railway, en **backend-1 y backend-2** → **Variables** → **+ New Variable** (el token es secreto: solo aquí, nunca en el repositorio).
   **Cuidado con el Raw Editor:** reemplaza la lista completa. Si se pega solo el bloque `OTEL_*`, se borran `ConnectionStrings__DefaultConnection`, `Cors__AllowedOrigins`, `FrontendSettings__BaseUrl` y, en backend-2, `BackgroundJobs__NotificacionesEnabled=false`; el despliegue nuevo falla el healthcheck (Railway mantiene el anterior). Pasó así el 4 dic: los valores se recuperaron desde la pestaña **Console** del contenedor activo (`printenv`).
   Valor de `OTEL_EXPORTER_OTLP_HEADERS`: la línea que muestra Grafana, con `Basic%20` + base64 de `INSTANCE_ID:TOKEN` (empieza con `MTk0MzQxMz`), no el token `glc_...` directo.

| Variable | Valor |
|---|---|
| `OTEL_SERVICE_NAME` | `xchang-backend` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `https://otlp-gateway-prod-XXXX.grafana.net/otlp` |
| `OTEL_EXPORTER_OTLP_HEADERS` | `Authorization=Basic%20<base64>` (`%20` en lugar del espacio) |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `http/protobuf` |
| `OTEL_METRIC_EXPORT_INTERVAL` | `10000` |

3. Cada réplica se identifica con `RAILWAY_SERVICE_NAME` (etiqueta `instance` = `backend-1` / `backend-2`) y la versión desplegada viaja como `service.version` (la misma de `GET /health`).
4. **Dashboards → New → Import** → subir `observability/grafana-cloud/xchang-grafana-cloud.json`.

Qué se envía:

| Señal | Contenido | Dónde se consulta |
|---|---|---|
| Trazas | Cada petición HTTP (sin `GET /health`), cada consulta a PostgreSQL (Npgsql), llamadas a Brevo y Groq, y el tramo propio `procesar_cola_correos` | Explore → `grafanacloud-…-traces` → `{ resource.service.name = "xchang-backend" }` |
| Métricas | `http_server_request_duration_seconds_*` (por ruta, código y réplica), `xchang_operaciones_total{operacion, resultado}` (métrica propia), memoria/GC de .NET, pool de conexiones | Explore → `grafanacloud-…-prom` |
| Logs | Logs de la API (EF Core solo Warning o mayor; el SQL ya va en las trazas) | Explore → `grafanacloud-…-logs` → `{service_name="xchang-backend"}` |


Resultado en producción (4 dic, versión `sha-9eef1c0`): las dos réplicas reportan, reparto 57/56 peticiones, p95 de 85 ms, 0 errores 5xx, logs en Loki y trazas en Tempo. Ver `docs/evidencias/08-observabilidad-grafana-cloud.txt` y la captura `08-grafana-cloud-dashboard.jpg`.
