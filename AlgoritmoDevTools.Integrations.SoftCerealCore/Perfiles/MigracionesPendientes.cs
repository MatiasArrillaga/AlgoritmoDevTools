using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>Una migración del checkout: el contexto de su <c>[DbContext(typeof(...))]</c> y el id de su <c>[Migration("...")]</c>.</summary>
public sealed record MigracionDelCheckout(string Contexto, string Id)
{
    /// <summary>
    /// Las <c>MANUAL_</c> corren en cada <c>database update</c>: <c>AlgoritmoHistoryRepository</c> las informa como no
    /// aplicadas aunque estén en el historial. No cuentan como pendientes.
    /// </summary>
    public bool EsManual => MigracionesPendientes.EsManual(Id);
}

/// <summary>Lo que le falta a un contexto: migraciones del checkout que no están en el historial de la base.</summary>
/// <param name="Manuales">Migraciones <c>MANUAL_</c> del contexto: corren siempre, no son pendientes.</param>
public sealed record PendientesDeContexto(ContextoDeMigracion Contexto, IReadOnlyList<string> Pendientes, int Manuales);

/// <summary>Resultado de comparar el checkout con la base del perfil, contexto por contexto en el orden del catálogo.</summary>
/// <param name="HistorialExiste">La base tiene <c>dbo.__EFMigrationsHistory</c>; si no, todo está pendiente.</param>
public sealed record EstadoDeMigraciones(IReadOnlyList<PendientesDeContexto> Contextos, bool HistorialExiste)
{
    public int Total => Contextos.Sum(c => c.Pendientes.Count);

    /// <summary>Pendientes de todos los contextos de un dominio (por código del catálogo).</summary>
    public int PendientesDe(string codigo) => Contextos
        .Where(c => c.Contexto.Codigo.Equals(codigo, StringComparison.OrdinalIgnoreCase))
        .Sum(c => c.Pendientes.Count);

    /// <summary>
    /// Códigos de los dominios con pendientes, en el orden en que los recorre el 31: el de la primera aparición de cada
    /// dominio en el catálogo, que es también el punto donde arranca <c>-FromDomain</c>.
    /// </summary>
    public IReadOnlyList<string> DominiosPendientes => Contextos
        .OrderBy(c => c.Contexto.Orden)
        .Select(c => c.Contexto.Codigo)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(codigo => PendientesDe(codigo) > 0)
        .ToList();
}

