namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>Un perfil de <c>Dev/Config/profiles</c>, sin credenciales: sólo el destino y su estado.</summary>
/// <param name="Aprovisionado">El perfil ya tiene identidades por dominio (pasó por <c>db adopt</c>, 30 o 31).</param>
public sealed record PerfilDeDesarrollo(
    string Nombre,
    bool Activo,
    string? Servidor,
    string? Catalogo,
    EstadoDelPerfil Estado,
    bool Aprovisionado,
    bool IntegradaAdministration);

public enum EstadoDelPerfil
{
    Configurado,
    Incompleto,
    Invalido
}

public sealed record DominioDelCatalogo(
    string Nombre,
    string Codigo,
    string EsquemaSql,
    bool Opcional,
    IReadOnlyList<string> Contextos);

/// <param name="ProyectoInfraestructura">Carpeta del proyecto relativa a la raíz, con el formato que espera <c>ef.ps1</c>.</param>
public sealed record ContextoDeMigracion(
    string Dominio,
    string Codigo,
    string Contexto,
    string ProyectoInfraestructura,
    bool Manual,
    int Orden);

public sealed record ServicioDelCatalogo(string Id, string AppId, string? Dominio, string Tipo, bool PorDefecto);

public sealed record ResultadoDeVerificacion(
    string Identidad,
    bool Aprobada,
    string? Catalogo,
    string? Usuario,
    string? Servidor,
    string? Detalle);

/// <param name="Carpeta">Carpeta de la sesión dentro de <c>.tye-auth</c> (<c>run-*</c> o <c>add-*</c>).</param>
/// <param name="Padre">Para una sesión aditiva, la sesión principal a la que se sumó.</param>
public sealed record SesionDeTye(string Perfil, string Carpeta, bool Activa, bool Aditiva, string? Padre);

/// <summary>Datos del alta guiada de un perfil. La contraseña sólo viaja al script por la entrada estándar.</summary>
/// <param name="Seleccionar">Si queda en uso al crearlo. Restaurar un backup lo crea sin cambiar el perfil en uso.</param>
public sealed record AltaDePerfil(
    string Nombre,
    string Servidor,
    string Catalogo,
    bool Integrada,
    string? Usuario,
    string? Contrasena,
    bool ConfiarEnCertificado,
    bool Seleccionar = true)
{
    /// <summary>
    /// El servidor como lo guarda el perfil: sin espacios alrededor de la coma del puerto (<c>localhost, 1433</c> pasa a
    /// <c>localhost,1433</c>). Con el espacio, SqlConnectionStringBuilder escribe <c>Data Source="localhost, 1433"</c>
    /// entre comillas y el componente <c>state.sqlserver</c> de Dapr (driver de Go) lee el puerto como <c> 1433"</c>:
    /// los sidecars mueren al iniciar (<c>invalid tcp port</c>) y Tye los reinicia sin parar.
    /// </summary>
    public static string NormalizarServidor(string servidor) =>
        System.Text.RegularExpressions.Regex.Replace(servidor.Trim(), @"\s*,\s*", ",");
}
