using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Punto único para saber con qué perfil de desarrollo se trabaja. Reemplaza a la lectura de user-secrets:
/// lee archivos (instantáneo) y avisa con <see cref="Cambio"/> cuando alguien cambia de perfil, también desde consola.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public sealed class PerfilesService : IDisposable
{
    private static readonly Lazy<PerfilesService> _shared = new(() => new PerfilesService());
    private readonly object _candado = new();
    private FileSystemWatcher? _observador;
    private string? _carpetaObservada;
    private Timer? _demora;

    public static PerfilesService Shared => _shared.Value;

    public event EventHandler? Cambio;

    public AccionesDePerfil Acciones { get; } = new(new LanzadorDevPs1());

    /// <summary>El checkout configurado tiene el modelo de perfiles.</summary>
    public bool Disponible => RutasDeTrabajo.TieneModeloDePerfiles;

    public LectorDePerfiles Lector => new(RutasDeTrabajo.DevConfig);

    public LectorDeSesionesTye Sesiones => new(RutasDeTrabajo.AlgoritmoCore);

    public PerfilDeDesarrollo? Activo => Disponible ? Lector.Activo() : null;

    /// <summary>Hay algún proceso de Tye: las acciones que escriben en SQL piden que esté detenido.</summary>
    public static bool TyeEnEjecucion => System.Diagnostics.Process.GetProcessesByName("tye").Length > 0;

    public IReadOnlyList<PerfilDeDesarrollo> Perfiles() => Disponible ? Lector.Todos() : [];

    public LectorDeCatalogo? Catalogo() =>
        File.Exists(RutasDeTrabajo.CatalogoDeDominios) ? new LectorDeCatalogo(RutasDeTrabajo.CatalogoDeDominios) : null;

    /// <summary>Cadena Administration del perfil activo con MARS, para los comandos de <c>ef.ps1</c>.</summary>
    public string? CadenaParaMigraciones()
    {
        var activo = Activo;
        return activo is null ? null : Lector.CadenaParaMigraciones(activo.Nombre);
    }

    /// <summary>Texto corto para barras y encabezados: perfil, servidor y catálogo, o por qué no hay.</summary>
    public string Resumen()
    {
        if (!Disponible)
        {
            return "Checkout sin perfiles de desarrollo (actualizá AlgoritmoCore)";
        }
        var activo = Activo;
        if (activo is null)
        {
            return "Sin perfil activo: elegí uno en Perfiles";
        }
        return activo.Estado == EstadoDelPerfil.Configurado
            ? $"Perfil {activo.Nombre} · {activo.Servidor} · {activo.Catalogo}"
            : $"Perfil {activo.Nombre} ({DescribirEstado(activo.Estado)})";
    }

    public static string DescribirEstado(EstadoDelPerfil estado) => estado switch
    {
        EstadoDelPerfil.Configurado => "configurado",
        EstadoDelPerfil.Incompleto => "incompleto",
        _ => "inválido"
    };

    /// <summary>
    /// Empieza a observar <c>Dev/Config</c> del checkout configurado. Se puede llamar de nuevo: si la carpeta
    /// de repositorios cambió, mueve la observación.
    /// </summary>
    public void Observar()
    {
        lock (_candado)
        {
            var carpeta = RutasDeTrabajo.DevConfig;
            if (carpeta != _carpetaObservada)
            {
                _observador?.Dispose();
                _observador = null;
                _carpetaObservada = carpeta;
                if (Directory.Exists(carpeta))
                {
                    _observador = new FileSystemWatcher(carpeta)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName
                    };
                    _observador.Changed += AlCambiarArchivo;
                    _observador.Created += AlCambiarArchivo;
                    _observador.Deleted += AlCambiarArchivo;
                    _observador.Renamed += AlCambiarArchivo;
                    _observador.EnableRaisingEvents = true;
                }
            }
        }
    }

    /// <summary>Avisa a los interesados después de una acción propia, sin esperar al observador.</summary>
    public void NotificarCambio() => Cambio?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        _observador?.Dispose();
        _demora?.Dispose();
    }

    // Los locks y temporales de dev.ps1 cambian todo el tiempo y no cambian el perfil: sólo cuentan current y los .env.
    private void AlCambiarArchivo(object? sender, FileSystemEventArgs e)
    {
        var nombre = Path.GetFileName(e.FullPath);
        if (nombre.Equals("current", StringComparison.OrdinalIgnoreCase)
            || nombre.EndsWith(".env", StringComparison.OrdinalIgnoreCase)
            || e.ChangeType is WatcherChangeTypes.Deleted or WatcherChangeTypes.Renamed)
        {
            lock (_candado)
            {
                _demora?.Dispose();
                _demora = new Timer(_ => NotificarCambio(), null, 300, Timeout.Infinite);
            }
        }
    }
}
