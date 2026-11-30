using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Indicador de Migraciones: qué ids se leen de los archivos del checkout y qué queda pendiente contra el historial.</summary>
public class MigracionesPendientesTest
{
    private const string ProyectoOpc = "./Microservicios/OperacionesComerciales/Algoritmo.OperacionesComerciales.Infrastructure";
    private const string ProyectoCer = "./Microservicios/Cereales/Algoritmo.Cereales.Infrastructure";
    private const string ProyectoStk = "./Microservicios/Stock/Algoritmo.Stock.Infrastructure";

    private static string Designer(string contexto, string id) => $$"""
        using Microsoft.EntityFrameworkCore.Migrations;

        namespace Algoritmo.X.Infrastructure.Migrations
        {
            [DbContext(typeof({{contexto}}))]
            [Migration("{{id}}")]
            partial class Migracion
            {
            }
        }
        """;

    // --- Lectura de los archivos ---------------------------------------------------------------------

    [Fact]
    public void Lee_el_id_y_el_contexto_de_un_designer()
    {
        var migraciones = MigracionesPendientes.LeerDesdeTexto(Designer("CerealesDbContext", "20261127214632_[Cereales].Inicial"));

        Assert.Equal([new MigracionDelCheckout("CerealesDbContext", "20261127214632_[Cereales].Inicial")], migraciones);
    }

    [Fact]
    public void Lee_los_dos_atributos_en_una_sola_lista_y_con_typeof_calificado()
    {
        const string texto = """
            [DbContext(typeof(Algoritmo.OperacionesComerciales.Infrastructure.Databases.OperacionesComercialesDbContext)),Migration("MANUAL_[OperacionesComerciales].zzzzzzzzAuditoriaConsulta")]
            public class Auditoria : Migration { }
            """;

        var migracion = Assert.Single(MigracionesPendientes.LeerDesdeTexto(texto));

        Assert.Equal("OperacionesComercialesDbContext", migracion.Contexto);
        Assert.Equal("MANUAL_[OperacionesComerciales].zzzzzzzzAuditoriaConsulta", migracion.Id);
        Assert.True(migracion.EsManual);
    }

    [Fact]
    public void Sin_DbContext_no_hay_migracion_porque_EF_no_la_asigna_a_ningun_contexto()
    {
        Assert.Empty(MigracionesPendientes.LeerDesdeTexto("""[Migration("20260101000000_[X].Suelta")] partial class Suelta { }"""));
    }

    [Fact]
    public void Una_llamada_que_termina_en_Migration_no_se_confunde_con_el_atributo()
    {
        const string texto = """
            [DbContext(typeof(CerealesDbContext))]
            public partial class Inicial : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddMigration("no es un atributo");
            }
            """;

        Assert.Empty(MigracionesPendientes.LeerDesdeTexto(texto));
    }

