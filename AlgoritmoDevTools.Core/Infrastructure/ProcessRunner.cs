using System.Diagnostics;
using System.Text;

namespace AlgoritmoDevTools.Core.Infrastructure;

/// <summary>
/// Wrapper para ejecutar procesos externos (powershell, dotnet, etc.) capturando stdout/stderr en UTF-8.
/// Soporta cancelación vía <see cref="CancellationToken"/>: mata el proceso si se cancela.
/// </summary>
public static class ProcessRunner
{
    public static string RunPowerShell(string command, string? workingDirectory = null, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = $"-NoProfile -Command \"{command}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? AppContext.BaseDirectory
        };

        return Execute(psi, stdIn: null, cancellationToken);
    }

    public static string RunDotnet(string arguments, string? stdIn = null, string? workingDirectory = null, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = arguments,
            RedirectStandardInput = stdIn is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? AppContext.BaseDirectory
        };
        psi.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

        return Execute(psi, stdIn, cancellationToken);
    }

    /// <summary>
    /// Lo que devolvió un proceso, sin interpretarlo.
    /// </summary>
    public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

    /// <summary>
    /// Corre un ejecutable y devuelve su salida <b>sin tirar por el código de salida</b>.
    ///
    /// Existe porque <see cref="RunPowerShell"/> y <see cref="RunDotnet"/> convierten cualquier
    /// ExitCode distinto de cero en excepción, y hay herramientas —powercfg, docker, wsl— que
    /// devuelven códigos no-cero que no son errores sino respuestas. Para esas, la excepción tapa
    /// el dato.
    ///
    /// No reemplaza a los otros dos: ellos siguen tirando, que es de lo que dependen las
    /// herramientas que ya los usan.
    /// </summary>
    public static ProcessResult RunProcess(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? AppContext.BaseDirectory
        };

        // Por lista y no concatenando: así una ruta con espacios no necesita comillas ni escapes, y
        // nada de lo que se pasa se reinterpreta por el camino.
        foreach (var argumento in arguments) psi.ArgumentList.Add(argumento);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"No se pudo iniciar '{fileName}'.");

        using var _ = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch { /* ya termino o no se puede matar */ }
        });

        // Los dos pipes se leen en paralelo y antes de esperar: si uno se llena, el proceso se
        // bloquea escribiendo y la espera no termina nunca.
        var salida = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errores = process.StandardError.ReadToEndAsync(cancellationToken);

        process.WaitForExit();
        cancellationToken.ThrowIfCancellationRequested();

        return new ProcessResult(process.ExitCode, salida.Result, errores.Result);
    }

    /// <summary>
    /// Corre un ejecutable entregando su salida <b>línea por línea mientras se produce</b>, para
    /// procesos que tardan minutos (migraciones, aprovisionamiento) y cuya salida hay que ver en vivo.
    /// stdout y stderr se leen en paralelo; el segundo argumento del callback dice si la línea vino
    /// de stderr. No tira por el código de salida: lo devuelve en <see cref="ProcessResult"/>.
    /// Al cancelar mata el árbol entero y relanza <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <param name="stdIn">Texto que se escribe en la entrada estándar y se cierra. Es el canal para
    /// datos sensibles: lo que va por argumentos queda visible en la línea de comandos del proceso.</param>
    public static async Task<ProcessResult> RunStreamingAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory,
        Action<string, bool>? alRecibirLinea,
        string? stdIn = null,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? AppContext.BaseDirectory
        };
        foreach (var argumento in arguments) psi.ArgumentList.Add(argumento);

        var salida = new StringBuilder();
        var errores = new StringBuilder();
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (salida) salida.AppendLine(e.Data);
            alRecibirLinea?.Invoke(e.Data, false);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (errores) errores.AppendLine(e.Data);
            alRecibirLinea?.Invoke(e.Data, true);
        };

        if (!process.Start())
        {
            throw new InvalidOperationException($"No se pudo iniciar '{fileName}'.");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            // Sin escritura, la entrada se cierra igual: un script que lea stdin no queda esperando.
            if (!string.IsNullOrEmpty(stdIn))
            {
                await process.StandardInput.WriteAsync(stdIn);
            }
            process.StandardInput.Close();
        }
        catch (IOException) { /* el proceso terminó antes de leer la entrada */ }

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch { /* ya terminó o no se puede matar */ }
            throw;
        }

        // WaitForExitAsync espera también el fin de los eventos de lectura asíncrona.
        process.WaitForExit();
        string textoSalida, textoErrores;
        lock (salida) textoSalida = salida.ToString();
        lock (errores) textoErrores = errores.ToString();
        return new ProcessResult(process.ExitCode, textoSalida, textoErrores);
    }

    private static string Execute(ProcessStartInfo psi, string? stdIn, CancellationToken cancellationToken)
    {
        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"No se pudo iniciar '{psi.FileName}'.");

        using var _ = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch { /* proceso ya terminó o no se puede matar */ }
        });

        if (!string.IsNullOrEmpty(stdIn))
        {
            try
            {
                process.StandardInput.Write(stdIn);
                process.StandardInput.Close();
            }
            catch { /* puede haber sido matado mientras escribíamos */ }
        }

        string output = string.Empty;
        string error = string.Empty;
        try
        {
            output = process.StandardOutput.ReadToEnd();
            error = process.StandardError.ReadToEnd();
        }
        catch when (cancellationToken.IsCancellationRequested) { /* ignorar */ }

        process.WaitForExit();

        cancellationToken.ThrowIfCancellationRequested();

        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? output : error);

        return output;
    }
}
