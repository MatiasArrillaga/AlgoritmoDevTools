using System.Text.RegularExpressions;

using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.Tools.TyeServiceSelector.Services;

public sealed record TyeService(string Name, bool Enabled);

/// <summary>
/// Lee la lista de servicios del <c>tye.yaml</c> de AlgoritmoCore, sin los sidecars. Ya no genera un yaml
/// derivado: la selección se guarda en el perfil de desarrollo (<c>dev.ps1 tye services</c>) y se arranca
/// con <c>dev.ps1 run</c>.
///
/// <para>
/// <b>Cada servicio arrastra su sidecar Dapr.</b> Hasta el commit <c>0dd570fa5</c> de
/// AlgoritmoCore ("Corregir autenticación y arranque de Dapr", 2026-10-02) los sidecars los
/// derivaba Tye solo: la extensión <c>dapr</c> declaraba el mapa de puertos y le generaba uno a
/// cada servicio de la lista, así que comentar el servicio alcanzaba. Esa extensión se eliminó y
/// ahora los sidecars son servicios top-level propios (<c>produccion-dapr</c>, que ejecuta
/// <c>Utils/Tye/Start-DevelopmentDapr.ps1</c>): Tye no los deriva de nada, los levanta porque
/// están escritos en la lista. Por eso acá se emparejan por nombre (<c>X</c> con
/// <c>X</c><see cref="DaprSuffix"/>) y se comentan juntos. Las dos mitades sueltas fallan:
/// un servicio sin sidecar no puede invocar a nadie, y un sidecar sin servicio queda esperando
/// para siempre una app que no va a arrancar.
/// </para>
/// <para>
/// Los sidecars no se ofrecen en la UI: no son una elección del desarrollador sino un detalle de
/// implementación del servicio que acompañan.
/// </para>
/// </summary>
public static class TyeServiceToggler
{
    /// <summary>Sufijo que identifica al sidecar Dapr de otro servicio de la misma lista.</summary>
    public const string DaprSuffix = "-dapr";

    /// <summary>Raíz de AlgoritmoCore, según la carpeta elegida en Configuraciones.</summary>
    public static string AlgoritmoCoreRoot => RutasDeTrabajo.AlgoritmoCore;

    public static string MasterYamlPath => Path.Combine(AlgoritmoCoreRoot, "tye.yaml");

    // "- name: cereales" en la columna 0 (sobre la línea ya descomentada).
    // El ancla "^" sin TrimStart es lo que distingue un servicio de una variable de entorno:
    // las entradas de "env:" son también "- name: X" pero indentadas ("  - name: ASPNETCORE_URLS").
    private static readonly Regex ServiceNameRegex =
        new(@"^-\s*name:\s*(\S+)", RegexOptions.Compiled);

    /// <summary>
    /// Lista los servicios del master, sin los sidecars. Qué está elegido no sale de acá sino del perfil
    /// de desarrollo activo: un <c>tye.devtools.yaml</c> que haya quedado de antes se ignora.
    /// </summary>
    public static IReadOnlyList<TyeService> ReadServices()
    {
        if (!File.Exists(MasterYamlPath))
            return Array.Empty<TyeService>();

        var masterNames = FindServiceBlocks(File.ReadAllLines(MasterYamlPath))
            .Select(b => b.Name)
            .ToList();
        var declarados = Declarados(masterNames);

        return masterNames
            .Where(name => !EsSidecar(name, declarados))
            .Select(name => new TyeService(name, true))
            .ToList();
    }

    /// <summary>
    /// Las líneas del maestro que definen un servicio, tal cual están escritas.
    ///
    /// Lo usa <see cref="PuertoDelMaestro"/> para mostrar el puerto de un servicio antes de levantarlo.
    /// </summary>
    public static IReadOnlyList<string>? BloqueDelMaestro(string nombre)
    {
        if (!File.Exists(MasterYamlPath)) return null;

        var lineas = File.ReadAllLines(MasterYamlPath);
        var bloque = FindServiceBlocks(lineas)
            .FirstOrDefault(b => string.Equals(b.Name, nombre, StringComparison.OrdinalIgnoreCase));

        if (bloque.Name is null) return null;

        return lineas[bloque.Start..bloque.End]
            .Reverse()
            .SkipWhile(string.IsNullOrWhiteSpace)
            .Reverse()
            .ToList();
    }

