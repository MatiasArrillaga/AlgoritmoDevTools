using System.Text;
using AlgoritmoDevTools.Core.Infrastructure;
using AlgoritmoDevTools.Integrations.SoftCerealCore;
using AlgoritmoDevTools.Tools.CommandsMaker.Dialogs;
using AlgoritmoDevTools.Tools.CommandsMaker.Services;

namespace AlgoritmoDevTools.Shell;

/// <summary>
/// Copia al portapapeles un comando de migración pedido desde el menú contextual del explorador,
/// sin abrir la ventana del Shell.
///
/// Acá no se confirma nada ni se avisa el resultado, al revés que en
/// <see cref="PerfilesSinVentana"/>: copiar al portapapeles no toca el proyecto ni la base, y el
/// comando ya queda listo para pegar. Las únicas ventanas que aparecen son la que pide el nombre
/// de elegir dominio y los errores.
///
/// <para>
/// Cuando lo lanza la extensión de Visual Studio (variable <see cref="MenuContextualComandos.VariableDeRespuesta"/>),
/// el resultado va además por la salida estándar —<c>OK</c> o <c>ERROR</c> en la primera línea y el comando o el
/// mensaje después— y los errores no abren ventana: la extensión copia el comando ella misma y muestra el error
/// dentro de Visual Studio. Un cartel de este proceso quedaría detrás del IDE, sin foco, y el usuario pegaría el
/// comando anterior creyendo que es el nuevo.
/// </para>
/// </summary>
internal static class ComandosSinVentana
{
    private const string TITULO = "Commands Maker";

    /// <summary>Mismo storage que usa <c>CommandsMakerTool</c>: los dominios son los mismos.</summary>
    private static DomainRepository AbrirRepositorio() => new(new ToolStorage("CommandsMaker"));

    /// <summary>
    /// El nombre no se pregunta: va el sugerido, que es una marca temporal
    /// (<c>[Cereales].MIG20261001-143052</c>) y ya es única y ordenable. Preguntarlo sólo agregaba
    /// una ventana para aceptar lo que el campo venía proponiendo. Si hace falta otro nombre, está
    /// la pantalla del Commands Maker, donde el campo se edita.
    /// </summary>
    public static void Add(string dominio)
        => Copiar(
            () => GeneradorDeComandos.AddMigration(dominio, GeneradorDeComandos.NombreDeMigracionSugerido(dominio)),
            dominio);

    public static void Remove(string dominio)
        => Copiar(() => GeneradorDeComandos.RemoveMigration(dominio), dominio);

    public static void Update(string dominio)
        => Copiar(() => GeneradorDeComandos.UpdateDatabase(dominio), dominio);

    /// <summary>
    /// Cambia el dominio activo del menú. Es el primer paso del flujo: con 16 ítems de presupuesto
    /// no hay forma de listar los 13 dominios por 3 comandos, así que el menú trabaja sobre uno y
    /// esto es lo que lo cambia.
    /// </summary>
    public static void Elegir()
    {
        var repositorio = AbrirRepositorio();
        var dominios = repositorio.GetAll();

        if (dominios.Count == 0)
        {
            MessageBox.Show("No hay dominios cargados. Agregá al menos uno en la pantalla del Commands Maker.",
                TITULO, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Encima de todo: lanzado desde Visual Studio, el diálogo nace sin foco y quedaría detrás del IDE.
        using var dialogo = new ElegirDominioDialog(dominios, repositorio.GetUltimoDominio()) { TopMost = true };
        if (dialogo.ShowDialog() != DialogResult.OK) return;

        // Elegir no ejecuta ningún comando: deja el dominio activo y reescribe el menú, para que
        // los tres comandos de abajo pasen a ser los de ese dominio.
        repositorio.RegistrarUso(dialogo.Dominio);
        MenuContextualComandos.Sincronizar(repositorio.GetAll(), repositorio.GetRecientes());
    }

    /// <summary>
    /// Deja el comando en el portapapeles y recuerda el dominio, para que el menú lo muestre
    /// arriba de todo la próxima vez.
    ///
    /// El éxito no se avisa, igual que en la conversión a Markdown: el comando ya está en el
    /// portapapeles y el siguiente paso es pegarlo, así que un cartel sólo agrega un clic. Sí se
    /// avisa el error, que de otro modo pasaría desapercibido y dejaría pegar el comando anterior
    /// creyendo que es el nuevo.
    /// </summary>
    private static void Copiar(Func<string> armar, string dominio)
    {
        string comando;
        try
        {
            // Sin perfil activo el generador no tiene conexión: el error se muestra en lugar de copiar algo inútil.
            comando = armar();
        }
        catch (Exception ex)
        {
            Fallar($"No se pudo armar el comando:\n\n{ex.Message}");
            return;
        }

        var paraLaExtension = LaPideLaExtension;
        if (paraLaExtension)
        {
            Responder("OK", comando);
        }

        try
        {
            // copy: true es lo que deja el texto en el portapapeles DESPUÉS de que este proceso
            // termina. Sin eso, el comando se perdería al salir, que es lo que pasa siempre acá:
            // el exe arranca, copia y se cierra enseguida. Los reintentos cubren al portapapeles
            // tomado por otro proceso (Visual Studio lo abre seguido), que de otro modo falla al primer intento.
            Clipboard.SetDataObject(comando, copy: true, retryTimes: 10, retryDelay: 100);
        }
        catch (Exception ex) when (!paraLaExtension)
        {
            Fallar($"No se pudo copiar el comando:\n\n{ex.Message}");
            return;
        }
        catch (Exception)
        {
            // La extensión ya tiene el comando por la salida estándar y lo copia ella.
        }

        try
        {
            var repositorio = AbrirRepositorio();
            repositorio.RegistrarUso(dominio);
            MenuContextualComandos.Sincronizar(repositorio.GetAll(), repositorio.GetRecientes());
        }
        catch (Exception)
        {
            // Recordar el dominio es un extra: el comando ya está copiado.
        }
    }

    private static bool LaPideLaExtension =>
        Environment.GetEnvironmentVariable(MenuContextualComandos.VariableDeRespuesta) == MenuContextualComandos.RespuestaPorSalida;

    private static void Fallar(string mensaje)
    {
        if (LaPideLaExtension)
        {
            Responder("ERROR", mensaje);
            return;
        }
        MessageBox.Show(mensaje, TITULO, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    /// <summary>
    /// Escribe la respuesta en la salida estándar. Se abre el flujo crudo en UTF-8 y no se usa <c>Console.Out</c>:
    /// el proceso no tiene consola y la página de códigos de la consola rompería los acentos del mensaje.
    /// </summary>
    private static void Responder(string estado, string texto)
    {
        try
        {
            using var salida = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            salida.Write($"{estado}\n{texto}");
        }
        catch (Exception)
        {
            // Sin salida estándar no hay a quién responder: el portapapeles sigue siendo el camino.
        }
    }
}
