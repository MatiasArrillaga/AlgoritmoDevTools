namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Carpeta de prueba que se borra al terminar, para armar perfiles y sesiones de mentira.</summary>
internal sealed class CarpetaTemporal : IDisposable
{
    public string Ruta { get; } = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devtools-test-" + Guid.NewGuid().ToString("N"))).FullName;

    public string Escribir(string relativa, string contenido)
    {
        var ruta = Path.Combine(Ruta, relativa);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, contenido);
        return ruta;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Ruta, recursive: true);
        }
        catch (IOException)
        {
            // Un lock que el sistema todavía no soltó: es una carpeta temporal y se limpia sola.
        }
    }
}
