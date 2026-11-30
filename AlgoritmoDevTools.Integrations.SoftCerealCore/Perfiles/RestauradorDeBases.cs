using Microsoft.Data.SqlClient;

namespace AlgoritmoDevTools.Integrations.SoftCerealCore.Perfiles;

/// <summary>Un archivo dentro del backup, según <c>RESTORE FILELISTONLY</c>.</summary>
/// <param name="Logico">Nombre lógico (el que pide MOVE y SHRINKFILE), por ejemplo <c>Algoritmo_log</c>.</param>
/// <param name="EsLog">Tipo L del FILELISTONLY.</param>
public sealed record ArchivoDelBackup(string Logico, bool EsLog);

/// <summary>A dónde va cada archivo del backup al restaurar.</summary>
public sealed record DestinoDeArchivo(string Logico, string Fisico, bool EsLog);

/// <summary>Qué hace falta para restaurar un .bak en el servidor de una conexión guardada.</summary>
/// <param name="Servidor">Servidor SQL de la conexión.</param>
/// <param name="Integrada">Con el usuario de Windows; si no, con <paramref name="Usuario"/> y <paramref name="Clave"/>.</param>
/// <param name="Backup">Ruta del .bak <b>tal como la ve el servicio de SQL Server</b> (en ese equipo y con permiso de lectura).</param>
/// <param name="Base">Nombre de la base a crear o reemplazar.</param>
/// <param name="Reemplazar">Pisa una base existente con el mismo nombre (RESTORE ... REPLACE).</param>
public sealed record PedidoDeRestauracion(string Servidor, bool Integrada, string? Usuario, string? Clave, string Backup, string Base, bool Reemplazar);

