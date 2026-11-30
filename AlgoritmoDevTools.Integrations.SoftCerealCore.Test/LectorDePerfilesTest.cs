using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

public class LectorDePerfilesTest
{
    private const string Integrada = "Data Source=localhost,1433;Initial Catalog=AlgoritmoDev;Integrated Security=True;Encrypt=True;Trust Server Certificate=True";

    [Fact]
    public void Sin_current_no_hay_perfil_activo()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\local\secrets.env", $"SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING={Integrada}");

        var lector = new LectorDePerfiles(carpeta.Ruta);

        Assert.Null(lector.Activo());
        Assert.Single(lector.Todos());
    }

    [Fact]
    public void Lee_servidor_y_catalogo_del_activo()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir("current", "local\r\n");
        carpeta.Escribir(@"profiles\local\secrets.env", $"SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING={Integrada}");

        var activo = new LectorDePerfiles(carpeta.Ruta).Activo();

        Assert.NotNull(activo);
        Assert.True(activo.Activo);
        Assert.Equal("localhost,1433", activo.Servidor);
        Assert.Equal("AlgoritmoDev", activo.Catalogo);
        Assert.Equal(EstadoDelPerfil.Configurado, activo.Estado);
        Assert.True(activo.IntegradaAdministration);
        Assert.False(activo.Aprovisionado);
    }

    [Fact]
    public void Sin_Administration_el_perfil_queda_incompleto()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\nuevo\secrets.env", "NUGET_TOKEN=x");

        var perfil = Assert.Single(new LectorDePerfiles(carpeta.Ruta).Todos());

        Assert.Equal(EstadoDelPerfil.Incompleto, perfil.Estado);
    }

    [Fact]
    public void Con_identidades_por_dominio_esta_aprovisionado()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\base\secrets.env",
            $"SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING={Integrada}\nSOFTCEREALCORE_DOMAIN_CEREALES_CONNECTIONSTRING=Server=x;Database=y;User ID=scc_cereales;Password=z");

        Assert.True(Assert.Single(new LectorDePerfiles(carpeta.Ruta).Todos()).Aprovisionado);
    }

    [Fact]
    public void El_perfil_de_ejemplo_y_los_nombres_invalidos_no_se_listan()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\example\app.env.example", "X=1");
        carpeta.Escribir(@"profiles\-malo\secrets.env", "X=1");
        carpeta.Escribir(@"profiles\bueno\secrets.env", $"SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING={Integrada}");

        Assert.Equal(["bueno"], new LectorDePerfiles(carpeta.Ruta).Todos().Select(p => p.Nombre));
    }

    [Fact]
    public void Una_cadena_sin_catalogo_es_invalida()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\roto\secrets.env", "SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING=Data Source=localhost");

        Assert.Equal(EstadoDelPerfil.Invalido, Assert.Single(new LectorDePerfiles(carpeta.Ruta).Todos()).Estado);
    }

    [Fact]
    public void La_cadena_para_migraciones_agrega_MARS()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\local\secrets.env", $"SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING={Integrada}");

        var cadena = new LectorDePerfiles(carpeta.Ruta).CadenaParaMigraciones("local");

        Assert.NotNull(cadena);
        Assert.Contains("Multiple Active Result Sets=True", cadena);
        Assert.Contains("Initial Catalog=AlgoritmoDev", cadena);
    }

    [Fact]
    public void Sin_seleccion_de_Tye_levanta_todos()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"profiles\local\app.env", "ASPNETCORE_ENVIRONMENT=Development");

        Assert.Equal("all", new LectorDePerfiles(carpeta.Ruta).ServiciosTye("local"));
    }

    [Theory]
    [InlineData("local", true)]
    [InlineData("db-algoritmo_2", true)]
    [InlineData("example", false)]
    [InlineData("Example", false)]
    [InlineData("-guion", false)]
    [InlineData("con espacio", false)]
    public void Valida_el_nombre_como_dev_ps1(string nombre, bool valido) =>
        Assert.Equal(valido, LectorDePerfiles.EsNombreValido(nombre));
}