/// <summary>
/// Indicador de qué dominios tienen migraciones del checkout sin aplicar en la base del perfil. Lee los atributos de los
/// <c>.cs</c> de la carpeta <c>Migrations</c> (sin compilar) y el historial de EF de la base (sólo SELECT).
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class MigracionesPendientes
{
    /// <summary>Historial único que comparten todos los contextos del catálogo (ningún DbContext lo redefine).</summary>
    public const string TablaDeHistorial = "dbo.__EFMigrationsHistory";

    /// <summary>Servidor compartido: el indicador nunca se conecta a él.</summary>
    public const string ServidorCompartido = "10.1.85.92";

    private const string PrefijoManual = "MANUAL_";

    // Sin anclar al corchete: hay migraciones con los dos atributos en una sola lista ("[DbContext(...),Migration(...)]").
    private static readonly Regex AtributoDbContext = new(
        @"\bDbContext(?:Attribute)?\s*\(\s*typeof\s*\(\s*(?:global::)?(?:[\w]+\.)*(?<contexto>\w+)\s*\)\s*\)", RegexOptions.Compiled);

    private static readonly Regex AtributoMigration = new(
        @"\bMigration(?:Attribute)?\s*\(\s*""(?<id>[^""]+)""\s*\)", RegexOptions.Compiled);

    /// <summary>Mismo criterio que <c>CommonExtensions.IsManualMigration</c> de AlgoritmoCore: contiene MANUAL_, sin importar mayúsculas.</summary>
    public static bool EsManual(string id) => id.Contains(PrefijoManual, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Migraciones declaradas en el texto de un archivo. Cada <c>[Migration]</c> va con el <c>[DbContext]</c> más
    /// cercano; una migración sin <c>[DbContext]</c> no la aplica ningún contexto (EF la descarta) y se ignora.
    /// </summary>
    public static IReadOnlyList<MigracionDelCheckout> LeerDesdeTexto(string contenido)
    {
        var contextos = AtributoDbContext.Matches(contenido).Select(m => (m.Index, Nombre: m.Groups["contexto"].Value)).ToList();
        if (contextos.Count == 0)
        {
            return [];
        }
        return AtributoMigration.Matches(contenido)
            .Select(m => new MigracionDelCheckout(
                contextos.MinBy(c => Math.Abs(c.Index - m.Index)).Nombre,
                m.Groups["id"].Value))
            .ToList();
    }

    /// <summary>
    /// Migraciones de una carpeta <c>Migrations</c>, con sus subcarpetas (los contextos secundarios viven en
    /// <c>Migrations/JerarquiaDirDb</c> y similares). Incluye los <c>.Designer.cs</c>, que es donde EF deja los atributos;
    /// excluye los <c>ModelSnapshot</c>. Cada id aparece una vez por contexto.
    /// </summary>
    public static IReadOnlyList<MigracionDelCheckout> LeerCarpeta(string carpetaDeMigraciones)
    {
        if (!Directory.Exists(carpetaDeMigraciones))
        {
            return [];
        }
        return Directory.EnumerateFiles(carpetaDeMigraciones, "*.cs", SearchOption.AllDirectories)
            .Where(ruta => !Path.GetFileName(ruta).EndsWith("ModelSnapshot.cs", StringComparison.OrdinalIgnoreCase))
            .SelectMany(ruta => LeerDesdeTexto(File.ReadAllText(ruta)))
            .Distinct()
            .ToList();
    }

    /// <summary>Carpeta <c>Migrations</c> de un proyecto de infraestructura (<see cref="ContextoDeMigracion.ProyectoInfraestructura"/>).</summary>
    public static string CarpetaDeMigraciones(string raizAlgoritmoCore, string proyectoInfraestructura) =>
        Path.GetFullPath(Path.Combine(raizAlgoritmoCore, proyectoInfraestructura.TrimStart('.', '/', '\\'), "Migrations"));

    /// <summary>
    /// Pendiente = está en el checkout para ese contexto y no está en el historial. Las <c>MANUAL_</c> sólo se cuentan
    /// aparte. Los contextos salen en el orden del catálogo.
    /// </summary>
    /// <param name="delCheckout">Migraciones de la carpeta del proyecto de cada contexto (clave: <c>ProyectoInfraestructura</c>).</param>
    public static EstadoDeMigraciones Comparar(
        IReadOnlyList<ContextoDeMigracion> contextos,
        IReadOnlyDictionary<string, IReadOnlyList<MigracionDelCheckout>> delCheckout,
        IReadOnlySet<string> aplicadas,
        bool historialExiste = true)
    {
        var resultado = contextos
            .OrderBy(c => c.Orden)
            .Select(contexto =>
            {
                var propias = (delCheckout.TryGetValue(contexto.ProyectoInfraestructura, out var migraciones) ? migraciones : [])
                    .Where(m => m.Contexto.Equals(contexto.Contexto, StringComparison.Ordinal))
                    .ToList();
                var pendientes = propias
                    .Where(m => !m.EsManual && !aplicadas.Contains(m.Id))
                    .Select(m => m.Id)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToList();
                return new PendientesDeContexto(contexto, pendientes, propias.Count(m => m.EsManual));
            })
            .ToList();
        return new EstadoDeMigraciones(resultado, historialExiste);
    }

    /// <summary>
    /// Ids del historial de EF de la base, con un único SELECT. Si la tabla no existe (base sin migrar) devuelve un
    /// conjunto vacío y <c>historialExiste = false</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">La cadena apunta al servidor compartido.</exception>
    public static async Task<(IReadOnlySet<string> aplicadas, bool historialExiste)> LeerAplicadasAsync(string cadena, CancellationToken ct = default)
    {
        var constructor = new SqlConnectionStringBuilder(cadena)
        {
            ConnectTimeout = 5,
            ApplicationName = "AlgoritmoDevTools (migraciones pendientes)",
            ApplicationIntent = ApplicationIntent.ReadOnly,
            MultipleActiveResultSets = false
        };
        if (constructor.DataSource.Contains(ServidorCompartido, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"El perfil apunta a {ServidorCompartido}: el indicador no consulta ese servidor.");
        }

        await using var conexion = new SqlConnection(constructor.ConnectionString);
        await conexion.OpenAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandTimeout = 15;
        comando.CommandText = $"""
            IF OBJECT_ID(N'{TablaDeHistorial}', N'U') IS NULL
                SELECT CAST(0 AS bit) AS Existe, CAST(NULL AS nvarchar(150)) AS MigrationId;
            ELSE
                SELECT CAST(1 AS bit) AS Existe, MigrationId FROM {TablaDeHistorial};
            """;
        var aplicadas = new HashSet<string>(StringComparer.Ordinal);
        var existe = true;
        await using var lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            existe = lector.GetBoolean(0);
            if (!lector.IsDBNull(1))
            {
                aplicadas.Add(lector.GetString(1));
            }
        }
        return (aplicadas, existe);
    }

    /// <summary>Lee el checkout y el historial del perfil y los compara. No compila ni escribe nada.</summary>
    public static async Task<EstadoDeMigraciones> RevisarAsync(
        string raizAlgoritmoCore, IReadOnlyList<ContextoDeMigracion> contextos, string cadena, CancellationToken ct = default)
    {
        var delCheckout = contextos
            .Select(c => c.ProyectoInfraestructura)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                proyecto => proyecto,
                proyecto => LeerCarpeta(CarpetaDeMigraciones(raizAlgoritmoCore, proyecto)),
                StringComparer.OrdinalIgnoreCase);
        var (aplicadas, existe) = await LeerAplicadasAsync(cadena, ct);
        return Comparar(contextos, delCheckout, aplicadas, existe);
    }
}
