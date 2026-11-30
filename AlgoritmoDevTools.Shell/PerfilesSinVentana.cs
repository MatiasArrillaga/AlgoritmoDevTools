using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.Tools.Perfiles.Dialogs;
using AlgoritmoDevTools.Tools.Perfiles.Services;

namespace AlgoritmoDevTools.Shell;

/// <summary>
/// Cambia el perfil de desarrollo desde el menú del explorador o el widget, sin abrir la ventana del Shell.
/// Cambiar de perfil no toca la base: sólo selecciona el destino, así que no se pide confirmación.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
internal static class PerfilesSinVentana
{
    private const string TITULO = "Perfiles de desarrollo";

    public static void Usar(string perfil)
    {
        if (!PerfilesService.Shared.Disponible)
        {
            Avisar(PerfilesService.Shared.Resumen(), MessageBoxIcon.Warning);
        }
        else
        {
            var resultado = PerfilesService.Shared.Acciones.UsarAsync(perfil, null).GetAwaiter().GetResult();
            Avisar(
                resultado.ExitCode == 0
                    ? $"{PerfilesService.Shared.Resumen()}\n\nReiniciá Tye, sidecars y UI si estaban corriendo: toman el perfil al arrancar."
                    : $"No se pudo seleccionar el perfil '{perfil}':\n\n{Ultimas(resultado.StdErr, resultado.StdOut)}",
                resultado.ExitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Error);
            MenuContextualPerfiles.Sincronizar(PerfilesService.Shared.Perfiles());
        }
    }

    public static void Elegir()
    {
        using var dialogo = new ElegirPerfilDialog(PerfilesService.Shared.Perfiles());
        if (dialogo.ShowDialog() == DialogResult.OK && dialogo.Perfil is { } perfil)
        {
            Usar(perfil.Nombre);
        }
    }

    /// <summary>Verbos del Secrets Manager retirado: un menú viejo del explorador no debe ejecutar user-secrets clear.</summary>
    public static void AvisarObsoleto() =>
        Avisar("Este ítem del menú quedó de una versión anterior: los user-secrets ya no se usan.\n\n" +
               "Elegí el perfil desde Perfiles de desarrollo y volvé a generar el menú contextual en Configuraciones.",
            MessageBoxIcon.Information);

    private static string Ultimas(string errores, string salida)
    {
        var texto = string.IsNullOrWhiteSpace(errores) ? salida : errores;
        return string.Join('\n', texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(8));
    }

    private static void Avisar(string mensaje, MessageBoxIcon icono) =>
        MessageBox.Show(mensaje, TITULO, MessageBoxButtons.OK, icono);
}
