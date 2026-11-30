using AlgoritmoDevTools.Core.Infrastructure;
using AlgoritmoDevTools.Integrations.SoftCerealCore;
using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.Tools.CommandsMaker.Services;
using AlgoritmoDevTools.UI.Servicios;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AlgoritmoDevTools.UI.Paginas;

/// <summary>
/// Migraciones: comandos de ./ef.ps1 y las acciones largas sobre la base del perfil (db 31 y db 30), que corren
/// desacopladas en <see cref="TareaDePerfiles"/>. El Id de la herramienta sigue siendo "CommandsMaker".
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public partial class CommandsMakerPagina : IDisposable
{
    [Inject]
    private DomainRepository Dominios { get; set; } = default!;

    [Inject]
    private BarraDeEstado Barra { get; set; } = default!;

    [Inject]
    private TareaDePerfiles Tarea { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    private enum AccionDeBase { Ninguna, Dominio, Todos, Retomar }

    private readonly PerfilesService _perfiles = PerfilesService.Shared;
    private IReadOnlyList<ContextoDeMigracion> _migraciones = [];
    private List<string> _todosLosDominios = [];
    private string _dominio = string.Empty;
    private string _contexto = string.Empty;
    private string _ultimoComando = string.Empty;

    private AccionDeBase _confirmando;
    private string? _desdeDominio;
    /// <summary>La salida de dev.ps1 arranca oculta: se despliega con el ojo.</summary>
    private bool _mostrandoSalida;

    /// <summary>Resultado de la verificación que se corre sola cuando la tarea lanzada desde acá termina bien.</summary>
    private string _verificacion = string.Empty;

    /// <summary>Mensajes y perfil a verificar de la tarea lanzada desde esta pantalla; null si no se lanzó desde acá.</summary>
    private (string Exito, string Perfil)? _alTerminar;

    private PerfilDeDesarrollo? Perfil => _perfiles.Activo;

    private bool HayPerfilUtilizable => Perfil is { Estado: EstadoDelPerfil.Configurado };

    private bool Ocupado => Tarea.Corriendo;

    /// <summary>Dominio del combo de "Sólo"; null hasta que se elige uno (se propone el de los comandos al abrir).</summary>
    private string? _soloElegido;

    /// <summary>Dominio a migrar con "Sólo": independiente del combo de los comandos una vez elegido.</summary>
    private string SoloCodigo => _soloElegido ??= CodigoDelDominio;

    private string NombreDe(string codigo) =>
        DominiosEnOrden.FirstOrDefault(d => d.Codigo.Equals(codigo, StringComparison.OrdinalIgnoreCase)).Nombre ?? codigo;

    /// <summary>Dominio elegido a mano en el combo de "Desde"; null = se propone el que corresponde.</summary>
    private string? _desdeElegido;

    /// <summary>Propuesta de "Desde" cuando no hay dónde retomar: el dominio de los comandos al abrir, y queda fija.</summary>
    private string? _desdeInicial;

    /// <summary>
    /// Desde qué dominio se migra: el elegido en el combo; si no se eligió, donde quedó el último 31 (falló, se pausó o
    /// se frenó); si no hay, el dominio de los comandos al abrir la pantalla. Igual que "Sólo", cambiar después el
    /// combo de los comandos no lo arrastra.
    /// </summary>
    private string DesdeCodigo => _desdeElegido
        ?? (Tarea.HayQueRetomar ? Tarea.DominioQueFallo : null)
        ?? (_desdeInicial ??= CodigoDelDominio);

    /// <summary>Un dominio por código, en el orden en que los recorre el 31 (el del catálogo).</summary>
    private IEnumerable<(string Codigo, string Nombre)> DominiosEnOrden => _migraciones
        .Select(m => (m.Codigo, m.Dominio))
        .DistinctBy(m => m.Codigo, StringComparer.OrdinalIgnoreCase);

    /// <summary>Opciones de los desplegables de "Sólo" y "Desde": nombre y código; en "Desde", marca dónde quedó el 31.</summary>
    private IEnumerable<(string Valor, string Texto)> OpcionesDeDominio(bool marcarDondeQuedo) => DominiosEnOrden.Select(d =>
        (d.Codigo, $"{d.Nombre} ({d.Codigo})"
            + (marcarDondeQuedo && Tarea.HayQueRetomar && d.Codigo == Tarea.DominioQueFallo ? " · donde quedó" : string.Empty)));

    /// <summary>Por qué "Desde" está o no habilitado: hace falta un dev.ps1 que acepte -FromDomain.</summary>
    private string TituloDeRetomar => AccionesDePerfil.SoportaRetomar()
        ? $"dev.ps1 db 31 -FromDomain {DesdeCodigo}: migra desde ese dominio hasta el final, en el orden del catálogo."
        : "El dev.ps1 de tu checkout de AlgoritmoCore todavía no acepta -FromDomain: hace falta traer ese cambio.";


    private IEnumerable<ContextoDeMigracion> ContextosDelDominio =>
        _migraciones.Where(m => m.Dominio.Equals(_dominio, StringComparison.OrdinalIgnoreCase));

    private ContextoDeMigracion ContextoElegido =>
        ContextosDelDominio.FirstOrDefault(m => m.Contexto == _contexto) ?? GeneradorDeComandos.ContextoBase(_dominio);

    private string CodigoDelDominio => ContextoElegido.Codigo;

    protected override void OnInitialized()
    {
        _migraciones = _perfiles.Catalogo()?.Migraciones() ?? [];
        _efFaltante = HerramientasLocales.VersionDeEfFaltante(RutasDeTrabajo.AlgoritmoCore);
        _todosLosDominios = Dominios.GetAll();

        // Arranca en el último dominio usado, que es el mismo que el menú contextual destaca.
        var ultimo = Dominios.GetUltimoDominio();
        ElegirDominio(!string.IsNullOrWhiteSpace(ultimo) && _todosLosDominios.Contains(ultimo)
            ? ultimo
            : _todosLosDominios.FirstOrDefault() ?? string.Empty);
        _perfiles.Cambio += AlCambiarElPerfil;
        Tarea.Cambio += AlCambiarLaTarea;
        Tarea.Terminada += AlTerminarLaTarea;
    }

    private void AlCambiarElPerfil(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void AlCambiarLaTarea(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void ElegirDominio(string dominio)
    {
        _dominio = dominio;
        _contexto = ContextosDelDominio.FirstOrDefault()?.Contexto ?? string.Empty;
    }

    private void CambiarDominio(ChangeEventArgs e) => ElegirDominio(e.Value?.ToString() ?? string.Empty);

    private void CambiarContexto(ChangeEventArgs e) => _contexto = e.Value?.ToString() ?? string.Empty;

    // El nombre se arma al copiar ([Dominio].MIG<fecha-hora>): así cada add lleva la hora del momento.
    private Task CopiarAdd() =>
        Copiar(cadena => GeneradorDeComandos.AddMigration(ContextoElegido, GeneradorDeComandos.NombreDeMigracionSugerido(_dominio), cadena));

    private Task CopiarRemove() => Copiar(cadena => GeneradorDeComandos.RemoveMigration(ContextoElegido, cadena));

    private Task CopiarUpdate() => Copiar(cadena => GeneradorDeComandos.UpdateDatabase(ContextoElegido, cadena));

    private async Task Copiar(Func<string, string> armar)
    {
        var cadena = _perfiles.CadenaParaMigraciones();
        if (cadena is null)
        {
            Informar(GeneradorDeComandos.SinPerfilActivo, "estado-error");
        }
        else
        {
            _ultimoComando = armar(cadena);
            try
            {
                await JS.InvokeVoidAsync("navigator.clipboard.writeText", _ultimoComando);
                Informar("Comando copiado al portapapeles.", "estado-exito");
            }
            catch (Exception)
            {
                Informar("No se pudo copiar: el comando quedó abajo para copiarlo a mano.", "estado-advertencia");
            }

            // Registrar el uso cambia cuál es el dominio destacado, así que el menú se reescribe.
            Dominios.RegistrarUso(_dominio);
            SincronizarMenu();
        }
    }

    // --- Base de datos del perfil (db 31 y db 30) ------------------------------------------------------

    private void Pedir(AccionDeBase accion)
    {
        if (PerfilesService.TyeEnEjecucion)
        {
            Informar("Detené Tye, APIs, sidecars y UI antes de tocar la base: dev.ps1 lo exige.", "estado-advertencia");
            _confirmando = AccionDeBase.Ninguna;
        }
        else
        {
            _confirmando = accion;
        }
    }

    private void Cancelar()
    {
        _confirmando = AccionDeBase.Ninguna;
        _desdeDominio = null;
    }

    private void Retomar(string dominio)
    {
        Pedir(AccionDeBase.Retomar);
        _desdeDominio = _confirmando == AccionDeBase.Retomar ? dominio : null;
    }

    private void Confirmar()
    {
        var accion = _confirmando;
        _confirmando = AccionDeBase.Ninguna;
        switch (accion)
        {
            case AccionDeBase.Dominio:
                // db 31 por dominio además reaprovisiona las identidades scc_*, cosa que database update suelto no hace.
                Iniciar(TareaDePerfiles.AccionActualizar, AccionesDePerfil.ArgumentosDeActualizar(SoloCodigo, null),
                    TareaDePerfiles.PasosDeMigracion(_migraciones, SoloCodigo, null), $"Migraciones de {NombreDe(SoloCodigo)} aplicadas.");
                break;
            case AccionDeBase.Todos:
                Iniciar(TareaDePerfiles.AccionActualizar, AccionesDePerfil.ArgumentosDeActualizar(null, null),
                    TareaDePerfiles.PasosDeMigracion(_migraciones, null, null), "Base actualizada.");
                break;
            case AccionDeBase.Retomar when _desdeDominio is { } desde:
                // El avance sigue desde donde quedó: el total es el de la corrida completa y los pasos anteriores al
                // dominio que falló ya cuentan como hechos.
                var total = TareaDePerfiles.PasosDeMigracion(_migraciones, null, null);
                var restantes = TareaDePerfiles.PasosDeMigracion(_migraciones, null, desde);
                Iniciar(TareaDePerfiles.AccionActualizar, AccionesDePerfil.ArgumentosDeActualizar(null, desde),
                    total, "Base actualizada.", total is { } t && restantes is { } r ? t - r : 0);
                break;
        }
        _desdeDominio = null;
    }

    /// <summary>Lanza la acción desacoplada: sigue aunque DevTools se cierre.</summary>
    private void Iniciar(string accion, IReadOnlyList<string> argumentos, int? pasos, string exito, int previos = 0)
    {
        var perfil = Perfil?.Nombre ?? string.Empty;
        if (Tarea.Iniciar(accion, perfil, argumentos, pasos, previos))
        {
            _verificacion = string.Empty;
            _alTerminar = (exito, perfil);
        }
        else
        {
            Informar("Ya hay una tarea de dev.ps1 corriendo: esperá a que termine.", "estado-advertencia");
        }
    }

    /// <summary>Si la tarea se lanzó desde esta pantalla: informa y verifica el perfil (30 y 31 dejan las identidades scc_* en él).</summary>
    private void AlTerminarLaTarea(object? sender, int codigo) => _ = InvokeAsync(async () =>
    {
        // Si la corrida se cortó (falló, se pausó o se frenó), "Desde" vuelve a proponer donde quedó; si no, conserva
        // lo que se eligió.
        if (codigo != 0)
        {
            _desdeElegido = null;
        }
        if (_alTerminar is not { } fin)
        {
            return;
        }
        _alTerminar = null;
        _perfiles.NotificarCambio();
        if (codigo != 0)
        {
            Informar(Tarea.Pausada ? $"Migración pausada antes de {Tarea.DominioQueFallo}: reanudala con el botón de play."
                : Tarea.Frenada ? "Migración frenada: reanudala desde el dominio donde se cortó."
                : $"Falló la migración: {Tarea.Error?.Resumen ?? "revisá la salida"}",
                Tarea.Detenida ? "estado-advertencia" : "estado-error");
            StateHasChanged();
            return;
        }
        Informar($"{fin.Exito} Verificando el perfil...", "estado-neutro");
        StateHasChanged();
        if (fin.Perfil.Length > 0)
        {
            var resultado = await _perfiles.Acciones.VerificarAsync(fin.Perfil, null);
            var verificacion = AccionesDePerfil.InterpretarVerificacion(resultado.StdOut);
            var fallidas = verificacion.Count(v => !v.Aprobada);
            _verificacion = $"{Environment.NewLine}{Environment.NewLine}--- Verificación de {fin.Perfil} ---{Environment.NewLine}{resultado.StdOut}";
            Informar(fallidas == 0 && resultado.ExitCode == 0
                    ? $"{fin.Exito} {verificacion.Count} conexiones verificadas."
                    : $"{fin.Exito} Pero {fallidas} de {verificacion.Count} conexiones fallaron: revisá Perfiles.",
                fallidas == 0 && resultado.ExitCode == 0 ? "estado-exito" : "estado-error");
        }
        StateHasChanged();
    });

    /// <summary>Versión de dotnet-ef que pide el manifiesto de AlgoritmoCore y no está restaurada; null si está.</summary>
    private string? _efFaltante;

    private bool _restaurandoHerramientas;

    private async Task RestaurarHerramientas()
    {
        _restaurandoHerramientas = true;
        Informar("Corriendo dotnet tool restore en AlgoritmoCore...", "estado-neutro");
        var resultado = await Task.Run(() => HerramientasLocales.RestaurarAsync(RutasDeTrabajo.AlgoritmoCore));
        _restaurandoHerramientas = false;
        _efFaltante = HerramientasLocales.VersionDeEfFaltante(RutasDeTrabajo.AlgoritmoCore);
        if (resultado.ExitCode == 0 && _efFaltante is null)
        {
            Informar("Herramientas restauradas: los comandos de ef.ps1 ya se pueden usar.", "estado-exito");
        }
        else
        {
            // Lo que dijo dotnet, en una línea: suele ser un feed de NuGet inaccesible.
            var detalle = (resultado.StdErr + resultado.StdOut).Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);
            Informar($"dotnet tool restore no terminó bien{(detalle is null ? string.Empty : $": {detalle}")}", "estado-error");
        }
    }

    private void SincronizarMenu() => MenuContextualComandos.Sincronizar(Dominios.GetAll(), Dominios.GetRecientes());

    private void Informar(string texto, string clase) => Barra.Informar(texto, clase);

    public void Dispose()
    {
        _perfiles.Cambio -= AlCambiarElPerfil;
        Tarea.Cambio -= AlCambiarLaTarea;
        Tarea.Terminada -= AlTerminarLaTarea;
        Barra.Limpiar();
    }
}
