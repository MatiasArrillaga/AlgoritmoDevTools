using AlgoritmoDevTools.Core.Theming;
using AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

namespace AlgoritmoDevTools.Tools.Perfiles.Dialogs;

/// <summary>Elige un perfil de desarrollo desde el menú del explorador o el widget, sin abrir la ventana principal.</summary>
public sealed class ElegirPerfilDialog : Form
{
    private readonly ListBox _lista = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Button _usar = new() { Text = "Usar", DialogResult = DialogResult.OK, AutoSize = true };
    private readonly Button _cancelar = new() { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };

    public ElegirPerfilDialog(IReadOnlyList<PerfilDeDesarrollo> perfiles)
    {
        Text = "Elegir perfil de desarrollo";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(480, 280);
        AcceptButton = _usar;
        CancelButton = _cancelar;

        var configurados = perfiles.Where(p => p.Estado == EstadoDelPerfil.Configurado).ToList();
        _lista.DisplayMember = nameof(PerfilDeDesarrollo.Nombre);
        _lista.Format += (_, e) => e.Value = e.ListItem is PerfilDeDesarrollo p
            ? $"{(p.Activo ? "● " : "   ")}{Services.MenuContextualPerfiles.TextoDePerfil(p)}"
            : e.Value;
        _lista.DataSource = configurados;
        _lista.SelectedItem = configurados.FirstOrDefault(p => p.Activo);
        _lista.DoubleClick += (_, _) => AceptarSiHayElegido();
        _usar.Enabled = configurados.Count > 0;

        var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
        botones.Controls.Add(_cancelar);
        botones.Controls.Add(_usar);
        Controls.Add(_lista);
        Controls.Add(botones);
        ServicioDeTemas.Instancia.AplicarA(this);
    }

    /// <summary>Perfil elegido. Sólo tiene valor cuando el diálogo devuelve OK.</summary>
    public PerfilDeDesarrollo? Perfil => _lista.SelectedItem as PerfilDeDesarrollo;

    private void AceptarSiHayElegido()
    {
        if (Perfil is not null)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
