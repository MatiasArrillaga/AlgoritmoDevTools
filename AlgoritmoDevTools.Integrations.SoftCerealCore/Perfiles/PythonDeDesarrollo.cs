using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// El Python que usa <c>dev.ps1</c> para preparar Tye, buscado con su misma regla (<c>Get-AlgPython</c> en
/// <c>Utils/PowerShell/Portable.psm1</c>): <c>SOFTCEREALCORE_PYTHON</c>, después <c>python</c> y <c>python3</c> del
/// PATH, el primero que sea 3.9 o posterior. Si DevTools mirara otro, podría dar el visto bueno y que dev.ps1 falle.
/// </summary>
/// <remarks>
/// <c>dev.ps1 run</c> y <c>tye add</c> necesitan PyYAML (<c>prepare_authenticated_tye.py</c>,
/// <c>development_secrets.py</c>); guardar la selección (<c>service_selection.py</c>) no.
/// Referencia: AlgoritmoDevTools.Tools.TyeServiceSelector/README.referencia-tecnica-funcional-selector-de-servicios.md.
/// </remarks>
public static class PythonDeDesarrollo
{
    /// <summary>La misma prueba de versión que Get-AlgPython.</summary>
    public const string PruebaDeVersion = "import sys; sys.exit(0 if sys.version_info >= (3,9) else 1)";

    public const string PruebaDePyYaml = "import yaml";

    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Ejecutables candidatos, en el orden en que los prueba Get-AlgPython: el configurado (ruta o nombre) y después
    /// <c>python</c> y <c>python3</c>, cada uno en todas las carpetas del PATH con las extensiones de PATHEXT.
    /// </summary>
    public static IEnumerable<string> Candidatos(string? configurado, string? path, string? pathext, Func<string, bool> existe)
    {
        var extensiones = (string.IsNullOrWhiteSpace(pathext) ? ".COM;.EXE;.BAT;.CMD" : pathext)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var carpetas = (path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var nombre in new[] { configurado, "python", "python3" })
        {
            if (string.IsNullOrWhiteSpace(nombre))
            {
                continue;
            }
            // Una ruta (absoluta o con carpeta) se toma tal cual; un nombre se busca en el PATH.
            var esRuta = Path.IsPathRooted(nombre) || nombre.Contains(Path.DirectorySeparatorChar) || nombre.Contains('/');
            var rutas = esRuta
                ? new[] { nombre }.Concat(extensiones.Select(e => nombre + e))
                : carpetas.SelectMany(carpeta => Path.HasExtension(nombre)
                    ? new[] { Path.Combine(carpeta, nombre) }
                    : extensiones.Select(e => Path.Combine(carpeta, nombre + e)));
            foreach (var ruta in rutas.Where(existe))
            {
                if (vistos.Add(ruta))
                {
                    yield return ruta;
                }
            }
        }
    }

    /// <summary>El primer candidato que pasa la prueba de versión, o null si ninguno.</summary>
    public static string? Elegir(IEnumerable<string> candidatos, Func<string, bool> sirve) => candidatos.FirstOrDefault(sirve);

    /// <summary>El Python que usaría dev.ps1 en esta máquina, o null si no hay uno 3.9+.</summary>
    public static string? Buscar() => Elegir(
        Candidatos(Environment.GetEnvironmentVariable("SOFTCEREALCORE_PYTHON"), Environment.GetEnvironmentVariable("PATH"),
            Environment.GetEnvironmentVariable("PATHEXT"), File.Exists),
        python => Correr(python, PruebaDeVersion));

    /// <summary>Si ese Python puede importar PyYAML.</summary>
    public static bool TienePyYaml(string python) => Correr(python, PruebaDePyYaml);

    // El alias de la Microsoft Store (WindowsApps\python.exe) sale con error sin instalar nada: cuenta como que no sirve.
    private static bool Correr(string python, string codigo)
    {
        try
        {
            using var corte = new CancellationTokenSource(Espera);
            return ProcessRunner.RunProcess(python, ["-c", codigo], cancellationToken: corte.Token).ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
