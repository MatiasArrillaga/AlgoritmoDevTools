using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

public class LectorDeCatalogoTest
{
    private const string Catalogo = """
        {
          "schemaVersion": 1,
          "domains": [
            { "name": "Cereales", "code": "CER", "sqlSchema": "Cereales", "optional": false, "contexts": ["CerealesDbContext"] },
            { "name": "Stock", "code": "STK", "sqlSchema": "Stock", "optional": false, "contexts": ["StockDbContext", "JerarquiaDirDbContext"] },
            { "name": "Lab", "code": "LAB", "sqlSchema": "Lab", "optional": true, "contexts": [] }
          ],
          "services": [
            { "id": "cereales", "appId": "cereales", "domain": "Cereales", "kind": "api", "default": true },
            { "id": "ui", "appId": "ui", "kind": "frontend", "default": true }
          ],
          "migrations": [
            { "domain": "Cereales", "context": "CerealesDbContext", "base": true, "manual": false },
            { "domain": "Stock", "context": "StockDbContext", "base": true, "manual": false },
            { "domain": "Stock", "context": "JerarquiaDirDbContext", "base": false, "manual": false }
          ]
        }
        """;

    [Fact]
    public void Las_migraciones_conservan_el_orden_y_llevan_el_codigo_del_dominio()
    {
        var migraciones = LectorDeCatalogo.DesdeTexto(Catalogo).Migraciones();

        Assert.Equal(["CerealesDbContext", "StockDbContext", "JerarquiaDirDbContext"], migraciones.Select(m => m.Contexto));
        Assert.Equal("STK", migraciones[2].Codigo);
        Assert.Equal(2, migraciones[2].Orden);
    }

    [Fact]
    public void El_contexto_adicional_usa_el_proyecto_de_su_dominio()
    {
        var jerarquia = LectorDeCatalogo.DesdeTexto(Catalogo).Migraciones().Single(m => m.Contexto == "JerarquiaDirDbContext");

        Assert.Equal("./Microservicios/Stock/Algoritmo.Stock.Infrastructure", jerarquia.ProyectoInfraestructura);
    }

    [Fact]
    public void Los_dominios_traen_opcional_y_contextos()
    {
        var dominios = LectorDeCatalogo.DesdeTexto(Catalogo).Dominios();

        Assert.True(dominios.Single(d => d.Codigo == "LAB").Opcional);
        Assert.Equal(2, dominios.Single(d => d.Codigo == "STK").Contextos.Count);
    }

    [Fact]
    public void Los_servicios_traen_tipo_y_si_son_por_defecto()
    {
        var servicios = LectorDeCatalogo.DesdeTexto(Catalogo).Servicios();

        Assert.Equal("frontend", servicios.Single(s => s.Id == "ui").Tipo);
        Assert.True(servicios.Single(s => s.Id == "cereales").PorDefecto);
    }
}
