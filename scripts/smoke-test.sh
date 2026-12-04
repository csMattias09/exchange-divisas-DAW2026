#!/usr/bin/env bash
# =====================================================================
# Prueba de humo del backend: Nginx -> replicas de la API -> base de datos.
#
#   ./scripts/smoke-test.sh                                  # contra http://localhost:5198 (Nginx del compose)
#   ./scripts/smoke-test.sh https://nginx-production-2603.up.railway.app   # contra produccion (Railway)
#   EXPECT_VERSION=1.2.0 ./scripts/smoke-test.sh             # ademas exige que /health reporte esa version
#
# Registra un usuario de prueba "smokeNNNN" (en produccion deja una fila en la base: usar con criterio).
# Requiere bash y curl (Git Bash en Windows sirve). Sale con 0 solo si todo paso.
# =====================================================================
set -u

BASE="${1:-${BASE_URL:-http://localhost:5198}}"
BASE="${BASE%/}"
FALLOS=0
STAMP="$(date +%s)"
USUARIO="smoke${STAMP: -8}"
CLAVE="Smoke-Test-${STAMP}"

ok()    { printf '  [ OK  ] %s\n' "$1"; }
fallo() { printf '  [FALLO] %s\n' "$1"; FALLOS=$((FALLOS + 1)); }

# curl: deja el cuerpo en $CUERPO y el codigo HTTP en $CODIGO (sin archivos temporales).
llamar() {
  local metodo="$1" ruta="$2" datos="${3:-}" token="${4:-}"
  local args=(-s -w $'\n%{http_code}' -X "$metodo" "$BASE$ruta" -H 'Content-Type: application/json')
  [ -n "$token" ] && args+=(-H "Authorization: Bearer $token")
  [ -n "$datos" ] && args+=(-d "$datos")
  local respuesta
  respuesta="$(curl "${args[@]}" 2>/dev/null || printf '\n000')"
  CODIGO="${respuesta##*$'\n'}"
  CUERPO="${respuesta%$'\n'*}"
  [ "$respuesta" = "$CODIGO" ] && CUERPO=""
  return 0
}

token_de() { printf '%s' "$1" | sed -n 's/.*"token"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p'; }

echo "Prueba de humo contra $BASE"

echo "1) Salud del backend (Nginx -> replica -> base de datos)"
llamar GET /health
if [ "$CODIGO" = "200" ] && printf '%s' "$CUERPO" | grep -q '"status":"ok"'; then
  VERSION="$(printf '%s' "$CUERPO" | sed -n 's/.*"version":"\([^"]*\)".*/\1/p')"
  ok "GET /health -> 200 $CUERPO"
  if [ -n "${EXPECT_VERSION:-}" ]; then
    if [ "$VERSION" = "$EXPECT_VERSION" ]; then ok "version desplegada = $EXPECT_VERSION"; else fallo "version desplegada '$VERSION' (se esperaba '$EXPECT_VERSION')"; fi
  fi
else
  fallo "GET /health -> $CODIGO $CUERPO"
fi

echo "2) Catalogo leido de la base de datos"
llamar GET /api/moneda
if [ "$CODIGO" = "200" ] && printf '%s' "$CUERPO" | grep -q 'USD'; then ok "GET /api/moneda -> 200 (monedas leidas de PostgreSQL)"; else fallo "GET /api/moneda -> $CODIGO"; fi

echo "3) Ruta protegida sin token"
llamar GET /api/billetera
if [ "$CODIGO" = "401" ]; then ok "GET /api/billetera sin token -> 401"; else fallo "GET /api/billetera sin token -> $CODIGO (se esperaba 401)"; fi

echo "4) Registro (escritura en la base de datos)"
llamar POST /api/auth/register "{\"nombreUsuario\":\"$USUARIO\",\"correoElectronico\":\"$USUARIO@example.com\",\"password\":\"$CLAVE\",\"confirmarPassword\":\"$CLAVE\",\"paisId\":1}"
if { [ "$CODIGO" = "200" ] || [ "$CODIGO" = "201" ]; } && [ -n "$(token_de "$CUERPO")" ]; then ok "POST /api/auth/register -> $CODIGO (usuario $USUARIO)"; else fallo "POST /api/auth/register -> $CODIGO $CUERPO"; fi

echo "5) Inicio de sesion"
llamar POST /api/auth/login "{\"identificadorAcceso\":\"$USUARIO\",\"password\":\"$CLAVE\"}"
TOKEN="$(token_de "$CUERPO")"
if [ "$CODIGO" = "200" ] && [ -n "$TOKEN" ]; then ok "POST /api/auth/login -> 200 (token de sesion recibido)"; else fallo "POST /api/auth/login -> $CODIGO"; fi

echo "6) Ruta protegida con token"
llamar GET /api/billetera "" "$TOKEN"
if [ "$CODIGO" = "200" ]; then ok "GET /api/billetera con token -> 200"; else fallo "GET /api/billetera con token -> $CODIGO"; fi

echo "7) Cierre de sesion"
llamar POST /api/auth/logout "{\"token\":\"$TOKEN\"}" "$TOKEN"
if [ "$CODIGO" = "200" ] || [ "$CODIGO" = "204" ]; then ok "POST /api/auth/logout -> $CODIGO"; else fallo "POST /api/auth/logout -> $CODIGO"; fi

echo
if [ "$FALLOS" -eq 0 ]; then echo "RESULTADO: todo OK (Nginx -> API -> base de datos)"; exit 0; fi
echo "RESULTADO: $FALLOS paso(s) fallaron"; exit 1
