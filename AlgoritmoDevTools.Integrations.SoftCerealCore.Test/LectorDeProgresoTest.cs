using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Test;

/// <summary>Marcas reales de Utils/DataBase/Migrations/MigrationsAddUpdateAll.ps1: si cambian, el avance se queda quieto.</summary>
public class LectorDeProgresoTest
{
    [Fact]
    public void Antes_del_primer_dominio_prepara_la_base()
    {
        var progreso = LectorDeProgreso.Interpretar(["Generación y aplicación de INCREMENTAL de migraciones", "> Inicio: 2026-11-27"], 18);

        Assert.Equal(0, progreso.Paso);
        Assert.Equal("preparando la base", progreso.Texto);
    }

    [Fact]
    public void Sigue_dominio_contexto_y_fase()
    {
        string[] salida =
        [
            "Procesando migraciones para dominio: ( CER )  Cereales  - DbContexts:  1",
            "> Command: dotnet build (preparación del dominio)",
            "> Domain: Cereales",
            "Procesando migraciones para dominio: ( FIN )  Finanzas  - DbContexts:  1",
            "> Command: dotnet ef database update (inicial del dominio)",
            "> DbContext: FinanzasDbContext",
            "> Command: dotnet ef migrations add",
        ];

        var progreso = LectorDeProgreso.Interpretar(salida, 18);

        Assert.Equal("Finanzas", progreso.Dominio);
        Assert.Equal("FIN", progreso.Codigo);
        Assert.Equal(2, progreso.Paso);
        Assert.Equal("Finanzas (FIN) · paso 2 de 18 · FinanzasDbContext · generando la migración", progreso.Texto);
        Assert.Equal("FIN 2/18 · generando la migración", progreso.TextoCorto);
        Assert.Equal(8, progreso.Porcentaje);
    }

    [Fact]
    public void Al_retomar_el_avance_sigue_desde_los_pasos_ya_hechos()
    {
        // Retomar desde el paso 5 de 18: antes del primer dominio ya hay 4 hechos, y el primero que procesa es el 5.
        var preparando = LectorDeProgreso.Interpretar(["> Inicio: 2026-11-27"], 18, previos: 4);
        var enCurso = LectorDeProgreso.Interpretar(["Procesando migraciones para dominio: ( CON )  Contabilidad"], 18, previos: 4);

        Assert.Equal(22, preparando.Porcentaje);
        Assert.Equal("CON 5/18 · preparando el dominio", enCurso.TextoCorto);
        Assert.Equal(22, enCurso.Porcentaje);
    }

    [Fact]
    public void La_restauracion_avanza_con_el_porcentaje_de_restore_y_las_etapas()
    {
        // Marcas de restaurar-backup.ps1 y de RESTORE ... STATS = 5.
        var restaurando = LectorDeProgreso.InterpretarRestauracion(["> Etapa: restaurando", "5 percent processed.", "50 percent processed."]);
        var preparando = LectorDeProgreso.InterpretarRestauracion(["> Etapa: restaurando", "100 percent processed.", "> Etapa: preparando la base"]);

        Assert.Equal("restaurando 50 %", restaurando.TextoCorto);
        Assert.Equal(40, restaurando.Porcentaje);
        Assert.Equal("preparando la base", preparando.TextoCorto);
        Assert.Equal(90, preparando.Porcentaje);
    }

    [Fact]
    public void Sin_total_no_hay_porcentaje() =>
        Assert.Null(LectorDeProgreso.Interpretar(["Procesando migraciones para dominio: ( CER )  Cereales"], null).Porcentaje);

    [Fact]
    public void Despues_del_ultimo_paso_pasa_a_objetos_finales()
    {
        string[] salida =
        [
            "Procesando migraciones para dominio: ( STK )  Stock  - DbContexts:  1",
            "> Command: dotnet ef database update (final del dominio)",
            "> Resultado:  True",
        ];

        var progreso = LectorDeProgreso.Interpretar(salida, 1);

        Assert.Equal("objetos finales y permisos", progreso.Texto);
        Assert.Equal(97, progreso.Porcentaje);
    }

    [Fact]
    public void Del_error_toma_la_causa_la_migracion_y_el_paso()
    {
        // Recorte real de una corrida de db 31 con el historial atrasado.
        string[] salida =
        [
            "Applying migration '20261117120000_[Cereales].MANUAL_CerealesMovimientoGranoCTGRepetidoFixer'.",
            "Applying migration '20261127141001_[Cereales].Inicial'.",
            "Failed executing DbCommand (4ms) [Parameters=[], CommandType='Text', CommandTimeout='30']",
            "Microsoft.Data.SqlClient.SqlException (0x80131904): There is already an object named 'AccionComprobante' in the database.",
            "   at Microsoft.Data.SqlClient.SqlConnection.OnError(SqlException exception, Boolean breakConnection, Action`1 wrapCloseInAction)",
            "Error Number:2714,State:6,Class:16",
            "> Resultado incremental: False",
            "ERROR: Falló el update inicial del DbContext 'CerealesDbContext'. Código de salida: 1.",
        ];

        var error = LectorDeProgreso.InterpretarError(salida);

        Assert.Equal("There is already an object named 'AccionComprobante' in the database.", error.Causa);
        Assert.Equal("20261127141001_[Cereales].Inicial", error.Migracion);
        Assert.Equal("Falló el update inicial del DbContext 'CerealesDbContext'. Código de salida: 1.", error.Paso);
        Assert.Contains("__EFMigrationsHistory", error.Sugerencia);
        // El detalle arranca en el SQL que falló y llega hasta el final, con la pila incluida.
        Assert.StartsWith("Failed executing DbCommand", error.Detalle);
        Assert.Contains("SqlConnection.OnError", error.Detalle);
        Assert.EndsWith("Código de salida: 1.", error.Detalle);
        Assert.StartsWith("There is already an object named 'AccionComprobante'", error.ParaCopiar());
    }

    [Fact]
    public void Un_error_de_compilacion_es_la_causa()
    {
        var error = LectorDeProgreso.InterpretarError(
            [@"C:\core\Foo.cs(12,5): error CS0246: The type or namespace name 'Bar' could not be found [C:\core\Foo.csproj]"]);

        Assert.Equal("CS0246: The type or namespace name 'Bar' could not be found", error.Causa);
        Assert.Null(error.Sugerencia);
    }

    [Fact]
    public void Sin_marcas_conocidas_no_inventa_causa()
    {
        var error = LectorDeProgreso.InterpretarError(["algo salió mal", "ERROR: No se pudo resolver el destino SQL."]);

        Assert.Null(error.Causa);
        Assert.Equal("No se pudo resolver el destino SQL.", error.Resumen);
        Assert.StartsWith("algo salió mal", error.Detalle);
    }

    [Fact]
    public void Un_nuevo_dominio_limpia_el_contexto_anterior()
    {
        string[] salida =
        [
            "Procesando migraciones para dominio: ( CER )  Cereales  - DbContexts:  1",
            "> DbContext: CerealesDbContext",
            "Procesando migraciones para dominio: ( CONT )  Contabilidad  - DbContexts:  2",
        ];

        Assert.Null(LectorDeProgreso.Interpretar(salida, null).Contexto);
    }
}
