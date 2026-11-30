using System.Text.RegularExpressions;

using Microsoft.Data.SqlClient;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Lee el perfil activo y los perfiles de <c>Dev/Config</c> sin tomar locks ni ejecutar procesos.
/// De <c>secrets.env</c> sólo expone servidor y catálogo; la cadena completa la pide únicamente quien arma comandos.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public sealed partial class LectorDePerfiles(string carpetaDevConfig)
{
    public const string ClaveAdministration = "SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING";
    public const string ClaveServiciosTye = "SOFTCEREALCORE_TYE_SERVICES";
    private const string PerfilDeEjemplo = "example";

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$")]
    public static partial Regex NombreValido();

    [GeneratedRegex("^SOFTCEREALCORE_DOMAIN_[A-Z0-9_]+_CONNECTIONSTRING$", RegexOptions.IgnoreCase)]
    private static partial Regex ClaveDeDominio();

    public string CarpetaDePerfiles => Path.Combine(carpetaDevConfig, "profiles");

    public static bool EsNombreValido(string nombre) =>
        NombreValido().IsMatch(nombre) && !nombre.Equals(PerfilDeEjemplo, StringComparison.OrdinalIgnoreCase);

    /// <summary>Nombre del perfil activo (<c>Dev/Config/current</c>), o null si no hay ninguno seleccionado.</summary>
    public string? NombreActivo()
    {
        var current = Path.Combine(carpetaDevConfig, "current");
        if (!File.Exists(current))
        {
            return null;
        }
        var nombre = File.ReadAllText(current).Trim().TrimStart('﻿');
        return nombre.Length == 0 ? null : nombre;
    }

    public PerfilDeDesarrollo? Activo()
    {
        var nombre = NombreActivo();
        return nombre is null ? null : Leer(nombre, activo: true);
    }

    public IReadOnlyList<PerfilDeDesarrollo> Todos()
    {
        if (!Directory.Exists(CarpetaDePerfiles))
        {
            return [];
        }
        var activo = NombreActivo();
        return Directory.EnumerateDirectories(CarpetaDePerfiles)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(EsNombreValido)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(nombre => Leer(nombre, string.Equals(nombre, activo, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>Selección de Tye guardada en el perfil; <c>all</c> cuando falta, igual que el preparador.</summary>
    public string ServiciosTye(string perfil)
    {
        var valor = LectorDeEntorno.Leer(Path.Combine(CarpetaDePerfiles, perfil, "app.env")).GetValueOrDefault(ClaveServiciosTye);
        return string.IsNullOrWhiteSpace(valor) ? "all" : valor;
    }

    /// <summary>
    /// Cadena Administration del perfil con MARS, la misma que los scripts de migración dejan en
    /// <c>SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING</c>. Null si el perfil no la tiene o es inválida.
    /// </summary>
    public string? CadenaParaMigraciones(string perfil)
    {
        var constructor = Administration(perfil);
        if (constructor is null)
        {
            return null;
        }
        constructor.MultipleActiveResultSets = true;
        return constructor.ConnectionString;
    }

    private PerfilDeDesarrollo Leer(string nombre, bool activo)
    {
        var carpeta = Path.Combine(CarpetaDePerfiles, nombre);
        if (!EsNombreValido(nombre) || EsEnlace(carpeta) || EsEnlace(Path.Combine(carpeta, "secrets.env")))
        {
            return new PerfilDeDesarrollo(nombre, activo, null, null, EstadoDelPerfil.Invalido, false, false);
        }
        var secretos = LectorDeEntorno.Leer(Path.Combine(carpeta, "secrets.env"));
        var aprovisionado = secretos.Keys.Any(ClaveDeDominio().IsMatch);
        if (!secretos.TryGetValue(ClaveAdministration, out var cadena) || string.IsNullOrWhiteSpace(cadena))
        {
            return new PerfilDeDesarrollo(nombre, activo, null, null, EstadoDelPerfil.Incompleto, aprovisionado, false);
        }
        var constructor = Interpretar(cadena);
        return constructor is null
            ? new PerfilDeDesarrollo(nombre, activo, null, null, EstadoDelPerfil.Invalido, aprovisionado, false)
            : new PerfilDeDesarrollo(nombre, activo, constructor.DataSource, constructor.InitialCatalog,
                EstadoDelPerfil.Configurado, aprovisionado, constructor.IntegratedSecurity);
    }

    private SqlConnectionStringBuilder? Administration(string perfil)
    {
        if (!EsNombreValido(perfil))
        {
            return null;
        }
        var secretos = LectorDeEntorno.Leer(Path.Combine(CarpetaDePerfiles, perfil, "secrets.env"));
        return secretos.TryGetValue(ClaveAdministration, out var cadena) ? Interpretar(cadena) : null;
    }

    private static SqlConnectionStringBuilder? Interpretar(string cadena)
    {
        try
        {
            var constructor = new SqlConnectionStringBuilder(cadena);
            return string.IsNullOrWhiteSpace(constructor.DataSource) || string.IsNullOrWhiteSpace(constructor.InitialCatalog)
                ? null
                : constructor;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // dev.ps1 rechaza enlaces y junctions en las rutas de perfiles (Assert-DevelopmentPlainPath).
    private static bool EsEnlace(string ruta) =>
        (File.Exists(ruta) || Directory.Exists(ruta)) && File.GetAttributes(ruta).HasFlag(FileAttributes.ReparsePoint);
}
