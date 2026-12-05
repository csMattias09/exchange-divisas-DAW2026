using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using X_Chang.API.Helpers;
using X_Chang.CORE.Core.Interfaces;

namespace X_Chang.Tests.Unit;

// Observabilidad con Grafana Cloud (Helpers/Telemetria.cs): metrica propia, filtro de operaciones,
// registro condicionado a OTEL_EXPORTER_OTLP_ENDPOINT, tramo de la cola de correos y version desplegada.
[Trait("Category", "Unit")]
public class TelemetriaTests
{
    // Escucha la metrica xchang.operaciones y guarda solo las mediciones de una operacion concreta
    // (las pruebas de integracion pueden sumar otras operaciones en paralelo).
    private sealed class MedicionesOperacion : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly string _operacion;
        public List<string> Resultados { get; } = [];

        public MedicionesOperacion(string operacion)
        {
            _operacion = operacion;
            _listener.InstrumentPublished = (instrumento, l) =>
            {
                if (instrumento.Meter.Name == Telemetria.Nombre && instrumento.Name == "xchang.operaciones")
                    l.EnableMeasurementEvents(instrumento);
            };
            _listener.SetMeasurementEventCallback<long>((_, valor, etiquetas, _) =>
            {
                var tags = etiquetas.ToArray().ToDictionary(t => t.Key, t => t.Value?.ToString());
                if (tags["operacion"] != _operacion) return;
                lock (Resultados)
                    for (var i = 0; i < valor; i++) Resultados.Add(tags["resultado"]!);
            });
            _listener.Start();
        }

        public void Dispose() => _listener.Dispose();
    }

    private static (ResourceExecutingContext contexto, ControllerActionDescriptor accion) ContextoAccion(string metodo, string controlador)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = metodo;
        var accion = new ControllerActionDescriptor { ControllerName = controlador, ActionName = "Crear" };
        var actionContext = new ActionContext(http, new RouteData(), accion);
        return (new ResourceExecutingContext(actionContext, new List<IFilterMetadata>(), new List<IValueProviderFactory>()), accion);
    }

    private static ResourceExecutionDelegate Responder(ResourceExecutingContext contexto, int codigo, Exception? excepcion = null) => () =>
    {
        contexto.HttpContext.Response.StatusCode = codigo;
        return Task.FromResult(new ResourceExecutedContext(contexto, new List<IFilterMetadata>()) { Exception = excepcion });
    };

    [Theory]
    [InlineData(200, "ok")]
    [InlineData(204, "ok")]
    [InlineData(400, "rechazada")]
    [InlineData(401, "rechazada")]
    [InlineData(500, "error")]
    [InlineData(503, "error")]
    public void RegistrarOperacion_ClasificaElResultadoSegunElCodigoHttp(int codigo, string esperado)
    {
        var operacion = $"Prueba.{Guid.NewGuid():N}";
        using var mediciones = new MedicionesOperacion(operacion);

        Telemetria.RegistrarOperacion(operacion, codigo);

        Assert.Equal([esperado], mediciones.Resultados);
    }

    [Theory]
    [InlineData("POST", 200, "ok")]
    [InlineData("PUT", 400, "rechazada")]
    [InlineData("DELETE", 500, "error")]
    public async Task ContadorOperacionesFilter_CuentaLasEscriturasConControladorYAccion(string metodo, int codigo, string esperado)
    {
        var controlador = $"Prueba{Guid.NewGuid():N}";
        using var mediciones = new MedicionesOperacion($"{controlador}.Crear");
        var (contexto, _) = ContextoAccion(metodo, controlador);

        await new ContadorOperacionesFilter().OnResourceExecutionAsync(contexto, Responder(contexto, codigo));

        Assert.Equal([esperado], mediciones.Resultados);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task ContadorOperacionesFilter_NoCuentaLecturas(string metodo)
    {
        var controlador = $"Prueba{Guid.NewGuid():N}";
        using var mediciones = new MedicionesOperacion($"{controlador}.Crear");
        var (contexto, _) = ContextoAccion(metodo, controlador);

        await new ContadorOperacionesFilter().OnResourceExecutionAsync(contexto, Responder(contexto, 200));

        Assert.Empty(mediciones.Resultados);
    }

    [Fact]
    public async Task ContadorOperacionesFilter_ExcepcionNoManejada_SeCuentaComoError()
    {
        var controlador = $"Prueba{Guid.NewGuid():N}";
        using var mediciones = new MedicionesOperacion($"{controlador}.Crear");
        var (contexto, _) = ContextoAccion("POST", controlador);

        // El codigo de la respuesta todavia es 200 cuando la excepcion sale del pipeline de MVC.
        await new ContadorOperacionesFilter().OnResourceExecutionAsync(contexto, Responder(contexto, 200, new InvalidOperationException("falla")));

        Assert.Equal(["error"], mediciones.Resultados);
    }

    [Fact]
    public async Task ContadorOperacionesFilter_SinDescriptorDeControlador_UsaOperacionDesconocida()
    {
        using var mediciones = new MedicionesOperacion("desconocida");
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        var contexto = new ResourceExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>(), new List<IValueProviderFactory>());

        await new ContadorOperacionesFilter().OnResourceExecutionAsync(contexto, Responder(contexto, 201));

        Assert.Contains("ok", mediciones.Resultados);
    }

    [Fact]
    public void AddTelemetriaGrafanaCloud_SinEndpoint_NoRegistraOpenTelemetry()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "";

        builder.AddTelemetriaGrafanaCloud("sha-1234567");

        using var servicios = builder.Services.BuildServiceProvider();
        Assert.Null(servicios.GetService<TracerProvider>());
        Assert.Null(servicios.GetService<MeterProvider>());
    }

    [Fact]
    public void AddTelemetriaGrafanaCloud_ConEndpoint_RegistraTrazasYMetricasConElRecursoDelServicio()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1/otlp";
        builder.Configuration["OTEL_SERVICE_NAME"] = "xchang-backend-pruebas";

        builder.AddTelemetriaGrafanaCloud("sha-1234567");

        using var servicios = builder.Services.BuildServiceProvider();
        var trazas = servicios.GetRequiredService<TracerProvider>();
        Assert.NotNull(servicios.GetService<MeterProvider>());

        var atributos = trazas.GetResource().Attributes.ToDictionary(a => a.Key, a => a.Value?.ToString());
        Assert.Equal("xchang-backend-pruebas", atributos["service.name"]);
        Assert.Equal("sha-1234567", atributos["service.version"]);
        var instanciaEsperada = Environment.GetEnvironmentVariable("RAILWAY_SERVICE_NAME") is { Length: > 0 } r ? r : Environment.MachineName;
        Assert.Equal(instanciaEsperada, atributos["service.instance.id"]);
        Assert.Equal(builder.Environment.EnvironmentName, atributos["deployment.environment.name"]);

        // Los logs tambien salen por OTLP (Loki en Grafana Cloud) con el mensaje ya formateado.
        servicios.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>();
        var opcionesLogs = servicios.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<OpenTelemetry.Logs.OpenTelemetryLoggerOptions>>().CurrentValue;
        Assert.True(opcionesLogs.IncludeFormattedMessage);
        Assert.True(opcionesLogs.IncludeScopes);
    }

    [Fact]
    public void AddTelemetriaGrafanaCloud_SinNombreDeServicio_UsaXchangBackend()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1/otlp";
        builder.Configuration["OTEL_SERVICE_NAME"] = "";

        builder.AddTelemetriaGrafanaCloud("dev");

        using var servicios = builder.Services.BuildServiceProvider();
        var atributos = servicios.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary(a => a.Key, a => a.Value?.ToString());
        Assert.Equal("xchang-backend", atributos["service.name"]);
    }

    [Theory]
    [InlineData("1.4.0", null, "1.4.0")]
    [InlineData("sha-abc1234", "fffffffffff", "sha-abc1234")]
    [InlineData("dev", "8190dff0123456789", "sha-8190dff")]
    [InlineData(null, "8190dff0123456789", "sha-8190dff")]
    [InlineData("", "abc", "dev")]
    [InlineData(null, null, "dev")]
    public void VersionDesplegada_PriorizaAppVersionYLuegoElCommitDeRailway(string? appVersion, string? commit, string esperada)
    {
        Assert.Equal(esperada, VersionDesplegada.Resolver(appVersion, commit));
    }

    [Fact]
    public void VersionDesplegada_Actual_LeeLasVariablesDeEntorno()
    {
        var esperada = VersionDesplegada.Resolver(
            Environment.GetEnvironmentVariable("APP_VERSION"),
            Environment.GetEnvironmentVariable("RAILWAY_GIT_COMMIT_SHA"));

        Assert.Equal(esperada, VersionDesplegada.Actual());
    }
}

