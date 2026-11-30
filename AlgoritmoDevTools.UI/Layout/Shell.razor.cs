using AlgoritmoDevTools.Core.Theming;
using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.UI;
using AlgoritmoDevTools.UI.Componentes;
using AlgoritmoDevTools.UI.Servicios;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AlgoritmoDevTools.UI.Layout;

public partial class Shell : IDisposable
{
    [Inject]
    private BarraDeEstado Estado { get; set; } = default!;

    [Inject]
    private TareaDePerfiles Tarea { get; set; } = default!;

    [Inject]
    private ServicioDeActualizaciones Actualizaciones { get; set; } = default!;

    [Inject]
    private Avisos Avisos { get; set; } = default!;

    [Inject]
    private IReinicioDeLaAplicacion _reinicio { get; set; } = default!;

    [Inject]
    private INotificacionesDeEscritorio Notificaciones { get; set; } = default!;

    /// <summary>Qué está mostrando el panel central.</summary>
    private enum Vista { Home, Herramienta, Configuraciones }

    private readonly ServicioDeTemas _temas = ServicioDeTemas.Instancia;
    private readonly PerfilesService _perfiles = PerfilesService.Shared;

    private HerramientaUI? _seleccionada;
    private Vista _vista = Vista.Home;
    private string _descripcion = string.Empty;
    private string _servidor = "Servidor: -";
    private string _base = "Base: -";
    private string _perfil = "Perfil: -";
    private string _mensaje = string.Empty;

    /// <summary>Con qué sección abre Configuraciones. Null es la primera, que es lo habitual.</summary>
    private Paginas.Seccion? _seccionDeConfiguraciones;

    /// <summary>
    /// Cuántas veces se pidió una sección puntual. Es el <c>@key</c> de Configuraciones: cambiarlo
    /// la rearma para que tome la sección pedida. Ver <see cref="AbrirConfiguraciones"/>.
    /// </summary>
    private int _pedidoDeSeccion;

    /// <summary>La pastilla de la versión que está a la vista, para poder reemplazarla.</summary>
    private Guid? _avisoDeVersion;

    /// <summary>
    /// Qué situación de versión ya se avisó. Es lo que hace que cerrar la pastilla la cierre de
    /// verdad: sin esto, el siguiente chequeo la volvería a poner.
    /// </summary>
    private string? _versionAvisada;

    protected override void OnInitialized()
    {
        _temas.TemaCambiado += OnTemaCambiado;
        _perfiles.Cambio += OnPerfilCambio;
        Tarea.Cambio += OnTareaCambio;
        Tarea.Terminada += OnTareaTerminada;
        Estado.Cambio += OnEstadoCambio;
        Actualizaciones.Cambio += OnActualizacionesCambio;

        // Siempre arranca en el inicio: es el resumen de cómo quedó el entorno, que es justo lo
        // que se quiere ver al abrir.
        AbrirHome();
    }

    /// <summary>Muestra el perfil activo y después busca actualizaciones sin bloquear el arranque.</summary>
    protected override async Task OnInitializedAsync()
    {
        _perfiles.Observar();
        ActualizarBarraDeEstado();

        // Si GitHub no contesta, la aplicación ya está andando y nadie se entera. El resultado lo muestra el inicio.
        await Actualizaciones.BuscarAsync();
    }

    private void ActualizarBarraDeEstado()
    {
        var activo = _perfiles.Activo;
        _servidor = $"Servidor: {activo?.Servidor ?? "-"}";
        _base = $"Base: {activo?.Catalogo ?? "-"}";
        // El perfil, el servidor y la base viven acá y en ninguna pantalla: el mensaje queda para avisos y para
        // lo que le falta al perfil (sin perfiles, sin perfil activo, incompleto).
        _perfil = $"Perfil: {activo?.Nombre ?? "-"}";
        _mensaje = activo is { Estado: EstadoDelPerfil.Configurado } ? string.Empty : _perfiles.Resumen();
    }

