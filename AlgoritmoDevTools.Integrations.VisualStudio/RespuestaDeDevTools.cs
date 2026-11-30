namespace AlgoritmoDevTools.Integrations.VisualStudio;

/// <summary>
/// Lo que DevTools contesta por la salida estándar a un verbo de migración: <c>OK</c> o <c>ERROR</c> en la primera
/// línea, y el comando o el mensaje en el resto.
/// </summary>
internal sealed record RespuestaDeDevTools(bool Ok, string Texto)
{
    /// <summary>Null si la salida no sigue el formato: un DevTools anterior que no responde por la salida estándar.</summary>
    public static RespuestaDeDevTools? Interpretar(string? salida)
    {
        if (string.IsNullOrEmpty(salida)) return null;

        var fin = salida.IndexOf('\n');
        var estado = (fin < 0 ? salida : salida[..fin]).TrimEnd('\r');
        var texto = fin < 0 ? string.Empty : salida[(fin + 1)..];

        return estado switch
        {
            "OK" when texto.Trim().Length > 0 => new RespuestaDeDevTools(true, texto.Trim()),
            "ERROR" => new RespuestaDeDevTools(false, texto.Trim().Length > 0 ? texto.Trim() : "DevTools no pudo armar el comando."),
            _ => null
        };
    }
}
