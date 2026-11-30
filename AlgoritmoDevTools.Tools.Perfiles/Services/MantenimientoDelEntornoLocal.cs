using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

using AlgoritmoDevTools.Core.Infrastructure;
using Microsoft.Win32;

namespace AlgoritmoDevTools.Tools.Perfiles.Services;

/// <summary>Cómo terminó un comando que pidió permisos de administrador.</summary>
public enum ResultadoElevado
{
    Hecho,

    /// <summary>El usuario dijo que no en el cartel de Windows. No es un error.</summary>
    Cancelado,

    Fallo
}

/// <summary>Estado de una carpeta de repositorio local de archivos de AlgoritmoCore.</summary>
/// <param name="CuentasSqlConLectura">Cuentas de servicio de SQL Server locales que pueden leer la carpeta.</param>
/// <param name="CuentasSqlSinLectura">Cuentas de servicio de SQL Server locales que no pueden: la importación ETL falla.</param>
public sealed record EstadoDeCarpeta(
    string Ruta,
    bool Existe,
    IReadOnlyList<string> CuentasSqlConLectura,
    IReadOnlyList<string> CuentasSqlSinLectura);

/// <summary>
/// Tareas sueltas del entorno local que acompañan al modelo de perfiles: retirar los user-secrets que quedaron
/// del modelo anterior y revisar las carpetas locales de documentos y ETL.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class MantenimientoDelEntornoLocal
{
    private const string ProyectoConUserSecrets = "Algoritmo.Microservices.Shared.API";

    /// <summary>Carpetas que configuran los appsettings.Development.json para trabajar sin Azure.</summary>
    public static IReadOnlyList<string> CarpetasLocales =>
    [
        Path.Combine(RutasDeTrabajo.AlgoritmoCore, ".local", "FileRepositories", "ETL", "Data"),
        Path.Combine(RutasDeTrabajo.AlgoritmoCore, ".local", "FileRepositories", "ETL", "Errors"),
        Path.Combine(RutasDeTrabajo.AlgoritmoCore, ".local", "FileRepositories", "UserDocuments")
    ];

    /// <summary>Claves que quedan en los user-secrets del proyecto compartido (sólo nombres, nunca valores).</summary>
    public static IReadOnlyList<string> ClavesDeUserSecrets()
    {
        var resultado = ProcessRunner.RunProcess(
            "dotnet",
            ["user-secrets", "list", "--project", ProyectoConUserSecrets],
            RutasDeTrabajo.AlgoritmoCore);
        return resultado.ExitCode != 0
            ? []
            : resultado.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(linea => linea.Contains(" = "))
                .Select(linea => linea[..linea.IndexOf(" = ", StringComparison.Ordinal)].Trim())
                .ToList();
    }

    /// <summary>Borra todos los user-secrets del proyecto compartido. Devuelve null si salió bien, o el error.</summary>
    public static string? RetirarUserSecrets()
    {
        var resultado = ProcessRunner.RunProcess(
            "dotnet",
            ["user-secrets", "clear", "--project", ProyectoConUserSecrets],
            RutasDeTrabajo.AlgoritmoCore);
        return resultado.ExitCode == 0 ? null : (string.IsNullOrWhiteSpace(resultado.StdErr) ? resultado.StdOut : resultado.StdErr).Trim();
    }

    public static IReadOnlyList<EstadoDeCarpeta> RevisarCarpetas()
    {
        var cuentas = CuentasDeSqlServerLocales();
        return CarpetasLocales.Select(ruta => Revisar(ruta, cuentas)).ToList();
    }

    /// <summary>Crea las carpetas que falten. No toca permisos: darle lectura a SQL Server requiere administrador.</summary>
    public static void CrearCarpetasFaltantes()
    {
        foreach (var carpeta in CarpetasLocales.Where(c => !Directory.Exists(c)))
        {
            Directory.CreateDirectory(carpeta);
        }
    }

    /// <summary>Comando para darle lectura a la cuenta del servicio, para correr en una consola de administrador.</summary>
    public static string ComandoParaDarLectura(string ruta, string cuenta) => $"icacls {ArgumentosParaDarLectura(ruta, cuenta)}";

    /// <summary>
    /// Corre <see cref="ComandoParaDarLectura"/> pidiendo permisos de administrador. Llama a icacls directo y no a
    /// través de PowerShell: así las comillas de la ruta y de la cuenta (<c>NT SERVICE\MSSQLSERVER</c>) llegan tal cual.
    /// </summary>
    public static ResultadoElevado DarLectura(string ruta, string cuenta)
    {
        var inicio = new ProcessStartInfo
        {
            FileName = "icacls",
            Arguments = ArgumentosParaDarLectura(ruta, cuenta),
            // La elevación la pide el shell de Windows: necesita UseShellExecute, y por eso no hay salida que leer.
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            using var proceso = Process.Start(inicio);
            if (proceso is null) return ResultadoElevado.Fallo;
            proceso.WaitForExit();
            return proceso.ExitCode == 0 ? ResultadoElevado.Hecho : ResultadoElevado.Fallo;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // 1223: el usuario canceló el cartel de Windows.
            return ResultadoElevado.Cancelado;
        }
        catch (Exception)
        {
            return ResultadoElevado.Fallo;
        }
    }

    // Sin la barra final: «"C:\x\"» haría que la comilla de cierre llegue escapada a icacls.
    private static string ArgumentosParaDarLectura(string ruta, string cuenta) => $"\"{ruta.TrimEnd('\\')}\" /grant \"{cuenta}:(OI)(CI)RX\"";

    /// <summary>
    /// Cuentas virtuales de las instancias locales (<c>NT SERVICE\MSSQLSERVER</c>, <c>NT SERVICE\MSSQL$NOMBRE</c>).
    /// Si SQL corre en Docker no hay ninguna, y el permiso de la carpeta no aplica.
    /// </summary>
    public static IReadOnlyList<string> CuentasDeSqlServerLocales()
    {
        using var servicios = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        return servicios?.GetSubKeyNames()
            .Where(n => n.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase) || n.StartsWith("MSSQL$", StringComparison.OrdinalIgnoreCase))
            .Select(n => $@"NT SERVICE\{n}")
            .ToList() ?? [];
    }

    private static EstadoDeCarpeta Revisar(string ruta, IReadOnlyList<string> cuentas)
    {
        if (!Directory.Exists(ruta))
        {
            return new EstadoDeCarpeta(ruta, false, [], cuentas);
        }
        var conLectura = cuentas.Where(cuenta => PuedeLeer(ruta, cuenta)).ToList();
        return new EstadoDeCarpeta(ruta, true, conLectura, cuentas.Except(conLectura).ToList());
    }

    // Lectura concedida a la cuenta del servicio o a un grupo amplio que la incluye (Users, Authenticated Users, Everyone).
    private static bool PuedeLeer(string ruta, string cuenta)
    {
        var aceptadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            cuenta,
            Traducir(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null)),
            Traducir(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null)),
            Traducir(new SecurityIdentifier(WellKnownSidType.WorldSid, null))
        };
        try
        {
            var reglas = new DirectoryInfo(ruta).GetAccessControl().GetAccessRules(true, true, typeof(NTAccount));
            return reglas.OfType<FileSystemAccessRule>().Any(regla =>
                regla.AccessControlType == AccessControlType.Allow
                && regla.FileSystemRights.HasFlag(FileSystemRights.ReadAndExecute)
                && aceptadas.Contains(regla.IdentityReference.Value));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or IdentityNotMappedException)
        {
            return false;
        }
    }

    private static string Traducir(SecurityIdentifier sid) => sid.Translate(typeof(NTAccount)).Value;
}
