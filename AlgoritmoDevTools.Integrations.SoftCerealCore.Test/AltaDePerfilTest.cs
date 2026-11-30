using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>
/// "localhost, 1433" con espacio termina entre comillas en la cadena del perfil y el componente state.sqlserver de Dapr
/// lo rechaza (invalid tcp port): los sidecars se reinician sin parar.
/// </summary>
public class AltaDePerfilTest
{
    [Theory]
    [InlineData("localhost, 1433", "localhost,1433")]
    [InlineData(" localhost ,  1433 ", "localhost,1433")]
    [InlineData("localhost,1433", "localhost,1433")]
    [InlineData(@".\SQLEXPRESS", @".\SQLEXPRESS")]
    public void El_servidor_queda_sin_espacios_alrededor_del_puerto(string escrito, string esperado) =>
        Assert.Equal(esperado, AltaDePerfil.NormalizarServidor(escrito));
}
