using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Cuándo Migraciones avisa que falta restaurar dotnet-ef: sólo si el manifiesto la pide y no está en la caché.</summary>
public class HerramientasLocalesTest
{
    private const string Manifiesto = """
        { "version": 1, "isRoot": true, "tools": { "dotnet-ef": { "version": "10.0.12", "commands": [ "dotnet-ef" ] } } }
        """;

    [Fact]
    public void Falta_si_la_version_del_manifiesto_no_esta_en_la_cache()
    {
        using var core = new CarpetaTemporal();
        using var paquetes = new CarpetaTemporal();
        core.Escribir(@".config\dotnet-tools.json", Manifiesto);

        Assert.Equal("10.0.12", HerramientasLocales.VersionDeEfFaltante(core.Ruta, paquetes.Ruta));
    }

    [Fact]
    public void No_falta_si_esa_version_ya_esta_restaurada()
    {
        using var core = new CarpetaTemporal();
        using var paquetes = new CarpetaTemporal();
        core.Escribir(@".config\dotnet-tools.json", Manifiesto);
        Directory.CreateDirectory(Path.Combine(paquetes.Ruta, "dotnet-ef", "10.0.12"));

        Assert.Null(HerramientasLocales.VersionDeEfFaltante(core.Ruta, paquetes.Ruta));
    }

    [Fact]
    public void Otra_version_restaurada_no_alcanza()
    {
        using var core = new CarpetaTemporal();
        using var paquetes = new CarpetaTemporal();
        core.Escribir(@".config\dotnet-tools.json", Manifiesto);
        Directory.CreateDirectory(Path.Combine(paquetes.Ruta, "dotnet-ef", "9.0.0"));

        Assert.Equal("10.0.12", HerramientasLocales.VersionDeEfFaltante(core.Ruta, paquetes.Ruta));
    }

    [Fact]
    public void Sin_manifiesto_no_hay_aviso()
    {
        using var core = new CarpetaTemporal();
        using var paquetes = new CarpetaTemporal();

        Assert.Null(HerramientasLocales.VersionDeEfFaltante(core.Ruta, paquetes.Ruta));
    }
}
