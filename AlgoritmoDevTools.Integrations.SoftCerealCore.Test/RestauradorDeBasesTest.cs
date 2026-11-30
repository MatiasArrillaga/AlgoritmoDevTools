using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Sin SQL: sólo a dónde va cada archivo del backup y cómo se leen los errores conocidos.</summary>
public class RestauradorDeBasesTest
{
    [Fact]
    public void Los_archivos_del_backup_real_van_como_en_el_script_manual()
    {
        // Los tres archivos del backup que se restauraba a mano: Algoritmo, Algoritmo_log y Algoritmo1_log.
        ArchivoDelBackup[] archivos = [new("Algoritmo", false), new("Algoritmo_log", true), new("Algoritmo1_log", true)];

        var destinos = RestauradorDeBases.Destinos(archivos, @"C:\SQL\DATA", @"C:\SQL\LOG", "AlgoritmoDev");

        Assert.Equal(
        [
            new DestinoDeArchivo("Algoritmo", @"C:\SQL\DATA\AlgoritmoDev.mdf", false),
            new DestinoDeArchivo("Algoritmo_log", @"C:\SQL\LOG\AlgoritmoDev.ldf", true),
            new DestinoDeArchivo("Algoritmo1_log", @"C:\SQL\LOG\AlgoritmoDev1.ldf", true),
        ], destinos);
    }

    [Fact]
    public void Los_datos_secundarios_van_a_ndf_numerados()
    {
        ArchivoDelBackup[] archivos = [new("Principal", false), new("Secundario", false), new("Tercero", false)];

        var destinos = RestauradorDeBases.Destinos(archivos, @"C:\D", @"C:\L", "Base");

        Assert.Equal([@"C:\D\Base.mdf", @"C:\D\Base_1.ndf", @"C:\D\Base_2.ndf"], destinos.Select(d => d.Fisico));
    }

    [Theory]
    [InlineData("Cannot open backup device 'C:\\x.bak'. Operating system error 5(Access is denied.).", "carpeta de backups")]
    [InlineData("The database 'AlgoritmoDev' already exists. Specify WITH REPLACE to overwrite its contents.", "Reemplazar")]
    [InlineData("Exclusive access could not be obtained because the database is in use.", "Tye")]
    public void Sugiere_que_hacer_con_los_errores_conocidos(string mensaje, string esperado) =>
        Assert.Contains(esperado, RestauradorDeBases.Sugerir(mensaje));
}
