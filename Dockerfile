# Etapa 1: build y publish con el SDK de .NET
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY ["X-Chang.API/X-Chang.API.csproj", "X-Chang.API/"]
COPY ["X-Chang.CORE/X-Chang.CORE.csproj", "X-Chang.CORE/"]
RUN dotnet restore "X-Chang.API/X-Chang.API.csproj"

COPY . .
WORKDIR /src/X-Chang.API
RUN dotnet publish -c Release -o /app/publish --no-restore

# Etapa 2: runtime liviano, solo ASP.NET
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

# Trazabilidad: el pipeline (GitHub Actions) pasa la version y el commit con --build-arg;
# quedan como etiquetas OCI de la imagen y como APP_VERSION (la devuelve GET /health).
ARG VERSION=dev
ARG REVISION=local
ARG SOURCE=https://github.com/csMattias09/exchange-divisas-DAW2026
LABEL org.opencontainers.image.title="xchang-backend" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${REVISION}" \
      org.opencontainers.image.source="${SOURCE}"

COPY --from=build /app/publish .
COPY X-Chang.API/appsettings.example.json ./appsettings.json

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV APP_VERSION=${VERSION}
EXPOSE 8080

# La imagen base de .NET 8+ ya define un usuario sin privilegios llamado "app"
USER app

# La imagen aspnet no trae curl ni wget: el health check abre un socket TCP con bash (/dev/tcp)
# y exige "200" en GET /health (que consulta la base de datos).
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=3 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "X-Chang.API.dll"]
