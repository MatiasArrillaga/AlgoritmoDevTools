using AlgoritmoDevTools.Core.Infrastructure;
using AlgoritmoDevTools.Integrations.SoftCerealCore;
using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.UI.Servicios;
using Microsoft.AspNetCore.Components;

namespace AlgoritmoDevTools.UI.Paginas;

/// <summary>
/// Base de datos nueva desde Perfiles: crear desde cero (dev.ps1 db 30) o restaurar un backup
/// (<see cref="RestauradorDeBases"/>). Las dos pasan por el alta, así siempre terminan con su perfil creado, en uso,
/// preparado y verificado.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public partial class PerfilesPagina
{
    [Inject]
    private IDialogosDelSistema Dialogos { get; set; } = default!;

    /// <summary>Valor del combo de bases que pide un .bak para restaurar.</summary>
    private const string OpcionRestaurar = "__restaurar__";

    /// <summary>Modo pedido con los botones de Base de datos nueva, que se aplica cuando el combo de bases termina de cargar.</summary>
    private string? _modoPendiente;

    private bool _confirmandoDesdeCero;
    private bool _cargarDatosIdempotentes;

    private bool _restaurar;
    private string _rutaDelBackup = string.Empty;
    /// <summary>Nombre que se propone para la base que se crea o se restaura.</summary>
    private const string NombreSugerido = "Algoritmo";

    private string _nombreRestaurada = NombreSugerido;
    private bool _reemplazarRestaurada;
    private bool _confirmandoReemplazo;
    /// <summary>Se están leyendo los archivos del backup antes de lanzar la restauración.</summary>
    private bool _preparandoRestauracion;

    /// <summary>La restauración corre como tarea de dev.ps1 desacoplada: sigue aunque se cierre DevTools.</summary>
    private bool RestaurandoAhora => _preparandoRestauracion || (Tarea.Corriendo && Tarea.Estado?.Accion == TareaDePerfiles.AccionRestaurar);
    private (string Mensaje, string? Sugerencia)? _errorDeRestauracion;

    /// <summary>Abre el alta con el combo de bases en "Base nueva" o en "Restaurar desde un backup".</summary>
    private async Task AbrirAltaEn(string modo)
    {
        _modoPendiente = modo;
        _mostrandoEliminar = false;
        if (!_mostrandoAlta)
        {
            _mostrandoAlta = true;
            if (_conexionElegidaId == 0)
            {
                await PreseleccionarDelPerfilEnUso();
            }
        }
        // Crear y restaurar no necesitan la lista de bases: el modo se aplica aunque el servidor no haya contestado.
        if (!_cargandoBases)
        {
            AplicarModoPendiente();
        }
    }

    private void AplicarModoPendiente()
    {
        if (_modoPendiente is not { } modo)
        {
            return;
        }
        _modoPendiente = null;
        _baseNueva = modo == OpcionBaseNueva;
        _restaurar = modo == OpcionRestaurar;
        // Se propone Algoritmo si el campo quedó vacío; lo que el usuario ya escribió se respeta.
        if (_baseNueva && string.IsNullOrWhiteSpace(_nombreBaseNueva)) _nombreBaseNueva = NombreSugerido;
        if (_restaurar && string.IsNullOrWhiteSpace(_nombreRestaurada)) _nombreRestaurada = NombreSugerido;
        _confirmandoDesdeCero = false;
        _errorDeRestauracion = null;
    }

    // --- Crear desde cero ---------------------------------------------------------------------------------

    private void PedirCrearDesdeCero()
    {
        var nombre = _nombreBaseNueva.Trim();
        if (_bases.Contains(nombre, StringComparer.OrdinalIgnoreCase))
        {
            Informar($"{nombre} ya existe en el servidor: elegí otro nombre o restaurá un backup sobre ella.", "estado-advertencia");
            return;
        }
        if (PerfilesService.TyeEnEjecucion)
        {
            Informar("Detené Tye, APIs, sidecars y UI antes de crear la base: dev.ps1 lo exige.", "estado-advertencia");
            return;
        }
        _confirmandoDesdeCero = true;
    }

    private async Task CrearDesdeCero()
    {
        _confirmandoDesdeCero = false;
        // Crea el perfil (o usa el que ya apunta a ese catálogo) y sigue con CrearBaseRecienCreada.
        await UsarBase();
    }

    /// <summary>Crea la base del perfil recién creado con db 30, que ya deja los usuarios por dominio; al terminar se verifica.</summary>
    private void CrearBaseRecienCreada(string perfil)
    {
        if (PerfilesService.TyeEnEjecucion)
        {
            Informar($"Perfil {perfil} creado, pero la base no: detené Tye y creala desde cero de nuevo.", "estado-advertencia");
            return;
        }
        var migraciones = _perfiles.Catalogo()?.Migraciones();
        IniciarTarea(TareaDePerfiles.AccionCrearBase, AccionesDePerfil.ArgumentosDeCrearBase(_cargarDatosIdempotentes),
            TareaDePerfiles.PasosDeMigracion(migraciones, null, null), perfil,
            $"Perfil {perfil} creado y su base creada desde cero.",
            $"Perfil {perfil} creado, pero la base no se pudo crear: revisá la salida.");
    }

    // --- Restaurar un backup ------------------------------------------------------------------------------

    private bool PuedeRestaurar => ConexionActual() is not null && !Ocupado && !RestaurandoAhora && !Tarea.Corriendo
        && !string.IsNullOrWhiteSpace(_rutaDelBackup) && !string.IsNullOrWhiteSpace(_nombreRestaurada);

    private PedidoDeRestauracion PedidoActual(SavedConnection conexion)
    {
        // Restaurar pide sysadmin o dbcreator: con la credencial SQL de uso diario no alcanza, igual que para preparar.
        var integrada = conexion.UseIntegratedSecurity || _administrarConWindows;
        return new PedidoDeRestauracion(conexion.Server.Trim(), integrada, integrada ? null : conexion.User,
            integrada ? null : conexion.Password, _rutaDelBackup.Trim(), _nombreRestaurada.Trim(), _reemplazarRestaurada);
    }

    /// <summary>Abre el diálogo en la carpeta de backups de la instancia: el servicio de SQL ya puede leer ahí.</summary>
    private async Task ElegirBackup()
    {
        if (ConexionActual() is not { } conexion)
        {
            return;
        }
        var carpeta = await RestauradorDeBases.CarpetaDeBackupsAsync(PedidoActual(conexion));
        var elegidos = await Dialogos.ElegirArchivos("Elegí el backup a restaurar", "Backups de SQL Server|*.bak|Todos los archivos|*.*",
            carpeta is not null && Directory.Exists(carpeta) ? carpeta : null);
        if (elegidos.Count > 0)
        {
            _rutaDelBackup = elegidos[0];
        }
    }

    private async Task PedirRestaurar()
    {
        if (ConexionActual() is not { } conexion || !PuedeRestaurar)
        {
            return;
        }
        if (PerfilesService.TyeEnEjecucion)
        {
            Informar("Detené Tye, APIs, sidecars y UI antes de restaurar: después se prepara la base con dev.ps1.", "estado-advertencia");
            return;
        }
        _errorDeRestauracion = null;
        string? estado;
        try
        {
            estado = await RestauradorDeBases.EstadoAsync(PedidoActual(conexion));
        }
        catch (Exception ex)
        {
            _errorDeRestauracion = (ex.Message, RestauradorDeBases.Sugerir(ex.Message));
            return;
        }
        // Una restauración cortada deja la base en RESTORING, sin datos utilizables: se reemplaza sin preguntar.
        if (string.Equals(estado, "RESTORING", StringComparison.OrdinalIgnoreCase))
        {
            _reemplazarRestaurada = true;
            Informar($"{_nombreRestaurada.Trim()} había quedado a medio restaurar: se reemplaza.", "estado-neutro");
            await Restaurar();
            return;
        }
        var existe = estado is not null;
        if (existe && !_reemplazarRestaurada)
        {
            Informar($"Ya hay una base {_nombreRestaurada.Trim()} en {conexion.Server}: elegí otro nombre o tildá Reemplazar.", "estado-advertencia");
            return;
        }
        if (existe)
        {
            // Pisar una base es irreversible: se confirma aparte.
            _confirmandoReemplazo = true;
            return;
        }
        await Restaurar();
    }

    private async Task Restaurar()
    {
        _confirmandoReemplazo = false;
        if (ConexionActual() is not { } conexion)
        {
            return;
        }
        var pedido = PedidoActual(conexion);
        _baseElegida = pedido.Base;

        // Lo previo se resuelve acá (archivos del backup, destinos, si la base existe): si el servidor no puede leer el
        // .bak, el error aparece enseguida y no en el log de la tarea.
        PlanDeRestauracion plan;
        try
        {
            _preparandoRestauracion = true;
            plan = await Task.Run(() => RestauradorDeBases.PrepararAsync(pedido));
        }
        catch (Exception ex)
        {
            _errorDeRestauracion = (ex.Message, RestauradorDeBases.Sugerir(ex.Message));
            return;
        }
        finally
        {
            _preparandoRestauracion = false;
        }

        // El perfil se decide con la lista de esta pantalla; crearlo y prepararlo lo hace el script desacoplado.
        var existente = PerfilDeLaBase;
        AltaDePerfil? alta = null;
        if (existente is null)
        {
            var integrada = conexion.UseIntegratedSecurity || _administrarConWindows;
            alta = new AltaDePerfil(NombreLibre(pedido.Base), AltaDePerfil.NormalizarServidor(conexion.Server), pedido.Base, integrada,
                integrada ? null : conexion.User, integrada ? null : conexion.Password, _confiarEnCertificado, Seleccionar: false);
        }
        var perfil = existente?.Nombre ?? alta!.Nombre;
        var servidorDelPerfil = existente?.Servidor ?? alta!.Servidor;
        // db adopt deja en uso el perfil que prepara: el script vuelve al que estaba (si había uno y es otro).
        var anterior = Activo?.Nombre is { } enUso && !string.Equals(enUso, perfil, StringComparison.OrdinalIgnoreCase) ? enUso : null;
        var datos = RestauradorDeBases.DatosParaElScript(pedido, plan, alta, existente?.Nombre, servidorDelPerfil, anterior);

        // Desacoplada como el 30 y el 31: sigue aunque se cambie de herramienta o se cierre DevTools.
        if (!Tarea.Iniciar(TareaDePerfiles.AccionRestaurar, perfil, ["restaurar", "backup"], 100,
                lanzar: log => LanzadorDevPs1.IniciarRestauracionDesacoplada(datos, log)))
        {
            Informar("Ya hay una tarea de dev.ps1 corriendo: esperá a que termine.", "estado-advertencia");
            return;
        }
        _fuenteTarea = true;
        _verificacion = [];
        _alTerminar = ($"{pedido.Base} restaurada y preparada con el perfil {perfil}.",
            $"No se pudo terminar de restaurar {pedido.Base}: revisá el error y la salida.", perfil);
        _restaurar = false;
        _rutaDelBackup = string.Empty;
        _mostrandoAlta = false;
        Informar($"Restaurando {pedido.Base}: sigue aunque cambies de herramienta o cierres DevTools.", "estado-neutro");
    }
}
