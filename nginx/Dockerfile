# Nginx sin privilegios (usuario nginx, uid 101) como reverse proxy de las replicas
# 1.31: las ramas 1.28 y 1.30 tenian 4-5 vulnerabilidades CRITICAL con parche que Trivy bloqueaba en el pipeline
FROM nginxinc/nginx-unprivileged:1.31-alpine

# Parches de seguridad del sistema operativo al construir (Trivy bloquea el pipeline si queda alguna CRITICAL con arreglo)
USER root
RUN apk upgrade --no-cache
USER 101

# Valores por defecto para docker compose local; en Railway se sobrescriben con variables
ENV PORT=8080 \
    DNS_RESOLVER=127.0.0.11 \
    BACKEND_1_HOST=backend-1 \
    BACKEND_2_HOST=backend-2

COPY default.conf.template /etc/nginx/templates/default.conf.template

ARG VERSION=dev
ARG REVISION=local
ARG SOURCE=https://github.com/csMattias09/exchange-divisas-DAW2026
LABEL org.opencontainers.image.title="xchang-nginx" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${REVISION}" \
      org.opencontainers.image.source="${SOURCE}"

EXPOSE 8080

# /nginx-health responde sin consultar a las replicas (ver default.conf.template).
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=3 \
  CMD wget -qO- http://127.0.0.1:${PORT}/nginx-health >/dev/null || exit 1
