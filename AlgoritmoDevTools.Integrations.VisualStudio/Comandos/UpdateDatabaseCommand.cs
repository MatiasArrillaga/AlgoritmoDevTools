using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;

namespace AlgoritmoDevTools.Integrations.VisualStudio.Comandos;

/// <summary>Deja en el portapapeles un <c>./ef.ps1 database update</c> para el dominio activo.</summary>
[VisualStudioContribution]
internal sealed class UpdateDatabaseCommand : ComandoDeMigracion
{
    public UpdateDatabaseCommand(VisualStudioExtensibility extensibility) : base(extensibility) { }

    public override CommandConfiguration CommandConfiguration => new("database update");

    protected override string Nombre => "database update";

    protected override string Verbo => VerbosDelShell.Update;
}
