#!/usr/bin/env bash
# =====================================================================
# Despliega una VERSION de las imagenes (backend + nginx) y la verifica; si falla, vuelve sola a la anterior.
#
#   ./scripts/deploy.sh 1.2.0
#   SKIP_PULL=1 ./scripts/deploy.sh 1.2.0     # imagenes ya construidas localmente (demostracion sin registro)
#
# Variables (en .env o en el entorno):
#   BACKEND_IMAGE / NGINX_IMAGE   ghcr.io/csmattias09/xchang-backend  /  ghcr.io/csmattias09/xchang-nginx
#   COMPOSE_FILES                 por defecto "-f docker-compose.yml"; para ensayar con base local y Grafana:
#                                 "-f docker-compose.yml -f docker-compose.demo-db.yml -f docker-compose.observability.yml"
#
# Pasos: guarda la version actual -> fija IMAGE_TAG en .env -> descarga las imagenes del registro ->
#        recrea las replicas -> espera los health checks -> prueba de humo exigiendo esa version.
# NOTA: en produccion (Railway) el despliegue es el nativo de la plataforma desde GitHub y el rollback es el
#       "Rollback" de cada servicio; este script es el equivalente reproducible con docker compose.
# =====================================================================
set -euo pipefail
cd "$(dirname "$0")/.."
export MSYS_NO_PATHCONV=1   # Git Bash (Windows) no debe convertir rutas

NUEVA="${1:?Uso: $0 <version>   (ej. 1.2.0)}"
COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml}"
BASE_URL="${BASE_URL:-http://localhost:5198}"
[ -f .env ] || { echo "Falta el archivo .env (copie .env.example)"; exit 1; }
mkdir -p .deploy

dc() { docker compose $COMPOSE_FILES "$@"; }
leer() { grep -E "^$1=" .env | tail -n1 | cut -d= -f2- || true; }
escribir() { if grep -qE "^$1=" .env; then sed -i.bak -E "s|^$1=.*|$1=$2|" .env && rm -f .env.bak; else echo "$1=$2" >> .env; fi; }

ANTERIOR="$(leer IMAGE_TAG)"; ANTERIOR="${ANTERIOR:-latest}"
echo "Version actual: $ANTERIOR   ->   version nueva: $NUEVA"
printf 'IMAGE_TAG=%s\n' "$ANTERIOR" > .deploy/previous.env   # rollback.sh la usa si no se le indica version

escribir IMAGE_TAG "$NUEVA"; escribir GIT_SHA "$NUEVA"

if [ "${SKIP_PULL:-0}" != "1" ] && ! dc pull backend-1 nginx; then
  echo "No se pudieron descargar las imagenes: se mantiene la version actual."
  escribir IMAGE_TAG "$ANTERIOR"; exit 1
fi

ARRANCO=0
dc up -d --no-build --remove-orphans && ARRANCO=1

echo "Esperando que los servicios esten saludables..."
LISTO=0; NO_SANOS="no arrancaron"
if [ "$ARRANCO" = 1 ]; then
  for _ in $(seq 1 40); do
    NO_SANOS="$(dc ps --format '{{.Service}} {{.Health}}' | awk '$2!="healthy" && $2!="" {print $1}' | tr '\n' ' ')"
    [ -z "$NO_SANOS" ] && { LISTO=1; break; }
    sleep 3
  done
fi

if [ "$LISTO" = 1 ] && EXPECT_VERSION="$NUEVA" bash ./scripts/smoke-test.sh "$BASE_URL"; then
  echo "$(date -Is) DEPLOY OK $NUEVA (antes $ANTERIOR)" >> .deploy/history.log
  echo "Despliegue exitoso: $NUEVA"
  exit 0
fi

echo "El despliegue de $NUEVA fallo (servicios no sanos: ${NO_SANOS:-ninguno}). Volviendo a $ANTERIOR..."
echo "$(date -Is) DEPLOY FALLIDO $NUEVA -> rollback a $ANTERIOR" >> .deploy/history.log
exec bash ./scripts/rollback.sh "$ANTERIOR"
