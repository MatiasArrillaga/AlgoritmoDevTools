using System.Text.RegularExpressions;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Lee los archivos <c>.env</c> de un perfil con las mismas reglas que <c>Read-DevelopmentEnvironment</c>
/// (<c>Dev/Config/DevelopmentProfile.psm1</c>): <c>CLAVE=valor</c>, comillas envolventes quitadas, el resto ignorado.
/// </summary>
public static partial class LectorDeEntorno
{
    [GeneratedRegex(@"^\s*([A-Za-z_][A-Za-z0-9_.]*)\s*=\s*(.*)$")]
    private static partial Regex Linea();

    [GeneratedRegex(@"^(['""])(.*)\1$")]
    private static partial Regex Comillas();

    public static IReadOnlyDictionary<string, string> Leer(string ruta) =>
        File.Exists(ruta) ? Interpretar(File.ReadAllLines(ruta)) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, string> Interpretar(IEnumerable<string> lineas)
    {
        var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var linea in lineas)
        {
            var coincidencia = Linea().Match(linea.TrimStart('﻿'));
            if (coincidencia.Success)
            {
                var valor = coincidencia.Groups[2].Value.Trim();
                var entreComillas = Comillas().Match(valor);
                valores[coincidencia.Groups[1].Value] = entreComillas.Success ? entreComillas.Groups[2].Value : valor;
            }
        }
        return valores;
    }
}
