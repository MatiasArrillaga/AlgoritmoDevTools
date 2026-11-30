using System.Text.Json;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Sesiones de Tye que dejó <c>Start-TyeAuthenticated.ps1</c> en <c>.tye-auth</c>: una sesión está activa
/// mientras su <c>session.lock</c> siga tomado, que es lo mismo que mira <c>dev.ps1 status</c>.
/// </summary>
public sealed class LectorDeSesionesTye(string raizAlgoritmoCore)
{
    public string Carpeta => Path.Combine(raizAlgoritmoCore, ".tye-auth");

    public IReadOnlyList<SesionDeTye> Todas()
    {
        if (!Directory.Exists(Carpeta))
        {
            return [];
        }
        return Directory.EnumerateDirectories(Carpeta)
            .Where(d => Path.GetFileName(d).StartsWith("run-", StringComparison.OrdinalIgnoreCase)
                     || Path.GetFileName(d).StartsWith("add-", StringComparison.OrdinalIgnoreCase))
            .Select(Leer)
            .OfType<SesionDeTye>()
            .ToList();
    }

    public IReadOnlyList<SesionDeTye> Activas() => Todas().Where(s => s.Activa).ToList();

    /// <summary>Sesión principal (no aditiva) activa, si hay una.</summary>
    public SesionDeTye? Principal() => Activas().FirstOrDefault(s => !s.Aditiva);

    private static SesionDeTye? Leer(string carpeta)
    {
        var sesion = Path.Combine(carpeta, "session.json");
        if (!File.Exists(sesion))
        {
            return null;
        }
        try
        {
            using var documento = JsonDocument.Parse(File.ReadAllText(sesion));
            var raiz = documento.RootElement;
            var perfil = raiz.TryGetProperty("profile", out var p) ? p.GetString() : null;
            var tipo = raiz.TryGetProperty("kind", out var k) ? k.GetString() : null;
            var padre = raiz.TryGetProperty("parent", out var pa) ? pa.GetString() : null;
            return perfil is null
                ? null
                : new SesionDeTye(perfil, carpeta, EstaTomado(Path.Combine(carpeta, "session.lock")),
                    string.Equals(tipo, "additive", StringComparison.OrdinalIgnoreCase), padre);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // La sesión se está escribiendo o borrando en este momento: se ignora hasta la próxima lectura.
            return null;
        }
    }

    private static bool EstaTomado(string candado)
    {
        if (!File.Exists(candado))
        {
            return false;
        }
        try
        {
            using var _ = new FileStream(candado, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
