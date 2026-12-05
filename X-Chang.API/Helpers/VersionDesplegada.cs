namespace X_Chang.API.Helpers;

/// <summary>
/// Version desplegada: APP_VERSION (la fija la imagen Docker con la etiqueta X.Y.Z o sha-&lt;commit&gt;);
/// en Railway, si no esta definida, se usa el commit que Railway expone en RAILWAY_GIT_COMMIT_SHA.
/// La devuelve GET /health y viaja a Grafana Cloud como service.version.
/// </summary>
public static class VersionDesplegada
{
    public static string Resolver(string? appVersion, string? commitRailway) =>
        appVersion is { Length: > 0 } version && version != "dev"
            ? version
            : commitRailway is { Length: >= 7 } sha ? $"sha-{sha[..7]}" : "dev";

    public static string Actual() => Resolver(
        Environment.GetEnvironmentVariable("APP_VERSION"),
        Environment.GetEnvironmentVariable("RAILWAY_GIT_COMMIT_SHA"));
}
