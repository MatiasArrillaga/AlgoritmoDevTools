using AlgoritmoDevTools.UI.Servicios;

namespace AlgoritmoDevTools.Shell;

/// <summary>
/// Notificación de Windows con un ícono de bandeja efímero: Windows 10/11 muestra el globo como notificación del
/// sistema. El ícono se crea para cada aviso y se descarta al cerrarse, así no queda nada en la bandeja.
/// </summary>
public sealed class NotificacionesDeEscritorio(Form ventana) : INotificacionesDeEscritorio
{
    private static readonly TimeSpan Vida = TimeSpan.FromSeconds(15);

    public void Mostrar(string titulo, string texto, bool esError)
    {
        if (ventana.IsDisposed)
        {
            return;
        }
        if (ventana.InvokeRequired)
        {
            ventana.BeginInvoke(() => Mostrar(titulo, texto, esError));
            return;
        }
        // Mirando DevTools, la pastilla y la barra de estado alcanzan.
        if (Form.ActiveForm == ventana && ventana.WindowState != FormWindowState.Minimized)
        {
            return;
        }

        var icono = new NotifyIcon
        {
            Icon = ventana.Icon ?? SystemIcons.Application,
            Text = "Algoritmo DevTools",
            Visible = true
        };
        var temporizador = new System.Windows.Forms.Timer { Interval = (int)Vida.TotalMilliseconds };

        void Descartar()
        {
            temporizador.Stop();
            temporizador.Dispose();
            icono.Visible = false;
            icono.Dispose();
        }

        icono.BalloonTipClicked += (_, _) =>
        {
            if (ventana.WindowState == FormWindowState.Minimized)
            {
                ventana.WindowState = FormWindowState.Normal;
            }
            ventana.Activate();
            Descartar();
        };
        icono.BalloonTipClosed += (_, _) => Descartar();
        temporizador.Tick += (_, _) => Descartar();
        temporizador.Start();

        // El globo corta los textos largos: el detalle completo queda en la pantalla.
        icono.ShowBalloonTip((int)Vida.TotalMilliseconds, titulo, texto.Length > 240 ? texto[..240] + "…" : texto,
            esError ? ToolTipIcon.Error : ToolTipIcon.Info);
    }
}
