using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace X_Chang.API.Helpers;

/// <summary>
/// Observabilidad en Grafana Cloud con OpenTelemetry (mismo enfoque que la practica grafana-node-demo del curso):
/// la API envia trazas, metricas y logs por OTLP, sin agentes ni Docker.
///
/// Solo se activa si existe OTEL_EXPORTER_OTLP_ENDPOINT (variables de Railway):
///   OTEL_SERVICE_NAME            xchang-backend
///   OTEL_EXPORTER_OTLP_ENDPOINT  https://otlp-gateway-prod-XXXX.grafana.net/otlp
///   OTEL_EXPORTER_OTLP_HEADERS   Authorization=Basic%20&lt;base64 de INSTANCE_ID:TOKEN&gt;
///   OTEL_EXPORTER_OTLP_PROTOCOL  http/protobuf
///   OTEL_METRIC_EXPORT_INTERVAL  10000
/// Sin esas variables (desarrollo local, pruebas, CI) la API funciona igual que antes.
/// </summary>
public static class Telemetria
{
    public const string Nombre = "XChang";

    /// <summary>Origen de los tramos propios de la aplicacion (por ejemplo, procesar_cola_correos).</summary>
    public static readonly ActivitySource Tramos = new(Nombre);

    private static readonly Meter Medidor = new(Nombre);

    /// <summary>En Grafana (Prometheus) aparece como xchang_operaciones_total{operacion, resultado}.</summary>
    private static readonly Counter<long> Operaciones = Medidor.CreateCounter<long>(
        "xchang.operaciones", description: "Operaciones de escritura de la API (POST, PUT, PATCH, DELETE) por resultado");

    public static void RegistrarOperacion(string operacion, int codigoEstado) =>
        Operaciones.Add(1,
            new KeyValuePair<string, object?>("operacion", operacion),
            new KeyValuePair<string, object?>("resultado", codigoEstado switch
            {
                >= 500 => "error",
                >= 400 => "rechazada",
                _ => "ok"
            }));

    public static WebApplicationBuilder AddTelemetriaGrafanaCloud(this WebApplicationBuilder builder, string version)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            return builder;

        var servicio = builder.Configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } s ? s : "xchang-backend";
        // Cada replica se distingue por el nombre de su servicio en Railway (backend-1, backend-2):
        // en Grafana es la etiqueta "instance" de las metricas.
        var instancia = Environment.GetEnvironmentVariable("RAILWAY_SERVICE_NAME") is { Length: > 0 } r
            ? r
            : Environment.MachineName;

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(recurso => recurso
                .AddService(servicio, serviceVersion: version, serviceInstanceId: instancia)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(trazas => trazas
                // GET /health lo consultan Railway y la verificacion del despliegue cada pocos segundos: no aporta trazas.
                .AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()   // llamadas a Brevo (correo) y Groq (IA)
                .AddSource("Npgsql")              // cada consulta a PostgreSQL (Supabase) aparece como un tramo
                .AddSource(Nombre))
            .WithMetrics(metricas => metricas
                .AddAspNetCoreInstrumentation()   // http_server_request_duration_seconds_*
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()      // memoria, GC, hilos
                .AddMeter("Npgsql")
                .AddMeter(Nombre))
            .WithLogging(_ => { }, o =>
            {
                o.IncludeFormattedMessage = true;
                o.IncludeScopes = true;
            })
            .UseOtlpExporter();

        // El SQL de cada consulta ya va en las trazas: a Loki solo se envian advertencias y errores de EF Core.
        builder.Logging.AddFilter<OpenTelemetryLoggerProvider>("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        // Cada envio a Grafana Cloud pasa por HttpClient, que lo registraria como log informativo cada pocos segundos.
        builder.Logging.AddFilter("System.Net.Http.HttpClient.Otlp", LogLevel.Warning);

        return builder;
    }
}

/// <summary>
/// Cuenta cada operacion de escritura de los controladores (equivalente a pedidos_total de la practica).
/// Es un filtro de recurso: envuelve la validacion del modelo, asi tambien cuenta las peticiones rechazadas con 400.
/// </summary>
public sealed class ContadorOperacionesFilter : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var ejecutada = await next();

        var metodo = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(metodo) || HttpMethods.IsHead(metodo) || HttpMethods.IsOptions(metodo))
            return;

        var operacion = context.ActionDescriptor is ControllerActionDescriptor accion
            ? $"{accion.ControllerName}.{accion.ActionName}"
            : "desconocida";

        var codigo = ejecutada.Exception is not null && !ejecutada.ExceptionHandled
            ? StatusCodes.Status500InternalServerError
            : context.HttpContext.Response.StatusCode;

        Telemetria.RegistrarOperacion(operacion, codigo);
    }
}