    [Fact]
    public void La_carpeta_incluye_subcarpetas_y_designers_y_excluye_el_snapshot()
    {
        using var carpeta = new CarpetaTemporal();
        carpeta.Escribir(@"Migrations\20261127222114_[OperacionesComerciales].Base.cs", "public partial class Base : Migration { }");
        carpeta.Escribir(@"Migrations\20261127222114_[OperacionesComerciales].Base.Designer.cs",
            Designer("OperacionesComercialesDbContext", "20261127222114_[OperacionesComerciales].Base"));
        carpeta.Escribir(@"Migrations\JerarquiaDirDb\20261130123032_[OperacionesComerciales].Jerarquia.Designer.cs",
            Designer("JerarquiaDirDbContext", "20261130123032_[OperacionesComerciales].Jerarquia"));
        carpeta.Escribir(@"Migrations\OperacionesComercialesDbContextModelSnapshot.cs",
            Designer("OperacionesComercialesDbContext", "NoEsUnaMigracion"));

        var migraciones = MigracionesPendientes.LeerCarpeta(Path.Combine(carpeta.Ruta, "Migrations"));

        Assert.Equal(
            ["20261127222114_[OperacionesComerciales].Base", "20261130123032_[OperacionesComerciales].Jerarquia"],
            migraciones.Select(m => m.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Una_carpeta_que_no_existe_no_tiene_migraciones()
    {
        using var carpeta = new CarpetaTemporal();

        Assert.Empty(MigracionesPendientes.LeerCarpeta(Path.Combine(carpeta.Ruta, "Migrations")));
    }

    [Fact]
    public void La_carpeta_de_migraciones_sale_del_proyecto_del_catalogo()
    {
        var carpeta = MigracionesPendientes.CarpetaDeMigraciones(@"C:\repos\AlgoritmoCore", ProyectoCer);

        Assert.Equal(@"C:\repos\AlgoritmoCore\Microservicios\Cereales\Algoritmo.Cereales.Infrastructure\Migrations", carpeta);
    }

    [Theory]
    [InlineData("MANUAL_[Seguridad].zzzz_SincronizarCatalogo", true)]
    [InlineData("20251022193802_[OperacionesComerciales].MANUAL_ImpuestosAfectacionCtaCte", true)]
    [InlineData("20261127214632_[Cereales].manual_minusculas", true)]
    [InlineData("20261127214632_[Cereales].Inicial", false)]
    public void Manual_es_contener_MANUAL_sin_importar_mayusculas(string id, bool manual) =>
        Assert.Equal(manual, MigracionesPendientes.EsManual(id));

    // --- Comparación con el historial ----------------------------------------------------------------

    private static readonly IReadOnlyList<ContextoDeMigracion> Catalogo =
    [
        new("Cereales", "CER", "CerealesDbContext", ProyectoCer, false, 0),
        new("OperacionesComerciales", "OPC", "OperacionesComercialesDbContext", ProyectoOpc, false, 1),
        new("Stock", "STK", "StockDbContext", ProyectoStk, false, 2),
        new("OperacionesComerciales", "OPC", "JerarquiaDirDbContext", ProyectoOpc, false, 3),
        new("Stock", "STK", "JerarquiaDirDbContext", ProyectoStk, false, 4)
    ];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<MigracionDelCheckout>> Checkout =
        new Dictionary<string, IReadOnlyList<MigracionDelCheckout>>
        {
            [ProyectoCer] = [new("CerealesDbContext", "1_[Cereales].Inicial"), new("CerealesDbContext", "MANUAL_[Cereales].VWs")],
            [ProyectoOpc] =
            [
                new("OperacionesComercialesDbContext", "1_[OPC].Inicial"),
                new("OperacionesComercialesDbContext", "2_[OPC].Segunda"),
                new("JerarquiaDirDbContext", "1_[OPC].JerarquiaDir"),
                // Contexto fuera del catálogo (como ProtocoloDbContext en Seguridad): no cuenta.
                new("OtroDbContext", "1_[OPC].Otro")
            ],
            [ProyectoStk] = [new("StockDbContext", "1_[Stock].Inicial"), new("JerarquiaDirDbContext", "1_[Stock].JerarquiaDir")]
        };

    [Fact]
    public void Pendiente_es_lo_del_checkout_que_no_esta_en_el_historial()
    {
        var aplicadas = new HashSet<string> { "1_[Cereales].Inicial", "1_[OPC].Inicial", "1_[Stock].Inicial", "1_[Stock].JerarquiaDir" };

        var estado = MigracionesPendientes.Comparar(Catalogo, Checkout, aplicadas);

        Assert.Equal(0, estado.PendientesDe("CER"));
        Assert.Equal(2, estado.PendientesDe("OPC"));
        Assert.Equal(0, estado.PendientesDe("STK"));
        Assert.Equal(2, estado.Total);
        Assert.Equal(["2_[OPC].Segunda"], estado.Contextos.Single(c => c.Contexto.Contexto == "OperacionesComercialesDbContext").Pendientes);
    }

    [Fact]
    public void Las_manuales_no_son_pendientes_aunque_no_esten_en_el_historial()
    {
        var aplicadas = new HashSet<string> { "1_[Cereales].Inicial" };

        var cereales = MigracionesPendientes.Comparar(Catalogo, Checkout, aplicadas).Contextos.Single(c => c.Contexto.Codigo == "CER");

        Assert.Empty(cereales.Pendientes);
        Assert.Equal(1, cereales.Manuales);
    }

    [Fact]
    public void El_mismo_contexto_en_dos_proyectos_se_compara_con_su_propia_carpeta()
    {
        var aplicadas = new HashSet<string> { "1_[OPC].JerarquiaDir" };

        var estado = MigracionesPendientes.Comparar(Catalogo, Checkout, aplicadas);

        Assert.Empty(estado.Contextos.Single(c => c.Contexto is { Codigo: "OPC", Contexto: "JerarquiaDirDbContext" }).Pendientes);
        Assert.Equal(["1_[Stock].JerarquiaDir"], estado.Contextos.Single(c => c.Contexto is { Codigo: "STK", Contexto: "JerarquiaDirDbContext" }).Pendientes);
    }

    [Fact]
    public void Los_dominios_pendientes_salen_en_el_orden_del_catalogo()
    {
        // Sólo falta la jerarquía de OPC (orden 3) y la base de Stock (orden 2): OPC va primero porque su primer
        // contexto (orden 1) está antes; es el punto donde arranca -FromDomain OPC.
        var aplicadas = new HashSet<string> { "1_[Cereales].Inicial", "1_[OPC].Inicial", "2_[OPC].Segunda", "1_[Stock].JerarquiaDir" };

        var estado = MigracionesPendientes.Comparar(Catalogo, Checkout, aplicadas);

        Assert.Equal(["OPC", "STK"], estado.DominiosPendientes);
    }

    [Fact]
    public void Sin_historial_todo_lo_no_manual_esta_pendiente()
    {
        var estado = MigracionesPendientes.Comparar(Catalogo, Checkout, new HashSet<string>(), historialExiste: false);

        Assert.False(estado.HistorialExiste);
        Assert.Equal(6, estado.Total);
        Assert.Equal(["CER", "OPC", "STK"], estado.DominiosPendientes);
    }

    [Fact]
    public void Con_todo_aplicado_no_hay_dominios_pendientes()
    {
        var aplicadas = Checkout.Values.SelectMany(m => m).Select(m => m.Id).ToHashSet();

        var estado = MigracionesPendientes.Comparar(Catalogo, Checkout, aplicadas);

        Assert.Equal(0, estado.Total);
        Assert.Empty(estado.DominiosPendientes);
    }

    [Fact]
    public void Un_contexto_sin_carpeta_en_el_checkout_no_tiene_pendientes()
    {
        var estado = MigracionesPendientes.Comparar(Catalogo, new Dictionary<string, IReadOnlyList<MigracionDelCheckout>>(), new HashSet<string>());

        Assert.Equal(0, estado.Total);
    }

    [Fact]
    public async Task Nunca_consulta_el_servidor_compartido()
    {
        // Rechaza antes de abrir la conexión: la prueba no toca la red.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MigracionesPendientes.LeerAplicadasAsync("Data Source=10.1.85.92,1433;Initial Catalog=SoftCereal;Integrated Security=true"));

        Assert.Contains(MigracionesPendientes.ServidorCompartido, error.Message);
    }
}
