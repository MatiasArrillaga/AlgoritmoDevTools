using System.Text.RegularExpressions;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>En qué parte de una migración de dev.ps1 (db 30 / db 31) va la corrida.</summary>
/// <param name="Paso">Dominio o contexto en curso, desde 1; mientras se prepara la base, los pasos ya hechos antes
/// de la corrida (0 en una corrida completa, más al retomar con -FromDomain).</param>
/// <param name="Total">Pasos de la corrida según el catálogo, o null si no se conoce (adopt, por ejemplo).</param>
public sealed record ProgresoDeMigracion(string? Dominio, string? Codigo, string? Contexto, string Fase, int Paso, int? Total)
{
    /// <summary>Texto corto para la barra de estado y la línea de avance.</summary>
    public string Texto => Paso == 0 || Dominio is null
        ? Fase
        : $"{Dominio} ({Codigo}) · paso {Paso}{(Total is { } total ? $" de {total}" : string.Empty)}"
          + (Contexto is null ? string.Empty : $" · {Contexto}") + $" · {Fase}";

    /// <summary>Versión corta para la barra de estado, que comparte el ancho con el perfil y la base.</summary>
    public string TextoCorto => Paso == 0 || Dominio is null
        ? Fase
        : $"{Codigo} {Paso}{(Total is { } total ? $"/{total}" : string.Empty)} · {Fase}";

    /// <summary>
    /// Avance estimado de 0 a 100, o null si no se conoce el total de pasos. Cada paso pesa lo mismo y la fase
    /// reparte su tramo; los objetos finales y permisos quedan en el último tramo, hasta que dev.ps1 termina.
    /// </summary>
    public int? Porcentaje => Total is not { } total || total <= 0
        ? null
        : Fase == LectorDeProgreso.FaseFinal
            ? 97
            // Sin dominio en curso, Paso son los pasos ya hechos; con uno, el en curso va por la mitad de su fase.
            : (int)Math.Clamp((Dominio is null ? Paso : Paso - 1 + AvanceDeLaFase(Fase)) * 100 / total, 0, 96);

    private static double AvanceDeLaFase(string fase) => fase switch
    {
        "compilando" => .1,
        "actualizando la base" => .3,
        "generando la migración" => .6,
        "aplicando la migración generada" => .8,
        _ => 0
    };
}

/// <summary>Por qué falló una corrida de dev.ps1, leído de su salida.</summary>
/// <param name="Causa">El mensaje de la excepción o del error de compilación; null si no se reconoció ninguno.</param>
/// <param name="Paso">La línea <c>ERROR:</c> final de dev.ps1 (qué paso falló), si la hay.</param>
/// <param name="Migracion">La última migración que EF estaba aplicando (<c>Applying migration '...'</c>), si la hay.</param>
/// <param name="Sugerencia">Qué suele significar el error, para los casos conocidos.</param>
/// <param name="Detalle">El bloque del log desde el error (SQL fallido, excepción con su pila) hasta el final.</param>
public sealed record ErrorDeMigracion(string? Causa, string? Paso, string? Migracion, string? Sugerencia, string Detalle)
{
    /// <summary>Texto corto para la barra de estado: la causa, o el paso si no hay causa.</summary>
    public string Resumen => Causa ?? Paso ?? "revisá la salida";

    /// <summary>Lo que se copia al portapapeles: el resumen arriba y el bloque completo del log debajo.</summary>
    public string ParaCopiar() => string.Join(Environment.NewLine, new[]
    {
        Causa, Paso, Migracion is null ? null : $"Migración: {Migracion}", Sugerencia,
        string.Empty, Detalle
    }.Where(l => l is not null)).Trim();
}

