using System.Windows;

namespace AlgoritmoDevTools.Integrations.VisualStudio;

/// <summary>
/// Escribe en el portapapeles desde la extensión. El portapapeles de WPF exige un hilo STA, y los comandos corren en
/// el grupo de hilos: por eso se abre uno propio. Reintenta porque Visual Studio lo tiene tomado seguido.
/// </summary>
internal static class Portapapeles
{
    private const int Intentos = 10;
    private static readonly TimeSpan EntreIntentos = TimeSpan.FromMilliseconds(100);

    /// <summary>Devuelve null si quedó copiado, o el motivo si no.</summary>
    public static Task<string?> CopiarAsync(string texto)
    {
        var resultado = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var hilo = new Thread(() =>
        {
            for (var intento = 1; ; intento++)
            {
                try
                {
                    // copy: true deja el texto disponible aunque el proceso de la extensión se recicle.
                    Clipboard.SetDataObject(texto, copy: true);
                    resultado.SetResult(null);
                    return;
                }
                catch (Exception) when (intento < Intentos)
                {
                    Thread.Sleep(EntreIntentos);
                }
                catch (Exception ex)
                {
                    resultado.SetResult(ex.Message);
                    return;
                }
            }
        })
        {
            IsBackground = true
        };
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        return resultado.Task;
    }
}
