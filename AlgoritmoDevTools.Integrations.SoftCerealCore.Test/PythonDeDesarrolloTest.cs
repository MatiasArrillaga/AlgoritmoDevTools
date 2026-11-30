using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>El Python que DevTools revisa tiene que ser el mismo que elige Get-AlgPython en dev.ps1.</summary>
public class PythonDeDesarrolloTest
{
    private static readonly string A = Path.Combine("C:", "uno");
    private static readonly string B = Path.Combine("C:", "dos");

    [Fact]
    public void Primero_el_configurado_despues_python_y_python3_en_el_orden_del_path()
    {
        string[] existen = [Path.Combine(A, "python3.exe"), Path.Combine(B, "python.exe"), Path.Combine(A, "python.exe"), @"D:\mio\py.exe"];

        var candidatos = PythonDeDesarrollo.Candidatos(@"D:\mio\py.exe", $"{A}{Path.PathSeparator}{B}", ".exe", existen.Contains).ToList();

        Assert.Equal([@"D:\mio\py.exe", Path.Combine(A, "python.exe"), Path.Combine(B, "python.exe"), Path.Combine(A, "python3.exe")], candidatos);
    }

    [Fact]
    public void Un_configurado_por_nombre_se_busca_en_el_path()
    {
        string[] existen = [Path.Combine(B, "py311.exe"), Path.Combine(A, "python.exe")];

        var candidatos = PythonDeDesarrollo.Candidatos("py311", $"{A}{Path.PathSeparator}{B}", ".exe", existen.Contains).ToList();

        Assert.Equal(Path.Combine(B, "py311.exe"), candidatos[0]);
    }

    [Fact]
    public void Elige_el_primero_que_pasa_la_prueba_de_version()
    {
        // El primero es, por ejemplo, el alias de la Microsoft Store: existe pero no corre.
        var elegido = PythonDeDesarrollo.Elegir(["alias.exe", "viejo.exe", "bueno.exe"], python => python == "bueno.exe");

        Assert.Equal("bueno.exe", elegido);
        Assert.Null(PythonDeDesarrollo.Elegir(["alias.exe"], _ => false));
    }
}
