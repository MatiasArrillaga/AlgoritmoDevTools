using System.Text.RegularExpressions;

using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>Las acciones de <c>dev.ps1</c> que ofrece DevTools, cada una con su línea de comando exacta.</summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public sealed partial class AccionesDePerfil(LanzadorDevPs1 lanzador)
{
    [GeneratedRegex(@"^(?<identidad>[^:]+):\s*(?<estado>aprobada|fallida)\s*\|\s*catalogo:\s*(?<catalogo>.*?)\s*\|\s*usuario:\s*(?<usuario>.*)$")]
    private static partial Regex LineaDeIdentidad();

    [GeneratedRegex(@"^\s+Instancia:\s*(?<servidor>.*?)\s*\|\s*(?<detalle>.*)$")]
    private static partial Regex LineaDeInstancia();

    public Task<ProcessRunner.ProcessResult> UsarAsync(string perfil, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["use", perfil], linea, ct);

    public Task<ProcessRunner.ProcessResult> CrearPerfilAsync(AltaDePerfil alta, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.CrearPerfilAsync(alta, linea, ct);

    public Task<ProcessRunner.ProcessResult> VerificarAsync(string perfil, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["db", "verify", "-Profile", perfil], linea, ct);

    public Task<ProcessRunner.ProcessResult> AdoptarAsync(string? servidor, string? baseDeDatos, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(
            [
                "db", "adopt",
                .. string.IsNullOrWhiteSpace(servidor) ? (string[])[] : ["-Server", servidor],
                .. string.IsNullOrWhiteSpace(baseDeDatos) ? (string[])[] : ["-Database", baseDeDatos]
            ],
            linea,
            ct);

    public Task<ProcessRunner.ProcessResult> CrearBaseAsync(bool cargarDatosIdempotentes, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["db", "30", .. cargarDatosIdempotentes ? (string[])["-CargarDatosIdempotentes"] : []], linea, ct);

    public Task<ProcessRunner.ProcessResult> ActualizarBaseAsync(string? dominio, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["db", "31", .. string.IsNullOrWhiteSpace(dominio) ? (string[])[] : ["-Domain", dominio]], linea, ct);

    public Task<ProcessRunner.ProcessResult> EliminarAsync(string perfil, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["profiles", "remove", perfil, "-Confirm"], linea, ct);

    /// <summary>Guarda la selección de Tye en el perfil activo (<c>SOFTCEREALCORE_TYE_SERVICES</c>), validada por dev.ps1.</summary>
    public Task<ProcessRunner.ProcessResult> GuardarServiciosTyeAsync(IEnumerable<string> destinos, Action<string, bool>? linea, CancellationToken ct = default) =>
        lanzador.EjecutarAsync(["tye", "services", .. destinos], linea, ct);

    /// <summary>Si el checkout trae <c>dev.ps1 tye add</c> (modo aditivo). Se lee de la ayuda, sin abrir procesos.</summary>
    public static bool SoportaTyeAdd() => AyudaContiene("tye add");

    /// <summary>
    /// Si <c>dev.ps1 run</c> acepta <c>-Watch</c>. Sin watch, Tye no reinicia un servicio al tocar su proyecto,
    /// que es como la barra reinicia servicios sueltos.
    /// </summary>
    /// <remarks>dev.ps1 acepta las dos formas (<c>-Watch</c> y <c>--watch</c>); la ayuda puede mencionar cualquiera.</remarks>
    public static bool SoportaWatch() => AyudaContiene("--watch") || AyudaContiene("-Watch");

    /// <summary>Si <c>dev.ps1 db 31</c> acepta <c>-FromDomain</c> para retomar una corrida desde un dominio.</summary>
    public static bool SoportaRetomar() => AyudaContiene("-FromDomain");

    /// <summary>Argumentos de dev.ps1 para las acciones largas, que corren desacopladas (<see cref="EjecucionDesacoplada"/>).</summary>
    public static IReadOnlyList<string> ArgumentosDeActualizar(string? dominio, string? desdeDominio) =>
    [
        "db", "31",
        .. string.IsNullOrWhiteSpace(dominio) ? (string[])[] : ["-Domain", dominio],
        .. string.IsNullOrWhiteSpace(desdeDominio) ? (string[])[] : ["-FromDomain", desdeDominio]
    ];

    public static IReadOnlyList<string> ArgumentosDeCrearBase(bool cargarDatosIdempotentes) =>
        ["db", "30", .. cargarDatosIdempotentes ? (string[])["-CargarDatosIdempotentes"] : []];

    public static IReadOnlyList<string> ArgumentosDeAdoptar() => ["db", "adopt"];

    /// <summary>
    /// Adopt de una base que no es la del perfil en uso: dev.ps1 busca el perfil por servidor y catálogo (los dos tienen
    /// que coincidir con su Administration; el catálogo, con mayúsculas). Al terminar, dev.ps1 lo deja en uso.
    /// </summary>
    public static IReadOnlyList<string> ArgumentosDeAdoptar(string servidor, string catalogo) =>
        ["db", "adopt", "-Server", servidor, "-Database", catalogo];

    private static bool AyudaContiene(string texto)
    {
        var ayuda = Path.Combine(RutasDeTrabajo.AlgoritmoCore, "Dev", "dev.help.txt");
        return File.Exists(ayuda) && File.ReadAllText(ayuda).Contains(texto, StringComparison.Ordinal);
    }

    /// <summary>Interpreta la salida de <c>dev.ps1 db verify</c>: una línea por identidad seguida de su instancia.</summary>
    public static IReadOnlyList<ResultadoDeVerificacion> InterpretarVerificacion(string salida)
    {
        var resultados = new List<ResultadoDeVerificacion>();
        foreach (var linea in salida.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            var identidad = LineaDeIdentidad().Match(linea);
            var instancia = LineaDeInstancia().Match(linea);
            if (identidad.Success)
            {
                resultados.Add(new ResultadoDeVerificacion(
                    identidad.Groups["identidad"].Value.Trim(),
                    identidad.Groups["estado"].Value == "aprobada",
                    Vacio(identidad.Groups["catalogo"].Value),
                    Vacio(identidad.Groups["usuario"].Value),
                    null,
                    null));
            }
            else if (instancia.Success && resultados.Count > 0)
            {
                resultados[^1] = resultados[^1] with
                {
                    Servidor = Vacio(instancia.Groups["servidor"].Value),
                    Detalle = Vacio(instancia.Groups["detalle"].Value)
                };
            }
        }
        return resultados;
    }

    private static string? Vacio(string valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
