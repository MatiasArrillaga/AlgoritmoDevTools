namespace AlgoritmoDevTools.Integrations.VisualStudio.Test;

public class RespuestaDeDevToolsTest
{
    [Fact]
    public void Ok_devuelve_el_comando()
    {
        var respuesta = RespuestaDeDevTools.Interpretar("OK\n./ef.ps1 migrations add 'x'");

        Assert.NotNull(respuesta);
        Assert.True(respuesta.Ok);
        Assert.Equal("./ef.ps1 migrations add 'x'", respuesta.Texto);
    }

    [Fact]
    public void Error_devuelve_el_mensaje_con_saltos_de_linea()
    {
        var respuesta = RespuestaDeDevTools.Interpretar("ERROR\r\nNo se pudo armar el comando:\n\nNo hay perfil activo.");

        Assert.NotNull(respuesta);
        Assert.False(respuesta.Ok);
        Assert.Equal("No se pudo armar el comando:\n\nNo hay perfil activo.", respuesta.Texto);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("algo que no es el formato")]
    [InlineData("OK\n   ")]
    public void Sin_formato_es_un_DevTools_anterior(string? salida)
        => Assert.Null(RespuestaDeDevTools.Interpretar(salida));
}
