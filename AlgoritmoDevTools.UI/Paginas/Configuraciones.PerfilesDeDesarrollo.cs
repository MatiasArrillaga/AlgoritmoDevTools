using AlgoritmoDevTools.Tools.Perfiles.Services;

namespace AlgoritmoDevTools.UI.Paginas;

/// <summary>Sección "Perfiles de desarrollo" de Configuraciones: user-secrets heredados y carpetas locales de archivos.</summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public partial class Configuraciones
{
    private IReadOnlyList<string>? _clavesDeUserSecrets;
    private IReadOnlyList<EstadoDeCarpeta> _carpetasLocales = [];
    private IReadOnlyList<string> _cuentasSql = [];
    private bool _confirmandoRetiro;
    private bool _revisandoEntornoLocal;
    private bool _dandoLectura;

    private async Task RevisarEntornoLocal()
    {
        _revisandoEntornoLocal = true;
        StateHasChanged();
        try
        {
            _clavesDeUserSecrets = await Task.Run(MantenimientoDelEntornoLocal.ClavesDeUserSecrets);
            _cuentasSql = await Task.Run(MantenimientoDelEntornoLocal.CuentasDeSqlServerLocales);
            _carpetasLocales = await Task.Run(MantenimientoDelEntornoLocal.RevisarCarpetas);
        }
        finally
        {
            _revisandoEntornoLocal = false;
        }
    }

    private async Task RetirarUserSecrets()
    {
        _confirmandoRetiro = false;
        var error = await Task.Run(MantenimientoDelEntornoLocal.RetirarUserSecrets);
        Barra.Informar(error is null ? "User-secrets retirados." : $"No se pudieron retirar: {error}", error is null ? "estado-exito" : "estado-error");
        await RevisarEntornoLocal();
    }

    /// <summary>Da lectura sobre la carpeta a la cuenta de SQL Server (pide elevación) y vuelve a revisar.</summary>
    private async Task DarLectura(string ruta, string cuenta)
    {
        _dandoLectura = true;
        Barra.Informar("Pidiendo permisos de administrador...", "estado-neutro");
        StateHasChanged();
        try
        {
            var resultado = await Task.Run(() => MantenimientoDelEntornoLocal.DarLectura(ruta, cuenta));
            Barra.Informar(resultado switch
            {
                ResultadoElevado.Hecho => $"{cuenta} ya puede leer {ruta}.",
                ResultadoElevado.Cancelado => "Se canceló el permiso, no se tocó nada.",
                _ => "icacls no pudo dar el permiso. Probá el comando a mano en una consola de administrador."
            }, resultado == ResultadoElevado.Hecho ? "estado-exito" : "estado-advertencia");
        }
        finally
        {
            _dandoLectura = false;
        }
        await RevisarEntornoLocal();
    }

    private async Task CrearCarpetasLocales()
    {
        await Task.Run(MantenimientoDelEntornoLocal.CrearCarpetasFaltantes);
        await RevisarEntornoLocal();
    }
}
