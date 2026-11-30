namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>Grupos y escenarios de <c>Dev/services.env</c>, para ofrecerlos como selecciones listas en el Selector de Tye.</summary>
public static class LectorDeServiciosDev
{
    private const string PrefijoEscenario = "SOFTCEREALCORE_DEV_SCENARIO_";
    private const string PrefijoGrupo = "SOFTCEREALCORE_DEV_GROUP_";

    public static IReadOnlyList<(string Nombre, string Servicios)> Escenarios(string rutaServiciosEnv) =>
        ConPrefijo(rutaServiciosEnv, PrefijoEscenario);

    public static IReadOnlyList<(string Nombre, string Servicios)> Grupos(string rutaServiciosEnv) =>
        ConPrefijo(rutaServiciosEnv, PrefijoGrupo);

    /// <summary>
    /// Expande una selección guardada (<c>SOFTCEREALCORE_TYE_SERVICES</c>) a servicios, con las mismas reglas que
    /// <c>Utils/Tye/service_selection.py</c>: alias, grupos y escenarios recursivos; <c>frontend</c> no suma nada.
    /// Devuelve null para <c>all</c>. Lo desconocido se ignora: la validación de verdad la hace dev.ps1 al guardar.
    /// </summary>
    public static IReadOnlySet<string>? Expandir(string rutaServiciosEnv, string valor, IEnumerable<ServicioDelCatalogo> servicios)
    {
        var tokens = Normalizar(valor).ToList();
        if (tokens.Count == 0 || tokens.Contains("all"))
        {
            return null;
        }
        var conocidos = servicios
            .SelectMany(s => new[] { (Nombre: s.Id, s.Id), (Nombre: s.AppId, s.Id) })
            .DistinctBy(par => par.Nombre)
            .ToDictionary(par => par.Nombre, par => par.Id, StringComparer.OrdinalIgnoreCase);
        var definiciones = LectorDeEntorno.Leer(rutaServiciosEnv);
        var efectivos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pendientes = new Stack<(string Token, int Profundidad)>(tokens.Select(t => (t, 0)));
        while (pendientes.Count > 0)
        {
            var (token, profundidad) = pendientes.Pop();
            if (conocidos.TryGetValue(token, out var id))
            {
                efectivos.Add(id);
            }
            else if (profundidad < 10 && Definicion(definiciones, token) is { } hijos)
            {
                foreach (var hijo in Normalizar(hijos))
                {
                    pendientes.Push((hijo, profundidad + 1));
                }
            }
        }
        return efectivos;
    }

    private static string? Definicion(IReadOnlyDictionary<string, string> definiciones, string token)
    {
        var sufijo = token.ToUpperInvariant().Replace('-', '_');
        return new[] { "ALIAS", "GROUP", "SCENARIO" }
            .Select(prefijo => definiciones.GetValueOrDefault($"SOFTCEREALCORE_DEV_{prefijo}_{sufijo}"))
            .FirstOrDefault(valor => !string.IsNullOrWhiteSpace(valor));
    }

    private static IEnumerable<string> Normalizar(string valor) =>
        valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant().Replace('_', '-'));

    // El nombre que acepta dev.ps1 es la clave sin prefijo, en minúsculas y con guiones.
    private static IReadOnlyList<(string Nombre, string Servicios)> ConPrefijo(string ruta, string prefijo) =>
        LectorDeEntorno.Leer(ruta)
            .Where(par => par.Key.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
            .Select(par => (par.Key[prefijo.Length..].ToLowerInvariant().Replace('_', '-'), par.Value))
            .OrderBy(par => par.Item1, StringComparer.Ordinal)
            .ToList();
}