/// <summary>
/// Lee el avance de las marcas que escribe Utils/DataBase/Migrations/MigrationsAddUpdateAll.ps1. Si esos textos
/// cambian, el avance se queda en la última marca reconocida; la salida completa se sigue viendo igual.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static partial class LectorDeProgreso
{
    public const string FaseFinal = "objetos finales y permisos";

    // Marcas de restaurar-backup.ps1 (LanzadorDevPs1.RestaurarBackup) y de RESTORE ... STATS.
    [GeneratedRegex(@"^>\s*Etapa:\s*(?<etapa>.+)$")]
    private static partial Regex EtapaDeRestauracion();

    [GeneratedRegex(@"^(?<porcentaje>\d{1,3})\s+percent processed", RegexOptions.IgnoreCase)]
    private static partial Regex PorcentajeDeRestore();

    /// <summary>
    /// Avance de una restauración: la etapa del script y, mientras restaura, el porcentaje de RESTORE ... STATS. Se
    /// expresa como un progreso de 100 pasos sin dominio, así la barra y la barra de estado lo muestran igual que una
    /// migración.
    /// </summary>
    public static ProgresoDeMigracion InterpretarRestauracion(IEnumerable<string> lineas)
    {
        var etapa = "preparando";
        var porcentaje = 0;
        foreach (var linea in lineas.Select(l => l.Trim()))
        {
            if (EtapaDeRestauracion().Match(linea) is { Success: true } nueva)
            {
                etapa = nueva.Groups["etapa"].Value.Trim();
            }
            else if (PorcentajeDeRestore().Match(linea) is { Success: true } avance)
            {
                porcentaje = Math.Min(int.Parse(avance.Groups["porcentaje"].Value), 100);
            }
        }
        // Restaurar es casi todo el tiempo; lo que sigue (logs, ajustes, perfil, adopt) ocupa el último tramo.
        var paso = etapa switch
        {
            "restaurando" => porcentaje * 80 / 100,
            "achicando los logs" => 82,
            "ajustando para desarrollo" => 84,
            "creando el perfil" => 86,
            "preparando la base" => 90,
            "volviendo al perfil anterior" or "terminado" => 96,
            _ => 0
        };
        var fase = etapa == "restaurando" ? $"restaurando {porcentaje} %" : etapa;
        return new ProgresoDeMigracion(null, null, null, fase, paso, 100);
    }

    [GeneratedRegex(@"Procesando migraciones para dominio:\s*\(\s*(?<codigo>[^)\s]+)\s*\)\s*(?<nombre>\S+)")]
    private static partial Regex Dominio();

    [GeneratedRegex(@"^>\s*DbContext:\s*(?<contexto>\S+)")]
    private static partial Regex Contexto();

    // "Microsoft.Data.SqlClient.SqlException (0x80131904): There is already an object named 'X' in the database."
    [GeneratedRegex(@"^(?:[\w.]+\.)?(?<tipo>\w*Exception)(?:\s*\(0x[0-9A-Fa-f]+\))?:\s*(?<mensaje>.+)$")]
    private static partial Regex Excepcion();

    // "Archivo.cs(12,5): error CS0246: ..." de dotnet build.
    [GeneratedRegex(@":\s*error\s+(?<codigo>[A-Z]+\d+)\s*:\s*(?<mensaje>.+?)(?:\s*\[[^\]]+\])?$")]
    private static partial Regex ErrorDeCompilacion();

    [GeneratedRegex(@"^Applying migration '(?<migracion>[^']+)'")]
    private static partial Regex AplicandoMigracion();

    [GeneratedRegex(@"There is already an object named '(?<objeto>[^']+)'")]
    private static partial Regex ObjetoExistente();

    /// <summary>
    /// Busca en la salida de una corrida fallida la causa (la última excepción o error de compilación), el paso que
    /// informó dev.ps1 y la migración que se estaba aplicando. Si nada coincide, devuelve sólo lo que encuentre.
    /// </summary>
    public static ErrorDeMigracion InterpretarError(IEnumerable<string> lineas)
    {
        var originales = lineas.Select(l => l.TrimEnd('\r')).ToList();
        string? causa = null, paso = null, migracion = null;
        int? inicioDelError = null, comandoFallido = null;
        for (var i = 0; i < originales.Count; i++)
        {
            var linea = originales[i].Trim();
            if (linea.StartsWith("ERROR:", StringComparison.Ordinal))
            {
                paso = linea["ERROR:".Length..].Trim();
            }
            else if (AplicandoMigracion().Match(linea) is { Success: true } aplicando)
            {
                migracion = aplicando.Groups["migracion"].Value;
            }
            else if (linea.StartsWith("Failed executing DbCommand", StringComparison.Ordinal))
            {
                comandoFallido = i;
            }
            else if (Excepcion().Match(linea) is { Success: true } excepcion)
            {
                causa = excepcion.Groups["mensaje"].Value.Trim();
                // El bloque arranca en el SQL que falló, si EF lo informó justo antes de la excepción.
                inicioDelError = comandoFallido ?? i;
                comandoFallido = null;
            }
            else if (ErrorDeCompilacion().Match(linea) is { Success: true } compilacion)
            {
                causa = $"{compilacion.Groups["codigo"].Value}: {compilacion.Groups["mensaje"].Value.Trim()}";
                inicioDelError = i;
            }
        }
        // Sin una marca reconocida, las últimas líneas: ahí suele estar lo que cortó la corrida.
        var desde = inicioDelError ?? Math.Max(originales.Count - LineasSinMarca, 0);
        var detalle = string.Join(Environment.NewLine, originales.Skip(desde)).Trim();
        // Los errores de la restauración (acceso al .bak, base en uso, permisos) tienen sus propias sugerencias.
        return new ErrorDeMigracion(causa, paso, migracion,
            Sugerir(causa, migracion) ?? RestauradorDeBases.Sugerir(causa ?? paso ?? string.Empty), detalle);
    }

    private const int LineasSinMarca = 40;

    private static string? Sugerir(string? causa, string? migracion)
    {
        if (causa is null)
        {
            return null;
        }
        if (ObjetoExistente().Match(causa) is { Success: true } existente)
        {
            return $"La base ya tiene {existente.Groups["objeto"].Value}, pero __EFMigrationsHistory no registra "
                + (migracion is null ? "la migración que lo crea" : $"la migración {migracion}")
                + ": el historial está atrasado respecto de la base.";
        }
        if (causa.Contains("Login failed", StringComparison.OrdinalIgnoreCase))
        {
            return "La cuenta de Administration del perfil no pudo entrar: verificá el perfil.";
        }
        if (causa.Contains("certificate", StringComparison.OrdinalIgnoreCase))
        {
            return "El servidor usa un certificado que no es de confianza: marcá la casilla de confiar en el certificado al crear el perfil.";
        }
        return null;
    }

    /// <param name="previos">Pasos hechos antes de esta corrida (al retomar): la cuenta y el porcentaje siguen desde ahí.</param>
    public static ProgresoDeMigracion Interpretar(IEnumerable<string> lineas, int? total, int previos = 0)
    {
        var progreso = new ProgresoDeMigracion(null, null, null, "preparando la base", previos, total);
        foreach (var linea in lineas.Select(l => l.Trim()))
        {
            progreso = Avanzar(progreso, linea);
        }
        return progreso;
    }

    private static ProgresoDeMigracion Avanzar(ProgresoDeMigracion p, string linea)
    {
        var dominio = Dominio().Match(linea);
        if (dominio.Success)
        {
            return p with { Dominio = dominio.Groups["nombre"].Value, Codigo = dominio.Groups["codigo"].Value, Contexto = null, Fase = "preparando el dominio", Paso = p.Paso + 1 };
        }
        var contexto = Contexto().Match(linea);
        if (contexto.Success)
        {
            return p with { Contexto = contexto.Groups["contexto"].Value };
        }
        return linea switch
        {
            _ when linea.StartsWith("> Command: dotnet build", StringComparison.Ordinal) => p with { Fase = "compilando" },
            _ when linea.Contains("(inicial del dominio)", StringComparison.Ordinal) => p with { Fase = "actualizando la base" },
            _ when linea.StartsWith("> Command: dotnet ef migrations add", StringComparison.Ordinal) => p with { Fase = "generando la migración" },
            _ when linea.Contains("(final del dominio)", StringComparison.Ordinal) => p with { Fase = "aplicando la migración generada" },
            // Terminado el update final del último paso, lo que sigue son los objetos y permisos de toda la base.
            _ when linea.StartsWith("> Resultado", StringComparison.Ordinal) && p.Fase == "aplicando la migración generada" && p.Paso == p.Total
                => p with { Dominio = null, Contexto = null, Fase = FaseFinal, Paso = 0 },
            _ => p
        };
    }
}
