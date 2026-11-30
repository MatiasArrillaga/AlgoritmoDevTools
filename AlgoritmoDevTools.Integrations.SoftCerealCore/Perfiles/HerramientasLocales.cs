using System.Text.Json;

using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Las herramientas locales de AlgoritmoCore (<c>.config/dotnet-tools.json</c>). <c>./ef.ps1</c> corre
/// <c>dotnet tool run dotnet-ef</c> con la versión del manifiesto y no la restaura: si falta, el comando que se pega
/// en la consola falla. Migraciones avisa sólo cuando falta y ofrece restaurarla.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class HerramientasLocales
{
    private const string DotnetEf = "dotnet-ef";

    /// <summary>
    /// La versión de dotnet-ef que pide el manifiesto si todavía no está restaurada; null si ya está, o si el checkout
    /// no tiene manifiesto o no la declara (entonces no hay nada que avisar).
    /// </summary>
    /// <param name="carpetaDePaquetes">Carpeta global de paquetes de NuGet; null para la de siempre.</param>
    /// <remarks>
    /// Restaurar deja el paquete en <c>&lt;carpeta global&gt;/dotnet-ef/&lt;versión&gt;</c>. La carpeta global es
    /// <c>NUGET_PACKAGES</c> o <c>%USERPROFILE%/.nuget/packages</c>; un <c>globalPackagesFolder</c> de NuGet.config no
    /// se lee: en ese caso el aviso puede aparecer de más, y restaurar igual no hace daño.
    /// </remarks>
    public static string? VersionDeEfFaltante(string raizDeAlgoritmoCore, string? carpetaDePaquetes = null)
    {
        var manifiesto = Path.Combine(raizDeAlgoritmoCore, ".config", "dotnet-tools.json");
        if (!File.Exists(manifiesto))
        {
            return null;
        }
        string? version;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifiesto));
            version = json.RootElement.TryGetProperty("tools", out var herramientas)
                && herramientas.TryGetProperty(DotnetEf, out var ef)
                && ef.TryGetProperty("version", out var valor)
                    ? valor.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }
        var paquetes = carpetaDePaquetes ?? CarpetaGlobalDePaquetes();
        return Directory.Exists(Path.Combine(paquetes, DotnetEf, version)) ? null : version;
    }

    /// <summary>Corre <c>dotnet tool restore</c> en la raíz de AlgoritmoCore. No tira por el código de salida.</summary>
    public static Task<ProcessRunner.ProcessResult> RestaurarAsync(string raizDeAlgoritmoCore, Action<string, bool>? linea = null) =>
        ProcessRunner.RunStreamingAsync("dotnet", ["tool", "restore"], raizDeAlgoritmoCore, linea);

    private static string CarpetaGlobalDePaquetes() =>
        Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } propia
            ? propia
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
}