/// <summary>Lo resuelto antes de restaurar: a dónde va cada archivo y si la base ya existe (entonces se reemplaza).</summary>
/// <param name="Estado">state_desc de la base existente (ONLINE, RESTORING…); null si no existe.</param>
public sealed record PlanDeRestauracion(IReadOnlyList<DestinoDeArchivo> Destinos, bool Existe, string? Estado = null)
{
    /// <summary>Quedó a medio restaurar (una restauración cortada): no tiene datos utilizables y se pisa sin preguntar.</summary>
    public bool Trabada => string.Equals(Estado, "RESTORING", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Restaurar un backup como base de desarrollo, igual que el script que se usaba a mano. Acá se resuelve lo previo
/// (archivos del backup, destinos, si la base existe) y los datos para el script; la restauración en sí la corre
/// <c>restaurar-backup.ps1</c> (<see cref="LanzadorDevPs1.IniciarRestauracionDesacoplada"/>) desacoplada de
/// DevTools, como el 30 y el 31: sigue aunque se cierre la aplicación. Necesita sysadmin o dbcreator.
/// </summary>
/// <remarks>Referencia: AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md.</remarks>
public static class RestauradorDeBases
{
    /// <summary>Tamaño al que se achica el primer log y los demás, en MB (los del script manual).</summary>
    private const int MbDelPrimerLog = 512;
    private const int MbDeLosDemasLogs = 64;

    /// <summary>
    /// A dónde va cada archivo: el primer dato a <c>Base.mdf</c>, los demás a <c>Base_N.ndf</c>; el primer log a
    /// <c>Base.ldf</c> y los demás a <c>BaseN.ldf</c> (como <c>AlgoritmoDev1.ldf</c> del script manual).
    /// </summary>
    public static IReadOnlyList<DestinoDeArchivo> Destinos(IReadOnlyList<ArchivoDelBackup> archivos, string carpetaDeDatos, string carpetaDeLogs, string baseDeDatos)
    {
        var destinos = new List<DestinoDeArchivo>();
        int datos = 0, logs = 0;
        foreach (var archivo in archivos)
        {
            var nombre = archivo.EsLog
                ? (logs++ == 0 ? $"{baseDeDatos}.ldf" : $"{baseDeDatos}{logs - 1}.ldf")
                : (datos++ == 0 ? $"{baseDeDatos}.mdf" : $"{baseDeDatos}_{datos - 1}.ndf");
            destinos.Add(new DestinoDeArchivo(archivo.Logico, Path.Combine(archivo.EsLog ? carpetaDeLogs : carpetaDeDatos, nombre), archivo.EsLog));
        }
        return destinos;
    }

    /// <summary>Carpeta de backups de la instancia, para abrir ahí el diálogo: el servicio de SQL ya puede leerla.</summary>
    public static async Task<string?> CarpetaDeBackupsAsync(PedidoDeRestauracion pedido)
    {
        try
        {
            await using var conexion = await AbrirAsync(pedido, "master");
            await using var comando = new SqlCommand("SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000))", conexion);
            return await comando.ExecuteScalarAsync() as string;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Si ya hay una base con ese nombre en el servidor.</summary>
    public static async Task<bool> ExisteAsync(PedidoDeRestauracion pedido) => await EstadoAsync(pedido) is not null;

    /// <summary>Estado de la base con ese nombre (<c>ONLINE</c>, <c>RESTORING</c>…), o null si no existe.</summary>
    public static async Task<string?> EstadoAsync(PedidoDeRestauracion pedido, CancellationToken ct = default)
    {
        await using var conexion = await AbrirAsync(pedido, "master", ct);
        await using var comando = new SqlCommand("SELECT state_desc FROM sys.databases WHERE name = @base", conexion);
        comando.Parameters.AddWithValue("@base", pedido.Base);
        return await comando.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>
    /// Lo que se resuelve antes de lanzar la restauración desacoplada: los archivos del backup (<c>RESTORE
    /// FILELISTONLY</c>), a dónde va cada uno según las carpetas por defecto de la instancia, y si la base ya existe.
    /// Tira <see cref="SqlException"/> si el servidor no puede leer el backup.
    /// </summary>
    public static async Task<PlanDeRestauracion> PrepararAsync(PedidoDeRestauracion pedido, CancellationToken ct = default)
    {
        await using var conexion = await AbrirAsync(pedido, "master", ct);

        var archivos = new List<ArchivoDelBackup>();
        await using (var lista = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @disco", conexion) { CommandTimeout = 0 })
        {
            lista.Parameters.AddWithValue("@disco", pedido.Backup);
            await using var lector = await lista.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct))
            {
                archivos.Add(new ArchivoDelBackup(lector.GetString(lector.GetOrdinal("LogicalName")),
                    string.Equals(lector.GetString(lector.GetOrdinal("Type")), "L", StringComparison.OrdinalIgnoreCase)));
            }
        }

        string datos, logs;
        await using (var carpetas = new SqlCommand(
            "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000)), CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000))", conexion))
        await using (var lector = await carpetas.ExecuteReaderAsync(ct))
        {
            await lector.ReadAsync(ct);
            datos = lector.IsDBNull(0) ? string.Empty : lector.GetString(0);
            logs = lector.IsDBNull(1) ? datos : lector.GetString(1);
        }
        if (string.IsNullOrWhiteSpace(datos))
        {
            throw new InvalidOperationException("La instancia no informa su carpeta de datos por defecto (InstanceDefaultDataPath).");
        }

        string? estado;
        await using (var consulta = new SqlCommand("SELECT state_desc FROM sys.databases WHERE name = @base", conexion))
        {
            consulta.Parameters.AddWithValue("@base", pedido.Base);
            estado = await consulta.ExecuteScalarAsync(ct) as string;
        }
        var existe = estado is not null;
        var destinos = Destinos(archivos, datos, string.IsNullOrWhiteSpace(logs) ? datos : logs, pedido.Base);

        // Un archivo de destino que use otra base no se puede pisar. Uno que no use ninguna es un resto (de una
        // restauración cortada o de una base borrada sin sus archivos): RESTORE se niega a sobrescribirlo salvo con
        // REPLACE, y pisarlo es lo que corresponde.
        var enUso = new List<string>();
        await using (var usados = new SqlCommand(
            "SELECT DB_NAME(database_id) + N': ' + physical_name FROM sys.master_files WHERE physical_name IN (SELECT value FROM STRING_SPLIT(@rutas, N'|')) AND DB_NAME(database_id) <> @base",
            conexion))
        {
            usados.Parameters.AddWithValue("@rutas", string.Join('|', destinos.Select(d => d.Fisico)));
            usados.Parameters.AddWithValue("@base", pedido.Base);
            await using var lector = await usados.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct))
            {
                enUso.Add(lector.GetString(0));
            }
        }
        if (enUso.Count > 0)
        {
            throw new InvalidOperationException(
                $"Los archivos de destino los usa otra base ({string.Join("; ", enUso)}): elegí otro nombre para la base restaurada.");
        }
        return new PlanDeRestauracion(destinos, existe, estado);
    }

    /// <summary>
    /// Lo que recibe el script desacoplado por la entrada estándar, en base64: la restauración, el perfil a crear (o el
    /// existente), el servidor con el que adopt lo encuentra y el perfil al que volver. Nunca va por argumentos ni log.
    /// </summary>
    public static string DatosParaElScript(PedidoDeRestauracion pedido, PlanDeRestauracion plan, AltaDePerfil? alta,
        string? perfilExistente, string servidorDelPerfil, string? perfilAnterior) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
        {
            pedido.Servidor,
            pedido.Integrada,
            pedido.Usuario,
            Contrasena = pedido.Clave,
            pedido.Backup,
            pedido.Base,
            // Cerrar conexiones sólo si se pisa una base existente; REPLACE siempre: PrepararAsync ya comprobó que los
            // archivos de destino no los usa otra base, así que lo único que pisa son restos o la base a reemplazar.
            // Una base trabada en RESTORING no admite ALTER DATABASE: se pisa directo con REPLACE.
            CerrarConexiones = pedido.Reemplazar && plan.Existe && !plan.Trabada,
            Archivos = plan.Destinos.Select(d => new { d.Logico, d.Fisico, d.EsLog }),
            MbDelPrimerLog,
            MbDeLosDemasLogs,
            Alta = alta,
            PerfilExistente = perfilExistente,
            ServidorDelPerfil = servidorDelPerfil,
            PerfilAnterior = perfilAnterior
        })));

    private static async Task<SqlConnection> AbrirAsync(PedidoDeRestauracion pedido, string catalogo, CancellationToken ct = default)
    {
        var cadena = new SqlConnectionStringBuilder
        {
            DataSource = pedido.Servidor,
            InitialCatalog = catalogo,
            TrustServerCertificate = true,
            ConnectTimeout = 15,
            // Sin pool: al reemplazar, una conexión reciclada a la base vieja trabaría el RESTORE.
            Pooling = false
        };
        if (pedido.Integrada)
        {
            cadena.IntegratedSecurity = true;
        }
        else
        {
            cadena.UserID = pedido.Usuario;
            cadena.Password = pedido.Clave;
        }
        var conexion = new SqlConnection(cadena.ConnectionString);
        await conexion.OpenAsync(ct);
        return conexion;
    }

    /// <summary>Qué suele significar el error, para los casos conocidos de una restauración.</summary>
    public static string? Sugerir(string mensaje) => mensaje switch
    {
        _ when mensaje.Contains("Operating system error 5", StringComparison.OrdinalIgnoreCase)
            => "El servicio de SQL Server no puede leer el archivo: copialo a la carpeta de backups de la instancia (la que abre el botón de elegir).",
        _ when mensaje.Contains("Operating system error 2", StringComparison.OrdinalIgnoreCase) || mensaje.Contains("Operating system error 3", StringComparison.OrdinalIgnoreCase)
            => "El servidor no encuentra el archivo: la ruta tiene que existir en el equipo de SQL Server.",
        _ when mensaje.Contains("cannot be restored over the existing", StringComparison.OrdinalIgnoreCase)
            => "Quedaron en disco los archivos de una restauración anterior o de una base borrada: volvé a restaurar con esta versión, que los pisa si ninguna base los usa.",
        _ when mensaje.Contains("already exists", StringComparison.OrdinalIgnoreCase) || mensaje.Contains("WITH REPLACE", StringComparison.OrdinalIgnoreCase)
            => "Ya hay una base con ese nombre: elegí otro nombre o tildá Reemplazar.",
        _ when mensaje.Contains("permission", StringComparison.OrdinalIgnoreCase)
            => "La cuenta no puede restaurar: hace falta sysadmin o dbcreator (usá tu usuario de Windows).",
        _ when mensaje.Contains("exclusive access", StringComparison.OrdinalIgnoreCase)
            => "La base está en uso: detené Tye y cerrá SSMS u otras conexiones.",
        _ => null
    };
}
