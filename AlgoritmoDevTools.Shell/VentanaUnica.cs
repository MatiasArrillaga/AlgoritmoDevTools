using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AlgoritmoDevTools.Shell;

/// <summary>
/// Una sola ventana principal de DevTools por usuario. Abrirla de nuevo (widget, acceso directo, menú de inicio) trae
/// al frente la que ya está abierta en lugar de abrir otra: dos ventanas comparten la configuración, las tareas
/// desacopladas y el estado del entorno, y se pisarían.
/// </summary>
/// <remarks>
/// En desarrollo (compilación Debug o con el depurador enganchado) no aplica: tiene que poder correr al lado del
/// DevTools instalado, y una segunda copia desde Visual Studio es lo normal mientras se lo prueba. Tampoco toma el
/// mutex, así que no bloquea ni trae al frente al instalado.
/// </remarks>
internal static class VentanaUnica
{
    private const string NombreDelMutex = "AlgoritmoDevTools.Ventana.InstanciaUnica";
    private const string NombreDelAviso = "AlgoritmoDevTools.Ventana.TraerAlFrente";

    /// <summary>
    /// Después de actualizar, la versión nueva arranca mientras la anterior todavía se cierra y tiene el mutex:
    /// esa espera evita que la nueva crea que ya hay otra abierta y se vaya sin abrir nada.
    /// </summary>
    private static readonly TimeSpan EsperaTrasActualizar = TimeSpan.FromSeconds(30);

    private const int AsfwCualquiera = -1;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    private static bool EsDesarrollo
    {
        get
        {
#if DEBUG
            return true;
#else
            return Debugger.IsAttached;
#endif
        }
    }

    /// <summary>Corre la ventana principal, o trae al frente la que ya corre y sale.</summary>
    /// <param name="trasActualizar">El arranque viene del actualizador: se espera a que la versión anterior suelte la ventana.</param>
    public static void Ejecutar(Func<Form> crear, bool trasActualizar = false)
    {
        if (EsDesarrollo)
        {
            Application.Run(crear());
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, NombreDelMutex, out var esLaPrimera);
        if (!esLaPrimera && !(trasActualizar && Tomar(mutex)))
        {
            TraerLaQueCorre();
            return;
        }

        using var aviso = new EventWaitHandle(false, EventResetMode.AutoReset, NombreDelAviso);
        var ventana = crear();
        var espera = ThreadPool.RegisterWaitForSingleObject(aviso, (_, _) => TraerAlFrente(ventana), null, Timeout.Infinite, executeOnlyOnce: false);
        try
        {
            Application.Run(ventana);
        }
        finally
        {
            espera.Unregister(null);
            // Se suelta recién al cerrar la ventana: mientras está abierta tiene que seguir tomado para que el
            // próximo intento la vea.
            mutex.ReleaseMutex();
        }
    }

    private static bool Tomar(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(EsperaTrasActualizar);
        }
        catch (AbandonedMutexException)
        {
            // La versión anterior terminó sin soltarlo: queda tomado por este proceso igual.
            return true;
        }
    }

    /// <summary>
    /// Le avisa a la ventana abierta que se muestre. Este proceso es el que el usuario acaba de lanzar, así que es
    /// él quien puede ceder el primer plano: sin eso Windows sólo haría titilar el botón de la barra de tareas.
    /// </summary>
    private static void TraerLaQueCorre()
    {
        AllowSetForegroundWindow(AsfwCualquiera);
        if (EventWaitHandle.TryOpenExisting(NombreDelAviso, out var aviso))
        {
            using (aviso)
            {
                aviso.Set();
            }
        }
    }

    private static void TraerAlFrente(Form ventana)
    {
        if (ventana.IsDisposed || !ventana.IsHandleCreated) return;
        ventana.BeginInvoke(() =>
        {
            if (ventana.WindowState == FormWindowState.Minimized)
            {
                ventana.WindowState = FormWindowState.Normal;
            }
            ventana.Show();
            ventana.Activate();
            ventana.BringToFront();
        });
    }
}
