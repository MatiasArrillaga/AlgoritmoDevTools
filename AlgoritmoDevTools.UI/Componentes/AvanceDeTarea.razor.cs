using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;
using AlgoritmoDevTools.UI.Servicios;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AlgoritmoDevTools.UI.Componentes;

/// <summary>Muestra el avance de <see cref="TareaDePerfiles"/> y se redibuja solo a medida que lee el log.</summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public partial class AvanceDeTarea : IDisposable
{
    [Inject]
    private TareaDePerfiles Tarea { get; set; } = default!;

    [Inject]
    private BarraDeEstado Barra { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    private async Task Copiar(ErrorDeMigracion error)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", error.ParaCopiar());
            Barra.Informar("Error copiado al portapapeles.", "estado-exito");
        }
        catch (Exception)
        {
            Barra.Informar("No se pudo copiar: el error completo está en la salida de dev.ps1.", "estado-advertencia");
        }
    }

    /// <summary>Retoma el 31 desde el dominio que recibe. Sin esto, el botón no aparece.</summary>
    [Parameter]
    public EventCallback<string> AlRetomar { get; set; }

    [Parameter]
    public bool Deshabilitado { get; set; }

    private string ClaseDeLaBarra => Tarea.Corriendo
        ? Tarea.Porcentaje is null ? "indeterminada" : string.Empty
        : Tarea.Codigo == 0 ? "exito" : Tarea.Detenida ? string.Empty : "error";

    protected override void OnInitialized() => Tarea.Cambio += AlCambiar;

    private void AlCambiar(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    public void Dispose() => Tarea.Cambio -= AlCambiar;
}
