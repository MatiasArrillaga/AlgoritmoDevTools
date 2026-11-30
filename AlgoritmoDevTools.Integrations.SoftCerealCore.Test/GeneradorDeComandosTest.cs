using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.Tools.CommandsMaker.Services;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Sintaxis de docs/ef-powershell-nu1903.md de AlgoritmoCore: si cambia, el comando pegado falla en PMC.</summary>
public class GeneradorDeComandosTest
{
    private const string Cadena = "Data Source=localhost,1433;Initial Catalog=AlgoritmoDev;Integrated Security=True;Multiple Active Result Sets=True";

    private static readonly ContextoDeMigracion Seguridad =
        new("Seguridad", "SEG", "SeguridadDbContext", "./Microservicios/Seguridad/Algoritmo.Seguridad.Infrastructure", false, 0);

    [Fact]
    public void Add_usa_ef_ps1_con_el_separador_entre_comillas()
    {
        var comando = GeneradorDeComandos.AddMigration(Seguridad, "[Seguridad].MIG1", Cadena);

        Assert.Equal(
            "./ef.ps1 migrations add '[Seguridad].MIG1' --context SeguridadDbContext " +
            "--project './Microservicios/Seguridad/Algoritmo.Seguridad.Infrastructure' " +
            "--startup-project './Microservicios/Seguridad/Algoritmo.Seguridad.Infrastructure' " +
            $"'--' --Connection '{Cadena}'",
            comando);
    }

    [Fact]
    public void Update_pasa_la_cadena_a_EF_y_a_la_fabrica()
    {
        var comando = GeneradorDeComandos.UpdateDatabase(Seguridad, Cadena);

        Assert.StartsWith("./ef.ps1 database update --context SeguridadDbContext", comando);
        Assert.Contains($"--connection '{Cadena}' '--' --Connection '{Cadena}'", comando);
    }

    [Fact]
    public void Remove_no_fuerza_la_reversion()
    {
        var comando = GeneradorDeComandos.RemoveMigration(Seguridad, Cadena);

        Assert.StartsWith("./ef.ps1 migrations remove --context SeguridadDbContext", comando);
        Assert.DoesNotContain("--force", comando);
    }

    [Fact]
    public void Una_comilla_en_la_cadena_se_duplica()
    {
        var comando = GeneradorDeComandos.RemoveMigration(Seguridad, "Password=a'b");

        Assert.EndsWith("'--' --Connection 'Password=a''b'", comando);
    }

    [Fact]
    public void El_contexto_adicional_va_con_su_nombre_y_no_con_el_del_dominio()
    {
        var jerarquia = Seguridad with { Dominio = "Stock", Contexto = "JerarquiaDirDbContext", ProyectoInfraestructura = "./Microservicios/Stock/Algoritmo.Stock.Infrastructure" };

        Assert.Contains("--context JerarquiaDirDbContext --project './Microservicios/Stock/Algoritmo.Stock.Infrastructure'",
            GeneradorDeComandos.UpdateDatabase(jerarquia, Cadena));
    }
}
