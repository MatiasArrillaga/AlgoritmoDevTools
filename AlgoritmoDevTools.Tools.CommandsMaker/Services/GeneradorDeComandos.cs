using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Tools.CommandsMaker.Services;

/// <summary>
/// Arma los comandos de migración con la CLI nativa de EF a través de <c>./ef.ps1</c>, para pegarlos en la
/// Package Manager Console o en cualquier PowerShell parado en la raíz de AlgoritmoCore.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class GeneradorDeComandos
{
    public const string SinPerfilActivo =
        "No hay perfil activo con conexión Administration: elegí o creá uno en Perfiles.";

    public static string AddMigration(string dominio, string nombreDeMigracion) =>
        AddMigration(ContextoBase(dominio), nombreDeMigracion, CadenaDelPerfilActivo());

    public static string RemoveMigration(string dominio) => RemoveMigration(ContextoBase(dominio), CadenaDelPerfilActivo());

    public static string UpdateDatabase(string dominio) => UpdateDatabase(ContextoBase(dominio), CadenaDelPerfilActivo());

    public static string AddMigration(ContextoDeMigracion contexto, string nombreDeMigracion, string cadena) =>
        $"./ef.ps1 migrations add {Literal(nombreDeMigracion)} {Comunes(contexto)} '--' --Connection {Literal(cadena)}";

    // Sin --force: el remove oficial no revierte una migración ya aplicada en la base.
    public static string RemoveMigration(ContextoDeMigracion contexto, string cadena) =>
        $"./ef.ps1 migrations remove {Comunes(contexto)} '--' --Connection {Literal(cadena)}";

    // La cadena va dos veces: --connection la usa EF para abrir la base y --Connection, después del
    // separador, la lee la fábrica del contexto. El separador va entre comillas o PowerShell se lo come.
    public static string UpdateDatabase(ContextoDeMigracion contexto, string cadena) =>
        $"./ef.ps1 database update {Comunes(contexto)} --connection {Literal(cadena)} '--' --Connection {Literal(cadena)}";

    /// <summary>
    /// Nombre sugerido para una migración nueva: <c>[Dominio].MIG20261001-143052</c>. La marca temporal evita
    /// choques y deja la carpeta ordenada por creación.
    /// </summary>
    public static string NombreDeMigracionSugerido(string dominio, bool conPrefijoDeDominio = true)
    {
        var prefijo = conPrefijoDeDominio && !string.IsNullOrWhiteSpace(dominio) ? $"[{dominio}]." : string.Empty;
        return prefijo + "MIG" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
    }

    /// <summary>Contexto principal del dominio según el catálogo; si el checkout no lo tiene, el nombre por convención.</summary>
    public static ContextoDeMigracion ContextoBase(string dominio) =>
        PerfilesService.Shared.Catalogo()?.Migraciones()
            .FirstOrDefault(m => m.Dominio.Equals(dominio, StringComparison.OrdinalIgnoreCase))
        ?? new ContextoDeMigracion(dominio, dominio, $"{dominio}DbContext",
            $"./Microservicios/{dominio}/Algoritmo.{dominio}.Infrastructure", false, 0);

    /// <summary>Cadena Administration del perfil activo con MARS. Tira si no hay perfil utilizable.</summary>
    public static string CadenaDelPerfilActivo() =>
        PerfilesService.Shared.CadenaParaMigraciones() ?? throw new InvalidOperationException(SinPerfilActivo);

    private static string Comunes(ContextoDeMigracion contexto) =>
        $"--context {contexto.Contexto} --project {Literal(contexto.ProyectoInfraestructura)} " +
        $"--startup-project {Literal(contexto.ProyectoInfraestructura)}";

    // Comillas simples de PowerShell: nada se interpola y la única secuencia especial es '' para una comilla.
    private static string Literal(string valor) => $"'{valor.Replace("'", "''")}'";
}
