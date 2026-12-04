#!/usr/bin/env bash
# =====================================================================
# Vuelve a una version anterior de las imagenes (rollback).
#   ./scripts/rollback.sh            # a la version previa que guardo deploy.sh
#   ./scripts/rollback.sh 1.1.0      # a una version concreta
#
# Funciona porque cada imagen publicada es INMUTABLE por etiqueta (X.Y.Z / sha-<commit>): volver atras es
# apuntar IMAGE_TAG a la etiqueta vieja y recrear las replicas, sin reconstruir nada.
# La base de datos no se revierte: los cambios de esquema deben ser retrocompatibles (expandir -> contraer).
# =====================================================================
set -euo pipefail
cd "$(dirname "$0")/.."
export MSYS_NO_PATHCONV=1

COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml}"
BASE_URL="${BASE_URL:-http://localhost:5198}"
dc() { docker compose $COMPOSE_FILES "$@"; }
escribir() { if grep -qE "^$1=" .env; then sed -i.bak -E "s|^$1=.*|$1=$2|" .env && rm -f .env.bak; else echo "$1=$2" >> .env; fi; }

if [ $# -ge 1 ]; then
  VERSION="$1"
elif [ -f .deploy/previous.env ]; then
  # shellcheck disable=SC1091
  source .deploy/previous.env; VERSION="$IMAGE_TAG"
else
  echo "No hay version previa registrada. Indique la version: $0 <version>"; exit 1
fi
[ -n "$VERSION" ] || { echo "Version vacia"; exit 1; }

echo "Rollback a la version $VERSION"
escribir IMAGE_TAG "$VERSION"; escribir GIT_SHA "$VERSION"
[ "${SKIP_PULL:-0}" = "1" ] || dc pull backend-1 nginx
dc up -d --no-build --remove-orphans

for _ in $(seq 1 40); do
  NO_SANOS="$(dc ps --format '{{.Service}} {{.Health}}' | awk '$2!="healthy" && $2!="" {print $1}' | tr '\n' ' ')"
  [ -z "$NO_SANOS" ] && break
  sleep 3
done

EXPECT_VERSION="$VERSION" bash ./scripts/smoke-test.sh "$BASE_URL"
mkdir -p .deploy
echo "$(date -Is) ROLLBACK OK $VERSION" >> .deploy/history.log
echo "Rollback completado: $VERSION"
