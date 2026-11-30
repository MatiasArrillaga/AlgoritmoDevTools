namespace AlgoritmoDevTools.UI.Servicios;

/// <summary>
/// Notificación de Windows para lo que termina mientras el usuario está en otra aplicación (una migración, una
/// restauración). La implementa el Shell; la interfaz HTML no puede mostrar nada fuera de su ventana.
/// </summary>
public interface INotificacionesDeEscritorio
{
    /// <summary>
    /// Muestra la notificación sólo si DevTools no es la ventana activa: si el usuario la está mirando, alcanza con la
    /// pastilla y la barra de estado. Un clic en la notificación trae DevTools al frente.
    /// </summary>
    void Mostrar(string titulo, string texto, bool esError);
}