    /// <summary>
    /// El puerto que el maestro le asigna al servicio, para poder mostrarlo antes de levantarlo.
    /// Sale del primer <c>- port:</c> de su bloque, que es el binding de la aplicación.
    /// </summary>
    public static int? PuertoDelMaestro(string nombre)
    {
        var bloque = BloqueDelMaestro(nombre);
        if (bloque is null) return null;

        foreach (var linea in bloque)
        {
            var puerto = Regex.Match(linea, @"^\s*-\s*port:\s*(\d+)");
            if (puerto.Success && int.TryParse(puerto.Groups[1].Value, out var numero)) return numero;
        }

        return null;
    }

    // --- Servicios y sus sidecars -------------------------------------------

    private static HashSet<string> Declarados(IEnumerable<string> names)
        => new(names, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Un servicio es sidecar si se llama "X-dapr" y "X" también está declarado. La condición
    /// sobre "X" es lo que evita esconder un sidecar huérfano: sin servicio que lo arrastre, no
    /// habría forma de apagarlo desde la UI.
    /// </summary>
    private static bool EsSidecar(string name, IReadOnlySet<string> declarados)
        => name.Length > DaprSuffix.Length
           && name.EndsWith(DaprSuffix, StringComparison.OrdinalIgnoreCase)
           && declarados.Contains(name[..^DaprSuffix.Length]);

    // --- Parseo de bloques --------------------------------------------------

    /// <summary>Bloques de la lista top-level <c>services:</c> (cada "- name: X" y sus líneas hijas).</summary>
    private static List<(string Name, int Start, int End, bool Enabled)> FindServiceBlocks(string[] lines)
    {
        var blocks = new List<(string, int, int, bool)>();
        var (regionStart, regionEnd) = FindTopLevelServicesRegion(lines);
        if (regionStart < 0) return blocks;

        int? curStart = null;
        string? curName = null;
        bool curEnabled = false;

        for (int i = regionStart; i < regionEnd; i++)
        {
            var (decommented, wasCommented) = Decomment(lines[i]);

            // Sin TrimStart: solo los items en la columna 0 son servicios. Las líneas hijas
            // indentadas ("  - name: SOFTCEREALCORE_PROCESS_CULTURE" dentro de "env:") quedan
            // absorbidas por el bloque del servicio en curso, que es lo que corresponde.
            var m = ServiceNameRegex.Match(decommented);
            if (!m.Success) continue;

            if (curStart is not null)
                blocks.Add((curName!, curStart.Value, i, curEnabled));

            curStart = i;
            curName = m.Groups[1].Value;
            curEnabled = !wasCommented;
        }

        if (curStart is not null)
            blocks.Add((curName!, curStart.Value, regionEnd, curEnabled));

        return blocks;
    }

    /// <summary>Rango [start, end) de la lista top-level <c>services:</c> (columna 0).</summary>
    private static (int Start, int End) FindTopLevelServicesRegion(string[] lines)
    {
        int start = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (Regex.IsMatch(lines[i], @"^services:\s*$"))
            {
                start = i + 1;
                break;
            }
        }
        if (start < 0) return (-1, -1);

        int end = lines.Length;
        for (int i = start; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Una nueva clave top-level (columna 0, no item de lista, no comentario) cierra la región.
            if (!char.IsWhiteSpace(line[0]) && line[0] != '-' && line[0] != '#'
                && Regex.IsMatch(line, @"^[A-Za-z_][\w-]*:"))
            {
                end = i;
                break;
            }
        }
        return (start, end);
    }

    // --- Comment helpers ----------------------------------------------------

    /// <summary>Devuelve la línea sin el prefijo "# " (preservando indentación) y si estaba comentada.</summary>
    private static (string Text, bool WasCommented) Decomment(string line)
    {
        int i = LeadingWhitespace(line);
        string leading = line[..i];
        string rest = line[i..];
        if (rest.StartsWith("# ")) return (leading + rest[2..], true);
        if (rest.StartsWith("#")) return (leading + rest[1..], true);
        return (line, false);
    }

    private static int LeadingWhitespace(string s)
    {
        int i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }
}
