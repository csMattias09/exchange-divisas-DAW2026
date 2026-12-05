#!/usr/bin/env python3
"""Genera diagrama-arquitectura.png (punto 20): recorrido de una solicitud en produccion.

Uso:  python generar_diagrama.py        (requiere matplotlib)
"""
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyArrowPatch, FancyBboxPatch

SALIDA = Path(__file__).with_name("diagrama-arquitectura.png")
ROJO, GRIS, AZUL, VERDE, NARANJA, MORADO = "#C0392B", "#2C3E50", "#2E86C1", "#1E8449", "#CA6F1E", "#7D3C98"

fig, ax = plt.subplots(figsize=(17, 11.6))
ax.set_xlim(0, 170)
ax.set_ylim(-11, 105)
ax.axis("off")


def caja(x, y, w, h, texto, color, sub=None, fs=10.5):
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0.3,rounding_size=1.2",
                                linewidth=1.8, edgecolor=color, facecolor="white", zorder=3))
    if sub:
        ax.text(x + w / 2, y + h * 0.68, texto, ha="center", va="center", fontsize=fs, fontweight="bold",
                color=color, zorder=4)
        ax.text(x + w / 2, y + h * 0.30, sub, ha="center", va="center", fontsize=fs - 3, color="#444", zorder=4)
    else:
        ax.text(x + w / 2, y + h / 2, texto, ha="center", va="center", fontsize=fs, fontweight="bold",
                color=color, zorder=4)


def zona(x, y, w, h, titulo, color):
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0.3,rounding_size=1.8",
                                linewidth=1.5, edgecolor=color, facecolor=color + "10", linestyle="--", zorder=1))
    ax.text(x + 1.5, y + h - 2.4, titulo, ha="left", va="center", fontsize=10.5, fontweight="bold", color=color,
            zorder=2)


def flecha(p1, p2, color=GRIS, ls="-", estilo="-|>", lw=1.8):
    ax.add_patch(FancyArrowPatch(p1, p2, arrowstyle=estilo, mutation_scale=15, linewidth=lw, color=color,
                                 linestyle=ls, zorder=5, shrinkA=0, shrinkB=0))


def tramo(puntos, color=GRIS, ls="-", lw=1.8):
    xs, ys = zip(*puntos[:-1])
    ax.plot(xs, ys, color=color, linestyle=ls, linewidth=lw, zorder=5, solid_capstyle="round")
    flecha(puntos[-2], puntos[-1], color, ls, lw=lw)


def rotulo(x, y, txt, color=GRIS, fs=8.8, rot=0):
    ax.text(x, y, txt, fontsize=fs, color=color, ha="center", va="center", rotation=rot, zorder=7,
            bbox=dict(boxstyle="round,pad=0.25", fc="white", ec=color, lw=0.6))


ax.text(85, 102, "X-Chang - Arquitectura de despliegue en produccion (Vercel + Railway + Supabase)",
        ha="center", fontsize=15, fontweight="bold", color=GRIS)

# ------------------------------------------------------------------ zonas
zona(1, 22, 24, 70, "CLIENTE", AZUL)
zona(30, 62, 38, 31, "VERCEL (frontend)", GRIS)
zona(30, 22, 82, 36, "RAILWAY - proyecto xchang (us-east4)", VERDE)
zona(117, 22, 52, 36, "SUPABASE / EXTERNOS", NARANJA)
zona(73, 62, 96, 31, "GITHUB - CI/CD", ROJO)
zona(30, -7, 139, 25, "OBSERVABILIDAD - Grafana Cloud (OpenTelemetry)", MORADO)

# ------------------------------------------------------------------ cliente
caja(4, 66, 18, 14, "Navegador", AZUL, sub="usuario final\nHTTPS")

# ------------------------------------------------------------------ vercel
caja(34, 66, 30, 14, "SPA Quasar/Vue 3", GRIS, sub="xchang-theta.vercel.app\nquasar build -> dist/spa (CDN)")

# ------------------------------------------------------------------ railway
caja(34, 30, 26, 14, "nginx (proxy)", VERDE, sub="unico servicio publico\nleast_conn - /api/ y /health")
caja(78, 41, 30, 11, "backend-1 (.NET 9)", VERDE, sub=":8080 - red privada\nprocesa cola de correos")
caja(78, 26, 30, 11, "backend-2 (.NET 9)", VERDE, sub=":8080 - red privada\nmisma imagen y variables")

