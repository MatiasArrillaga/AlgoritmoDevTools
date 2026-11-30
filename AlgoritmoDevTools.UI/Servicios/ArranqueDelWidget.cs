using System.Diagnostics;
using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.UI.Servicios;

/// <summary>
/// Si el widget de bandeja arranca con la sesión de Windows.
///
/// Lo que queda residente es el widget y no la ventana: al iniciar sesión deja el ícono en la
/// bandeja, con los secretos y los comandos a mano, sin abrir nada. Abrir la ventana entera en cada
/// arranque sería imponerse sobre lo que el usuario vino a hacer.
///
/// Existe para que el nombre de la entrada, el verbo y el del mutex vivan en un solo lugar: los
/// usan los dos extremos, esta pantalla para saber si hay un widget y para levantarlo, y el widget
/// al nacer para asegurarse de ser uno solo.
///
/// El verbo lo pasa el Shell, que es el que conoce su propia línea de comandos.
/// </summary>
public sealed class ArranqueDelWidget
{
    /// <summary>Nombre de la entrada en la clave Run. No cambiarlo: es lo que la identifica.</summary>
    private const string NombreEnElArranque = "AlgoritmoDevTools.Widget";

    /// <summary>
    /// El mutex con el que el widget se asegura de ser uno solo. Es global al usuario y no a la
    /// sesión: dos widgets serían dos íconos haciendo lo mismo.
    ///
    /// Vive acá, al lado del nombre del arranque, porque lo usan los dos extremos: el widget al
    /// nacer y esta pantalla para saber si ya hay uno.
    /// </summary>
    public const string MutexDeInstanciaUnica = "AlgoritmoDevTools.Widget.InstanciaUnica";

    /// <summary>Evento con nombre que el widget escucha para cerrarse solo (ver <see cref="CerrarParaActualizar"/>).</summary>
    public const string EventoDeCierre = "AlgoritmoDevTools.Widget.Cerrar";

    private readonly string _verbo;

    public ArranqueDelWidget(string verbo) => _verbo = verbo;

    /// <summary>
    /// Mira también que apunte al ejecutable que está corriendo: publicado en otra carpeta, la
    /// entrada vieja sigue levantando el binario anterior, y conviene mostrarlo apagado para que
    /// al prenderlo se regenere.
    /// </summary>
    public bool EstaActivado() => ArranqueConWindows.EstaActivado(NombreEnElArranque);

    /// <summary>Devuelve null si salió bien, o el mensaje de error.</summary>
    public string? Activar() => ArranqueConWindows.TryActivar(NombreEnElArranque, _verbo);

    /// <summary>Devuelve null si salió bien, o el mensaje de error.</summary>
    public string? Desactivar() => ArranqueConWindows.TryDesactivar(NombreEnElArranque);

    /// <summary>
    /// Si ya hay un widget corriendo. Se pregunta por el mutex y no por los procesos: el mismo
    /// ejecutable corre también esta ventana y los verbos del menú contextual, así que encontrar un
    /// proceso con ese nombre no dice nada.
    /// </summary>
    public static bool EstaCorriendo()
    {
        if (!Mutex.TryOpenExisting(MutexDeInstanciaUnica, out var mutex)) return false;

        mutex.Dispose();
        return true;
    }

    /// <summary>
    /// Cierra el widget que esté corriendo y espera a que suelte su mutex. Devuelve true si había uno, para que quien
    /// llama lo vuelva a levantar.
    ///
    /// Existe por la actualización: el widget sigue corriendo del ejecutable que la actualización renombró a
    /// <c>.anterior</c>, y mientras viva ese archivo no se puede borrar —y el widget sigue siendo la versión vieja—.
    /// Se le pide que se cierre con <see cref="EventoDeCierre"/>, que es como salir desde su menú: saca el ícono de
    /// la bandeja. Un widget de antes de este evento no lo escucha; a ése se lo termina (ver
    /// <see cref="TerminarWidgetsSinEvento"/>).
    /// </summary>
    public static bool CerrarParaActualizar(TimeSpan espera)
    {
        if (!EstaCorriendo()) return false;

        if (EventWaitHandle.TryOpenExisting(EventoDeCierre, out var aviso))
        {
            using (aviso)
            {
                aviso.Set();
            }
        }
        else
        {
            TerminarWidgetsSinEvento();
        }

        var limite = DateTime.UtcNow + espera;
        while (EstaCorriendo() && DateTime.UtcNow < limite)
        {
            Thread.Sleep(100);
        }
        return true;
    }

    /// <summary>
    /// Termina el widget de una versión que no escucha <see cref="EventoDeCierre"/> (hasta la 1.3.1). Se lo reconoce
    /// por descarte: un proceso del mismo ejecutable, que no es éste, arrancó antes y no tiene ventana —la ventana
    /// principal y la barra del entorno sí tienen; los verbos del menú contextual duran un instante—. No se puede
    /// distinguir por la ruta: Windows sigue informando la del arranque aunque el archivo se haya renombrado.
    /// Al terminarlo, su ícono puede quedar en la bandeja hasta que se pase el mouse por encima.
    /// </summary>
    private static void TerminarWidgetsSinEvento()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;

        using var actual = Process.GetCurrentProcess();
        foreach (var proceso in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using (proceso)
            {
                try
                {
                    if (proceso.Id == actual.Id || proceso.StartTime >= actual.StartTime || proceso.MainWindowHandle != IntPtr.Zero)
                    {
                        continue;
                    }
                    proceso.Kill();
                    proceso.WaitForExit(5000);
                }
                catch (Exception)
                {
                    // Ya terminó o no es nuestro para terminarlo: el viejo queda en la carpeta hasta otro arranque.
                }
            }
        }
    }

    /// <summary>
    /// Levanta el widget. Devuelve null si salió bien, o el mensaje de error.
    ///
    /// Arranca el mismo ejecutable con su verbo: es un proceso aparte a propósito, para que cerrar
    /// esta ventana no se lleve puesto el ícono de la bandeja.
    /// </summary>
    public string? Lanzar()
    {
        var exe = ShellIntegration.RutaDelEjecutable();
        if (exe is null) return "no se pudo determinar la ruta del ejecutable.";

        try
        {
            Process.Start(new ProcessStartInfo(exe, _verbo) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
