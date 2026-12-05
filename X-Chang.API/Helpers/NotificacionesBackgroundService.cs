using System.Diagnostics;
using X_Chang.CORE.Core.Interfaces;

namespace X_Chang.API.Helpers;

public class NotificacionesBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificacionesBackgroundService> _logger;
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(2);

    public NotificacionesBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<NotificacionesBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Tramo propio en Grafana: agrupa las consultas y el envio a Brevo de cada pasada por la cola.
            using (var tramo = Telemetria.Tramos.StartActivity("procesar_cola_correos"))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var servicio = scope.ServiceProvider.GetRequiredService<INotificacionesCorreoService>();
                    await servicio.ProcesarPendientesAsync();
                }
                catch (Exception ex)
                {
                    tramo?.SetStatus(ActivityStatusCode.Error, ex.Message);
                    tramo?.AddException(ex);
                    _logger.LogError(ex, "Error al procesar notificaciones pendientes.");
                }
            }

            await Task.Delay(Intervalo, stoppingToken);
        }
    }
}
