using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;

namespace AlgoritmoDevTools.Integrations.VisualStudio.Comandos;

/// <summary>Deja en el portapapeles un <c>./ef.ps1 migrations remove</c> para el dominio activo.</summary>
[VisualStudioContribution]
internal sealed class RemoveMigrationCommand : ComandoDeMigracion
{
    public RemoveMigrationCommand(VisualStudioExtensibility extensibility) : base(extensibility) { }

    public override CommandConfiguration CommandConfiguration => new("migrations remove");

    protected override string Nombre => "migrations remove";

    protected override string Verbo => VerbosDelShell.Remove;
}
