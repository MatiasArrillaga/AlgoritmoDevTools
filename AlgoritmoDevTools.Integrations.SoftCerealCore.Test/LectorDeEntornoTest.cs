using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Mismas reglas que Read-DevelopmentEnvironment de dev.ps1: si divergen, DevTools muestra otro perfil.</summary>
public class LectorDeEntornoTest
{
    [Fact]
    public void Quita_las_comillas_envolventes_y_respeta_las_internas()
    {
        var valores = LectorDeEntorno.Interpretar(["A=\"uno\"", "B='dos'", "C=a'b\"c"]);

        Assert.Equal("uno", valores["A"]);
        Assert.Equal("dos", valores["B"]);
        Assert.Equal("a'b\"c", valores["C"]);
    }

    [Fact]
    public void Ignora_comentarios_y_lineas_sin_clave()
    {
        var valores = LectorDeEntorno.Interpretar(["# comentario", "", "sin igual", "  CLAVE = valor  "]);

        Assert.Single(valores);
        Assert.Equal("valor", valores["CLAVE"]);
    }

    [Fact]
    public void La_cadena_de_conexion_conserva_sus_signos_igual()
    {
        var valores = LectorDeEntorno.Interpretar(["SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING=Server=x;Database=y;Encrypt=True"]);

        Assert.Equal("Server=x;Database=y;Encrypt=True", valores["SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING"]);
    }

    [Fact]
    public void Las_claves_no_distinguen_mayusculas_y_gana_la_ultima()
    {
        var valores = LectorDeEntorno.Interpretar(["clave=1", "CLAVE=2"]);

        Assert.Equal("2", valores["Clave"]);
    }

    [Fact]
    public void Tolera_el_BOM_de_la_primera_linea()
    {
        var valores = LectorDeEntorno.Interpretar(["﻿PRIMERA=1"]);

        Assert.Equal("1", valores["PRIMERA"]);
    }
}
