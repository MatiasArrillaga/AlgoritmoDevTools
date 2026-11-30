using AlgoritmoDevTools.Core.Infrastructure;
using AlgoritmoDevTools.Core.UI;
using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using Microsoft.Win32;

namespace AlgoritmoDevTools.Tools.Perfiles.Services;

/// <summary>
/// Grupo "Perfiles" dentro del menú <see cref="MenuContextualDevTools"/>: un ítem por perfil configurado y
/// "Elegir perfil...". El menú es estático, así que se reescribe cada vez que cambia la lista de perfiles.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class MenuContextualPerfiles
{
    public const string VerboUsar = "--perfil-usar";
    public const string VerboElegir = "--perfil-elegir";

    /// <summary>Verbos del Secrets Manager retirado. Siguen reconocidos para avisar en lugar de fallar.</summary>
    public static readonly string[] VerbosObsoletos = ["--secretos-restaurar", "--secretos-aplicar", "--secretos-elegir"];

    private const string TEXTO_DEL_GRUPO = "Perfiles de desarrollo";
    private const string CLAVE_DEL_GRUPO = "10Perfiles";
    private const string NOMBRE_DEL_ICONO = "Perfiles.ico";

    // Grupos que reemplaza: el del Secrets Manager y la primera versión del menú, con raíz propia.
    private const string CLAVE_DEL_GRUPO_VIEJO = "10Secrets";
    private const string RUTA_LEGACY = @"Software\Classes\Directory\Background\shell\AlgoritmoSoftCerealCore";

    private static string RutaDelGrupo => MenuContextualDevTools.RutaDelGrupo(CLAVE_DEL_GRUPO);

    public static bool EstaInstalado() => MenuContextualDevTools.GrupoInstalado(CLAVE_DEL_GRUPO);

    /// <summary>Reescribe el grupo desde cero. Devuelve null si salió bien, o el mensaje de error.</summary>
    public static string? TryInstalar(IReadOnlyList<PerfilDeDesarrollo> perfiles)
    {
        try
        {
            BorrarGruposViejos();
            MenuContextualDevTools.BorrarGrupo(CLAVE_DEL_GRUPO);

            var error = MenuContextualDevTools.AsegurarRaiz()
                ?? MenuContextualDevTools.CrearSubmenu(RutaDelGrupo, TEXTO_DEL_GRUPO, IconoDeLaTool());
            if (error is null)
            {
                // El tope de 16 ítems es de todo el árbol: se reserva uno para "Elegir perfil...".
                var configurados = perfiles.Where(p => p.Estado == EstadoDelPerfil.Configurado).ToList();
                var lugares = Math.Max(0, MenuContextualDevTools.ItemsDisponibles() - 1);
                for (var i = 0; i < Math.Min(configurados.Count, lugares); i++)
                {
                    EscribirItem($"10Perfil{i:D2}", TextoDePerfil(configurados[i]), $"{VerboUsar} {configurados[i].Nombre}");
                }
                EscribirItem("90Elegir", "Elegir perfil...", VerboElegir, separadorAntes: configurados.Count > 0);
                ShellIntegration.AvisarAlExplorador();
            }
            return error;
        }
        catch (UnauthorizedAccessException)
        {
            return "el registro no permitió la escritura (revisar políticas del equipo).";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public static string? TryDesinstalar()
    {
        try
        {
            BorrarGruposViejos();
            MenuContextualDevTools.BorrarGrupo(CLAVE_DEL_GRUPO);
            MenuContextualDevTools.BorrarRaizSiQuedoVacia();
            ShellIntegration.AvisarAlExplorador();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Vuelve a escribir el grupo sólo si ya estaba instalado.</summary>
    public static void Sincronizar(IReadOnlyList<PerfilDeDesarrollo> perfiles)
    {
        if (EstaInstalado())
        {
            TryInstalar(perfiles);
        }
    }

    /// <summary>
    /// Retira el grupo del Secrets Manager si quedó de una versión anterior: sus ítems ejecutaban
    /// <c>dotnet user-secrets clear</c>. Se llama al arrancar, así no depende de abrir Configuraciones.
    /// </summary>
    public static void BorrarGruposViejos()
    {
        Registry.CurrentUser.DeleteSubKeyTree(RUTA_LEGACY, throwOnMissingSubKey: false);
        MenuContextualDevTools.BorrarGrupo(CLAVE_DEL_GRUPO_VIEJO);
    }

    /// <summary>Si quedó instalado el grupo del Secrets Manager, lo reemplaza por el de perfiles.</summary>
    public static void MigrarGrupoViejo()
    {
        if (MenuContextualDevTools.GrupoInstalado(CLAVE_DEL_GRUPO_VIEJO))
        {
            TryInstalar(PerfilesService.Shared.Perfiles());
        }
    }

    public static string TextoDePerfil(PerfilDeDesarrollo perfil) => $"{perfil.Nombre} - {perfil.Servidor} - {perfil.Catalogo}";

    private static void EscribirItem(string clave, string texto, string argumentos, bool separadorAntes = false) =>
        MenuContextualDevTools.EscribirItem(RutaDelGrupo, clave, texto, argumentos, separadorAntes);

    private static string? IconoDeLaTool() =>
        IconLoader.ExtraerIcono(typeof(MenuContextualPerfiles).Assembly, "icon.ico", NOMBRE_DEL_ICONO);
}
