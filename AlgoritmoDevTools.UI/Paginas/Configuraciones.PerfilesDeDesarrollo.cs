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

    private async Task CrearCarpetasLocales()
    {
        await Task.Run(MantenimientoDelEntornoLocal.CrearCarpetasFaltantes);
        await RevisarEntornoLocal();
    }
}
