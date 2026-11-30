using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace AlgoritmoDevTools.UI.Componentes;

/// <summary>Elige un valor de una lista, mostrado como texto que despliega las opciones (no como un combo).</summary>
public partial class Desplegable
{
    /// <summary>Opciones en el orden en que se muestran: el valor y el texto de cada una.</summary>
    [Parameter, EditorRequired]
    public IEnumerable<(string Valor, string Texto)> Opciones { get; set; } = [];

    [Parameter]
    public string? Valor { get; set; }

    [Parameter]
    public EventCallback<string> ValorChanged { get; set; }

    [Parameter]
    public bool Deshabilitado { get; set; }

    [Parameter]
    public string? Titulo { get; set; }

    private bool _abierto;

    /// <summary>El texto del valor actual; si no está en la lista, el valor tal cual.</summary>
    private string TextoActual => Opciones.FirstOrDefault(o => o.Valor == Valor).Texto ?? Valor ?? string.Empty;

    private void Alternar() => _abierto = !_abierto && !Deshabilitado;

    private void Cerrar() => _abierto = false;

    private async Task Elegir(string valor)
    {
        _abierto = false;
        if (valor != Valor)
        {
            Valor = valor;
            await ValorChanged.InvokeAsync(valor);
        }
    }

    private void AlTeclear(KeyboardEventArgs e)
    {
        if (e.Key == "Escape")
        {
            _abierto = false;
        }
    }
}