    private void OnTareaCambio(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    /// <summary>
    /// Avisa que terminó una tarea de dev.ps1 (migración, crear, restaurar, preparar) desde cualquier pantalla: una
    /// pastilla, la barra de estado y, si DevTools no es la ventana activa, una notificación de Windows. Las pantallas
    /// que la lanzaron siguen con sus propios mensajes y la verificación; esto es para quien ya no las está mirando.
    /// </summary>
    private void OnTareaTerminada(object? sender, int codigo) => _ = InvokeAsync(() =>
    {
        if (Tarea.Estado is not { } tarea)
        {
            return;
        }
        var (texto, clase) = codigo == 0
            ? ($"{tarea.Accion}: terminó bien.", "estado-exito")
            : Tarea.Pausada ? ($"{tarea.Accion}: pausada antes de {Tarea.DominioQueFallo}.", "estado-advertencia")
            : Tarea.Frenada ? ($"{tarea.Accion}: frenada.", "estado-advertencia")
            : ($"{tarea.Accion}: falló{(Tarea.DominioQueFallo is { } dominio ? $" en {dominio}" : string.Empty)}. {Tarea.Error?.Resumen}".TrimEnd(), "estado-error");
        var conPerfil = string.IsNullOrWhiteSpace(tarea.Perfil) ? texto : $"{texto} (perfil {tarea.Perfil})";
        Avisos.Mostrar(conPerfil, clase);
        Estado.Informar(conPerfil, clase);
        Notificaciones.Mostrar($"DevTools · {tarea.Accion}", conPerfil, clase == "estado-error");
        StateHasChanged();
    });

    /// <summary>El perfil puede cambiar desde Perfiles, la barra, el widget o una consola: la barra lo sigue sin recargar.</summary>
    private void OnPerfilCambio(object? sender, EventArgs e) => InvokeAsync(() =>
    {
        ActualizarBarraDeEstado();
        StateHasChanged();
    });

    private bool EsSeleccionada(string id) => _vista == Vista.Herramienta && _seleccionada?.Id == id;

    private void Abrir(HerramientaUI herramienta)
    {
        _seleccionada = herramienta;
        _vista = Vista.Herramienta;
        _descripcion = herramienta.Descripcion;

    }

    private void AbrirHome()
    {
        _vista = Vista.Home;
        _descripcion = "Resumen de lo que hay configurado en este equipo.";
    }

    private void AbrirConfiguraciones(Paginas.Seccion? seccion = null)
    {
        _seccionDeConfiguraciones = seccion;

        // Sólo cuando se pide una sección puntual: es lo que hace que el componente se arme de
        // nuevo y la tome aunque ya se esté en Configuraciones. Entrar por el ícono no lleva
        // sección, y ahí no hay por qué rearmar nada.
        if (seccion is not null) _pedidoDeSeccion++;

        _vista = Vista.Configuraciones;
        _descripcion = "Ajusta la apariencia y el comportamiento de Algoritmo DevTools.";
    }

    private void OnTemaCambiado(object? sender, EventArgs e) => InvokeAsync(StateHasChanged);

    private void OnEstadoCambio(object? sender, EventArgs e) => InvokeAsync(StateHasChanged);

    private void OnActualizacionesCambio(object? sender, EventArgs e) => InvokeAsync(() =>
    {
        RefrescarAvisoDeVersion();
        StateHasChanged();
    });

    /// <summary>
    /// Deja a la vista una pastilla con lo que hay para hacer con la versión, y nada si no hay nada.
    ///
    /// Antes esto era un bloque en el inicio, y ahí sólo se veía estando en el inicio: quien abría
    /// la aplicación y se iba derecho a una herramienta no se enteraba de que había una versión
    /// nueva. La pastilla vive en el armazón, así que aparece donde sea que esté el usuario.
    ///
    /// Esta <b>no expira</b>: lleva un botón, y un ofrecimiento que se va solo a los seis segundos
    /// no es un ofrecimiento.
    ///
    /// Se avisa una vez por situación —lo recuerda <c>_versionAvisada</c>—, así que cerrarla la
    /// cierra de verdad y no vuelve con el siguiente chequeo. Para volver a ella está
    /// Configuraciones, en Actualizaciones.
    /// </summary>
    private void RefrescarAvisoDeVersion()
    {
        var instalada = Actualizaciones.EsperandoReinicio;
        var nueva = Actualizaciones.Disponible;

        var situacion = instalada is not null ? $"reinicio:{instalada.Etiqueta}"
            : nueva is not null ? $"nueva:{nueva.Etiqueta}"
            : null;

        if (situacion == _versionAvisada) return;

        if (_avisoDeVersion is { } anterior) Avisos.Cerrar(anterior);

        _versionAvisada = situacion;
        _avisoDeVersion = null;

        if (instalada is not null)
        {
            _avisoDeVersion = Avisos.Fijar(
                $"Quedó instalada la {instalada.Etiqueta}. Empieza a correr cuando reinicies.",
                "estado-exito",
                "Reiniciar ahora",
                ReiniciarAhora);
        }
        else if (nueva is not null)
        {
            _avisoDeVersion = Avisos.Fijar(
                $"Hay una versión nueva: {nueva.Etiqueta}. Tenés la {ServicioDeActualizaciones.VersionActual.ToString(3)}.",
                "estado-neutro",
                "Actualizar",
                IrAActualizaciones);
        }
    }

    /// <summary>
    /// Lleva a Configuraciones, en Actualizaciones, desde la pastilla.
    ///
    /// El repintado va explícito y no se puede sacar: cambiar de vista desde acá no es un clic del
    /// armazón sino de <c>Pastillas</c>, y Blazor sólo redibuja solo al componente cuyo controlador
    /// atendió el clic. Sin esto, el botón cambia la vista y la pantalla se queda como estaba,
    /// exactamente como si no hiciera nada.
    /// </summary>
    private void IrAActualizaciones()
    {
        AbrirConfiguraciones(Paginas.Seccion.Actualizaciones);
        InvokeAsync(StateHasChanged);
    }

    /// <summary>Cierra y vuelve a abrir, para que empiece a correr la versión ya instalada.</summary>
    private void ReiniciarAhora() => _reinicio.Reiniciar();

    public void Dispose()
    {
        _temas.TemaCambiado -= OnTemaCambiado;
        _perfiles.Cambio -= OnPerfilCambio;
        Tarea.Cambio -= OnTareaCambio;
        Tarea.Terminada -= OnTareaTerminada;
        Estado.Cambio -= OnEstadoCambio;
        Actualizaciones.Cambio -= OnActualizacionesCambio;
    }
}
