using System.Text.Json;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>
/// Lee <c>Utils/DomainCatalog/catalog.json</c>, el inventario de dominios, servicios y contextos de
/// migración que comparten <c>dev.ps1</c>, los scripts 30/31 y el preparador de Tye.
/// </summary>
public sealed class LectorDeCatalogo
{
    private readonly JsonElement _raiz;

    public LectorDeCatalogo(string rutaDelCatalogo) : this(Raiz(File.ReadAllText(rutaDelCatalogo)))
    {
    }

    private LectorDeCatalogo(JsonElement raiz) => _raiz = raiz;

    public static LectorDeCatalogo DesdeTexto(string json) => new(Raiz(json));

    private static JsonElement Raiz(string json)
    {
        using var documento = JsonDocument.Parse(json);
        return documento.RootElement.Clone();
    }

    public IReadOnlyList<DominioDelCatalogo> Dominios() =>
        Arreglo("domains")
            .Select(d => new DominioDelCatalogo(
                Texto(d, "name")!,
                Texto(d, "code")!,
                Texto(d, "sqlSchema") ?? string.Empty,
                d.TryGetProperty("optional", out var opcional) && opcional.ValueKind == JsonValueKind.True,
                d.TryGetProperty("contexts", out var contextos) && contextos.ValueKind == JsonValueKind.Array
                    ? contextos.EnumerateArray().Select(c => c.GetString()!).ToList()
                    : []))
            .ToList();

    /// <summary>Contextos de migración en el orden en que los aplican los scripts 30/31.</summary>
    public IReadOnlyList<ContextoDeMigracion> Migraciones()
    {
        var codigos = Dominios().ToDictionary(d => d.Nombre, d => d.Codigo, StringComparer.OrdinalIgnoreCase);
        return Arreglo("migrations")
            .Select((m, indice) =>
            {
                var dominio = Texto(m, "domain")!;
                return new ContextoDeMigracion(
                    dominio,
                    codigos.GetValueOrDefault(dominio, dominio),
                    Texto(m, "context")!,
                    $"./Microservicios/{dominio}/Algoritmo.{dominio}.Infrastructure",
                    m.TryGetProperty("manual", out var manual) && manual.ValueKind == JsonValueKind.True,
                    indice);
            })
            .ToList();
    }

    public IReadOnlyList<ServicioDelCatalogo> Servicios() =>
        Arreglo("services")
            .Select(s => new ServicioDelCatalogo(
                Texto(s, "id")!,
                Texto(s, "appId") ?? Texto(s, "id")!,
                Texto(s, "domain"),
                Texto(s, "kind") ?? string.Empty,
                s.TryGetProperty("default", out var porDefecto) && porDefecto.ValueKind == JsonValueKind.True))
            .ToList();

    private IEnumerable<JsonElement> Arreglo(string propiedad) =>
        _raiz.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.Array ? valor.EnumerateArray() : [];

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
}