# ------------------------------------------------------------------ supabase / externos
caja(121, 38, 44, 13, "Supabase PostgreSQL", NARANJA, sub="Session Pooler :5432 (TLS)\nfuente de verdad de los datos")
caja(121, 25, 44, 10, "Brevo (correo) / Groq (IA)", GRIS, sub="HTTPS desde la API", fs=10)

# ------------------------------------------------------------------ github
caja(77, 66, 20, 14, "Repositorios", ROJO, sub="backend: main\nfrontend: master")
caja(102, 66, 33, 14, "GitHub Actions", ROJO, sub="SonarQube / Pruebas\nImagen Docker + Trivy")
caja(140, 70, 26, 10, "SonarCloud", ROJO, sub="Quality Gate", fs=10)
caja(140, 63, 26, 5.5, "GHCR", ROJO, sub=None, fs=10)

# ------------------------------------------------------------------ observabilidad
caja(34, -3, 36, 14, "Ensayo local (docker compose)", GRIS,
     sub="Promtail -> Loki -> Grafana\nlogs de nginx, backend-1, backend-2 y db\n(docker-compose.observability.yml)", fs=10.5)
caja(78, 5, 30, 8.5, "OTLP gateway (HTTPS)", MORADO, sub="Authorization Basic\ntoken solo en variables OTEL_* de Railway", fs=10)
caja(118, 6, 14, 7.5, "Tempo", MORADO, sub="trazas", fs=10.5)
caja(134.5, 6, 14, 7.5, "Prometheus", MORADO, sub="metricas", fs=10.5)
caja(151, 6, 14, 7.5, "Loki", MORADO, sub="logs", fs=10.5)
caja(117, -5.5, 49, 7.5, "Grafana Cloud - dashboard de produccion", MORADO,
     sub="16 paneles: version y trafico por replica,\nlatencia p95, errores 5xx, logs y trazas", fs=10.5)

# ------------------------------------------------------------------ recorrido de la solicitud
tramo([(22, 73), (34, 73)], AZUL)
rotulo(28, 76.5, "1  GET /", AZUL)
tramo([(13, 66), (13, 37), (34, 37)], AZUL)
rotulo(13, 52, "2  HTTPS\n/api/*", AZUL, fs=8.5)
flecha((60, 40), (78, 46), VERDE)
flecha((60, 34), (78, 31), VERDE)
rotulo(69, 37, "3  least_conn", VERDE, fs=8.5)
tramo([(108, 46), (121, 45)], NARANJA)
tramo([(108, 31), (121, 30)], GRIS, ls="--")
rotulo(114.5, 51, "4  SQL", NARANJA, fs=8.5)

# ------------------------------------------------------------------ pipeline
flecha((97, 73), (102, 73), ROJO)
flecha((135, 75), (140, 75), ROJO)
flecha((135, 67), (140, 66), ROJO)
rotulo(138, 61.2, "push imagen", ROJO, fs=8)
tramo([(87, 66), (87, 60), (47, 60), (47, 44.4)], ROJO, ls="--")
rotulo(67, 60, "push a main -> deploy automatico (Railway)", ROJO, fs=8)
tramo([(82, 80.4), (82, 87), (49, 87), (49, 80.4)], ROJO, ls="--")
rotulo(66, 87, "push a master -> deploy (Vercel)", ROJO, fs=8)

# ------------------------------------------------------------------ logs
tramo([(93, 25.7), (93, 13.8)], MORADO, ls=":", lw=2.2)
tramo([(108.3, 43), (114.5, 43), (114.5, 11.5), (108.3, 11.5)], MORADO, ls=":", lw=2.2)
rotulo(93, 19.5, "OTLP: trazas, metricas y logs\n(backend-1 y backend-2)", MORADO, fs=8)
tramo([(108.3, 8), (117.7, 8)], MORADO)
for x in (125, 141.5, 158):
    flecha((x, 5.7), (x, 2.3), MORADO)

ax.text(85, -10, "Solidas: solicitud del usuario.   Punteadas: servicios externos / telemetria (morado).   Rojas: pipeline de entrega.",
        ha="center", fontsize=9.5, color="#555")

fig.savefig(SALIDA, dpi=150, bbox_inches="tight", facecolor="white")
print("Generado", SALIDA)
