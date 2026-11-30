using System.Text;

using AlgoritmoDevTools.Core.Infrastructure;

namespace AlgoritmoDevTools.UI.Servicios;

/// <summary>
/// Acumula la salida de un proceso largo (dev.ps1 db 30/31, adopt, verify) y repinta la página mientras llega,
/// sin repintar por cada línea.
/// </summary>
public sealed class SalidaEnVivo(Func<Task> refrescar)
{
    private static readonly TimeSpan IntervaloDeRepintado = TimeSpan.FromMilliseconds(150);
    private readonly StringBuilder _texto = new();
    private DateTime _ultimoRepintado = DateTime.MinValue;

    public bool Corriendo { get; private set; }

    public int? CodigoDeSalida { get; private set; }

    public string Texto
    {
        get
        {
            lock (_texto)
            {
                return _texto.ToString();
            }
        }
    }

    /// <param name="esError">La línea vino de stderr: se marca para distinguirla en la salida.</param>
    public void Recibir(string linea, bool esError)
    {
        if (esError && string.IsNullOrWhiteSpace(linea))
        {
            return;
        }
        lock (_texto)
        {
            _texto.AppendLine(esError ? $"! {linea}" : linea);
        }
        if (DateTime.UtcNow - _ultimoRepintado > IntervaloDeRepintado)
        {
            _ultimoRepintado = DateTime.UtcNow;
            _ = refrescar();
        }
    }

    /// <summary>Reemplaza lo acumulado: así una tarea leída de un log sigue en esta salida (por ejemplo, con la verificación).</summary>
    public void Reemplazar(string texto)
    {
        lock (_texto)
        {
            _texto.Clear().Append(texto);
        }
    }

    /// <summary>Corre la acción mostrando su salida; devuelve el resultado o null si no se pudo iniciar.</summary>
    /// <param name="continuar">Agrega la salida a la anterior en lugar de reemplazarla, para encadenar pasos.</param>
    public async Task<ProcessRunner.ProcessResult?> Ejecutar(Func<Action<string, bool>, Task<ProcessRunner.ProcessResult>> accion, bool continuar = false)
    {
        lock (_texto)
        {
            if (continuar)
            {
                _texto.AppendLine();
            }
            else
            {
                _texto.Clear();
            }
        }
        CodigoDeSalida = null;
        Corriendo = true;
        await refrescar();
        try
        {
            var resultado = await accion(Recibir);
            CodigoDeSalida = resultado.ExitCode;
            Recibir(resultado.ExitCode == 0 ? "— Terminó correctamente." : $"— Terminó con error (código {resultado.ExitCode}).", false);
            return resultado;
        }
        catch (Exception ex)
        {
            CodigoDeSalida = -1;
            Recibir($"— No se pudo ejecutar: {ex.Message}", true);
            return null;
        }
        finally
        {
            Corriendo = false;
            await refrescar();
        }
    }
}