// Tramo propio "procesar_cola_correos" del servicio en segundo plano de notificaciones.
[Trait("Category", "Unit")]
public class NotificacionesBackgroundServiceTests
{
    private static async Task<List<Activity>> EjecutarUnaPasada(Mock<INotificacionesCorreoService> servicio)
    {
        var tramos = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = fuente => fuente.Name == Telemetria.Nombre,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = tramo => { lock (tramos) tramos.Add(tramo); }
        };
        ActivitySource.AddActivityListener(listener);

        var servicios = new ServiceCollection();
        servicios.AddSingleton(servicio.Object);
        await using var proveedor = servicios.BuildServiceProvider();
        var fondo = new NotificacionesBackgroundService(
            proveedor.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<NotificacionesBackgroundService>.Instance);

        // StartAsync ejecuta la primera pasada hasta la espera de 2 minutos; StopAsync la cancela.
        await fondo.StartAsync(CancellationToken.None);
        await fondo.StopAsync(CancellationToken.None);

        lock (tramos) return tramos.Where(t => t.OperationName == "procesar_cola_correos").ToList();
    }

    [Fact]
    public async Task CadaPasadaPorLaCola_GeneraUnTramoSinError()
    {
        var servicio = new Mock<INotificacionesCorreoService>();
        servicio.Setup(s => s.ProcesarPendientesAsync()).Returns(Task.CompletedTask);

        var tramos = await EjecutarUnaPasada(servicio);

        var tramo = Assert.Single(tramos);
        Assert.NotEqual(ActivityStatusCode.Error, tramo.Status);
        servicio.Verify(s => s.ProcesarPendientesAsync(), Times.Once);
    }

    [Fact]
    public async Task FalloAlProcesarLaCola_MarcaElTramoConErrorYNoDetieneElServicio()
    {
        var servicio = new Mock<INotificacionesCorreoService>();
        servicio.Setup(s => s.ProcesarPendientesAsync()).ThrowsAsync(new InvalidOperationException("Brevo no responde"));

        var tramos = await EjecutarUnaPasada(servicio);

        var tramo = Assert.Single(tramos);
        Assert.Equal(ActivityStatusCode.Error, tramo.Status);
        Assert.Equal("Brevo no responde", tramo.StatusDescription);
        Assert.Contains(tramo.Events, e => e.Name == "exception");
    }
}
