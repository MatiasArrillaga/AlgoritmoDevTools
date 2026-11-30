using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

public class AccionesYSesionesTest
{
    [Fact]
    public void Interpreta_la_salida_de_db_verify()
    {
        // Mismo formato que escribe Dev/dev.ps1 al recorrer Test-DevelopmentDatabaseCredentials.
        const string salida = """
            Prueba SQL: perfil local · servidor localhost,1433 · catalogo AlgoritmoDev
            Administration: aprobada | catalogo: AlgoritmoDev | usuario: dbo
              Instancia: SQLDEV | Conexion e identidad verificadas.
            CEREALES: fallida | catalogo:  | usuario:
              Instancia:  | Login failed for user 'scc_cereales'.
            """;

        var resultados = AccionesDePerfil.InterpretarVerificacion(salida);

        Assert.Equal(2, resultados.Count);
        Assert.True(resultados[0].Aprobada);
        Assert.Equal("dbo", resultados[0].Usuario);
        Assert.Equal("SQLDEV", resultados[0].Servidor);
        Assert.False(resultados[1].Aprobada);
        Assert.Null(resultados[1].Catalogo);
        Assert.Equal("Login failed for user 'scc_cereales'.", resultados[1].Detalle);
    }

    [Fact]
    public void Una_sesion_con_el_lock_tomado_esta_activa()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@".tye-auth\run-1\session.json", """{"profile":"local"}""");
        var candado = carpeta.Escribir(@".tye-auth\run-1\session.lock", string.Empty);
        carpeta.Escribir(@".tye-auth\run-2\session.json", """{"profile":"local"}""");
        carpeta.Escribir(@".tye-auth\run-2\session.lock", string.Empty);

        using var tomado = new FileStream(candado, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var sesiones = new LectorDeSesionesTye(carpeta.Ruta).Todas();

        Assert.True(sesiones.Single(s => s.Carpeta.EndsWith("run-1")).Activa);
        Assert.False(sesiones.Single(s => s.Carpeta.EndsWith("run-2")).Activa);
    }

    [Fact]
    public void La_sesion_aditiva_no_es_la_principal()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@".tye-auth\add-1\session.json", """{"profile":"local","kind":"additive","parent":"run-9"}""");
        var candado = carpeta.Escribir(@".tye-auth\add-1\session.lock", string.Empty);

        using var tomado = new FileStream(candado, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var lector = new LectorDeSesionesTye(carpeta.Ruta);

        var aditiva = Assert.Single(lector.Activas());
        Assert.True(aditiva.Aditiva);
        Assert.Equal("run-9", aditiva.Padre);
        Assert.Null(lector.Principal());
    }

    [Fact]
    public void Expande_escenarios_grupos_y_alias_como_service_selection()
    {
        using var carpeta = new CarpetaTemporal();
        var serviciosEnv = carpeta.Escribir("services.env", """
            SOFTCEREALCORE_DEV_GROUP_CORE=seguridad,directorio
            SOFTCEREALCORE_DEV_SCENARIO_LOGIN=core,int
            SOFTCEREALCORE_DEV_ALIAS_INT=interop
            """);
        ServicioDelCatalogo[] servicios =
        [
            new("seguridad", "seguridad", "Seguridad", "api", true),
            new("directorio", "directorio", "Directorio", "api", true),
            new("interop", "interop", "Interop", "api", true),
            new("cereales", "cereales", "Cereales", "api", true)
        ];

        var efectivos = LectorDeServiciosDev.Expandir(serviciosEnv, "login,frontend", servicios);

        Assert.NotNull(efectivos);
        Assert.Equal(["directorio", "interop", "seguridad"], efectivos.Order());
        Assert.Null(LectorDeServiciosDev.Expandir(serviciosEnv, "all", servicios));
    }
}
