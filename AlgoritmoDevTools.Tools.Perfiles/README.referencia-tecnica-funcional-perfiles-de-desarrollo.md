# Perfiles de desarrollo — referencia técnica y funcional

DevTools trabaja sobre los **perfiles de desarrollo** de AlgoritmoCore (`dev.ps1`) en lugar de `dotnet user-secrets`. Este documento cubre la herramienta **Perfiles de desarrollo**, el servicio compartido `PerfilesService` y lo que cambió en Commands Maker, el Selector de Tye, la barra, el widget y el menú del explorador.

Este documento debe actualizarse cuando cambie el contrato de `dev.ps1` (comandos, formato de perfil, locks, ayuda) o del preparador de Tye, o cuando se toque cualquiera de las piezas listadas al final.

## 1. Qué cambió en AlgoritmoCore

| Antes | Ahora |
|---|---|
| `dotnet user-secrets` sobre `Algoritmo.Microservices.Shared.API`, clave `SoftCerealCore.Development.ConnectionString` | Perfiles en `Dev/Config/profiles/<perfil>/` (`app.env`, `dapr.env`, `secrets.env` con ACL del operador). El activo es la única línea de `Dev/Config/current`. |
| Todas las APIs con la misma cadena | Cada API pide a Dapr `SoftCerealCore.Domains.<Dominio>.ConnectionString` con su identidad `scc_<dominio>`. Administration nunca llega al runtime. |
| Cambiar de base = reescribir secretos y tocar `BaseProgram.cs` | `dev.ps1 use <perfil>` y **detener y volver a arrancar** Tye: los secretos por servicio se preparan al arrancar. |
| Cmdlets de PMC `add-migration`/`update-database` | CLI nativa con `./ef.ps1` desde la raíz (PMC trataba el aviso NU1903 como error). Ver `AlgoritmoCore/docs/ef-powershell-nu1903.md`. |
| `tye run tye.devtools.yaml --watch` | `dev.ps1 run [-NoBuild] [-Watch]`. Un `tye run` directo **no** aplica perfil ni secretos: las APIs arrancan sin conexión. |

Inventario compartido: `AlgoritmoCore/Utils/DomainCatalog/catalog.json` (dominios, servicios, contextos de migración en orden).

## 2. Regla de diseño: leer en C#, mutar delegando

- **Se lee en C#** (instantáneo, sin locks): `Dev/Config/current`, `profiles/*`, `app.env`, `catalog.json`, `Dev/services.env` y `.tye-auth/*/session.json`. De `secrets.env` sólo se expone servidor y catálogo de Administration y los **nombres** de las claves `SOFTCEREALCORE_DOMAIN_*` (para saber si el perfil está aprovisionado). La cadena completa la pide únicamente quien arma comandos de migración.
- **Todo lo que escribe perfiles, SQL o Tye se delega en `dev.ps1`** (o en sus módulos). Locks (`.profiles.lock`, `.profile-locks/<p>.lock`, `.migrations.lock`), ACL, `.sql-pending.env`, aprovisionamiento de identidades y orden de migraciones son lógica viva de AlgoritmoCore: copiarla a C# la haría divergir sin que ningún test avise.
- **No escribir `Dev/Config/current` a mano**: pisaría un `use` concurrente sin lock.

## 3. Componentes

| Pieza | Archivo | Qué hace |
|---|---|---|
| Lectores | `AlgoritmoDevTools.Integrations.SoftCerealCore/Perfiles/LectorDeEntorno.cs`, `LectorDePerfiles.cs`, `LectorDeCatalogo.cs`, `LectorDeSesionesTye.cs`, `LectorDeServiciosDev.cs` | Formatos de archivo de AlgoritmoCore, con las mismas reglas que `Read-DevelopmentEnvironment`, `Get-DevelopmentProfiles`, `service_selection.py` y `Show-TyeStatus`. |
| `PerfilesService` | `.../Perfiles/PerfilesService.cs` | Singleton: perfil activo, lista, resumen, catálogo, cadena para migraciones, `TyeEnEjecucion`, evento `Cambio` (FileSystemWatcher sobre `Dev/Config`, sólo `current` y `*.env`, con 300 ms de demora). |
| `LanzadorDevPs1` | `.../Perfiles/LanzadorDevPs1.cs` | Ejecuta `dev.ps1` con salida en vivo (`ProcessRunner.RunStreamingAsync`) y abre consolas propias para `run` / `tye add`. |
| `AccionesDePerfil` | `.../Perfiles/AccionesDePerfil.cs` | Una línea de comando exacta por acción; interpreta la salida de `db verify`; detecta `tye add` y `-Watch` leyendo `Dev/dev.help.txt`. |
| Herramienta | `AlgoritmoDevTools.UI/Paginas/PerfilesPagina.razor(.cs)` | Pantalla Perfiles de desarrollo. |
| Menú del explorador | `AlgoritmoDevTools.Tools.Perfiles/Services/MenuContextualPerfiles.cs` | Grupo `10Perfiles` (reemplaza a `10Secrets`). |
| Diálogo | `AlgoritmoDevTools.Tools.Perfiles/Dialogs/ElegirPerfilDialog.cs` | `--perfil-elegir`, sin abrir la ventana principal. |
| Verbos | `AlgoritmoDevTools.Shell/PerfilesSinVentana.cs`, `Program.cs` | `--perfil-usar <p>`, `--perfil-elegir`; `--secretos-*` sólo avisan que quedaron obsoletos. |
| Configuraciones | `AlgoritmoDevTools.UI/Paginas/Configuraciones.PerfilesDeDesarrollo.cs`, `Tools.Perfiles/Services/MantenimientoDelEntornoLocal.cs` | Retirar user-secrets viejos y revisar `.local/FileRepositories`. |
| Salida en vivo | `AlgoritmoDevTools.UI/Servicios/SalidaEnVivo.cs` | Acumula líneas y repinta cada 150 ms como máximo. |

## 4. Contrato de cada acción

| Acción (pantalla) | Comando | Notas |
|---|---|---|
| Usar | `dev.ps1 use <p>` | Perfil existente: no pregunta nada. Avisa que hay que reiniciar Tye. |
| Nuevo perfil (guiado) | script propio `alta-perfil.ps1`: `ConvertTo-AdministrationConnection` → `Get-DevelopmentProfile` → `Initialize-DevelopmentProfile` → `Select-DevelopmentProfile` | `use` hace `Read-Host` y no sirve con stdin redirigido. Los datos llegan **por stdin en base64** (JSON): nunca por argumentos, portapapeles ni log. Siempre `Encrypt=True`. Sólo modo guiado. |
| Restaurar backup (Perfiles, grupo *Base de datos nueva*, o combo de bases del alta) | `RestauradorDeBases` (SqlClient, sin dev.ps1) y después el alta: crear perfil + `dev.ps1 db adopt` + verificar | Ver *Restaurar un backup* abajo. |
| Verificar | `dev.ps1 db verify -Profile <p>` | Se parsea la salida de texto (`Identidad: estado \| catalogo: x \| usuario: y` + `  Instancia: s \| detalle`). Lo normal en un perfil aprovisionado: 19 filas (Administration + 18). |
| Preparar la base (sin botón propio) | `dev.ps1 db adopt` | Corre sola al crear un perfil sobre una base existente o restaurada. El botón *Preparar base restaurada* se retiró: ninguna alta termina sin preparar. |
| Actualizar un dominio / todos (Migraciones) | `dev.ps1 db 31 [-Domain COD]` | El dominio filtra migraciones; la preparación y los objetos finales SQL abarcan toda la base. |
| Desde \<dominio\> en adelante (Migraciones, grupo *Correr migración de*) | `dev.ps1 db 31 -FromDomain COD` | *Desde [combo]* propone el dominio donde quedó el último 31 (falló o se cortó) o, si no hay, el dominio que tenía el combo de los comandos al abrir la pantalla; elegir otro en su combo lo cambia hasta la próxima corrida. Cambiar después el combo de los comandos no lo arrastra. Se puede usar siempre (si `dev.help.txt` menciona `-FromDomain`). El avance arranca contando como hechos los dominios anteriores. |
| Crear desde cero (Perfiles, grupo *Base de datos nueva*, o *Base nueva* en el alta) | crear perfil + `dev.ps1 db 30 [-CargarDatosIdempotentes]` + verificar | **Borra y regenera las migraciones del checkout**: confirmación aparte. La base no debe existir en el servidor. db 30 ya deja los usuarios por dominio, así que no corre adopt. |

**Restaurar un backup** (`Integrations.SoftCerealCore/Perfiles/RestauradorDeBases.cs`, pantalla `UI/Paginas/PerfilesPagina.BaseNueva.cs`, en Perfiles junto a *Crear desde cero*). Restaura en el servidor de la conexión guardada elegida en el alta, con el usuario de Windows salvo que se destilde *Administrar con mi usuario de Windows*, y sigue el alta: crea el perfil (o usa el que ya apuntaba a ese catálogo), lo pone en uso, prepara la base y la verifica. Reemplaza el script manual de restauración:

1. `RESTORE FILELISTONLY`: los nombres lógicos salen del backup (no se asume `Algoritmo` / `Algoritmo_log`).
2. Destinos en `InstanceDefaultDataPath` / `InstanceDefaultLogPath`: `<Base>.mdf`, `<Base>_N.ndf`, `<Base>.ldf`, `<Base>N.ldf` (`RestauradorDeBases.Destinos`, con tests).
3. `RESTORE DATABASE ... WITH MOVE ..., STATS = 5 [, REPLACE]`, todo con parámetros; el avance de STATS alimenta la barra. Con *Reemplazar* y la base existente: confirmación aparte, Tye detenido y `SINGLE_USER WITH ROLLBACK IMMEDIATE` antes (si falla, vuelve a `MULTI_USER`).
4. `RECOVERY SIMPLE`, `CHECKPOINT` y `SHRINKFILE` de los logs (primero a 512 MB, los demás a 64 MB).
5. Ajustes de desarrollo: `UPDATE Orquestador.ETLProcess SET DataRepositoryType = 0` y `DELETE` de cada `Seguridad.OpenId*` (tokens → autorizaciones → aplicaciones y scopes). Se saltean si la tabla no existe e informan las filas tocadas: con RLS un UPDATE/DELETE puede afectar 0 filas sin error. **Se vacían, no se borran**: el esquema lo mantienen las migraciones de `ProtocoloDbContext`.
6. Crea el perfil **sin ponerlo en uso**, prepara la base (`db adopt`, tarea desacoplada) y al terminar verifica el perfil. Con *Reemplazar si ya existe* y la base existente, se confirma aparte.

- El `.bak` lo lee **el servicio de SQL Server**: la ruta es la del equipo del servidor y la cuenta del servicio tiene que poder leerla. El diálogo abre en `InstanceDefaultBackupPath`, que siempre sirve. `Operating system error 5` = sin permiso de lectura (`RestauradorDeBases.Sugerir`).
- Restaurar necesita sysadmin o dbcreator: por eso se usa el usuario de Windows por defecto.
- **REPLACE siempre, con una comprobación antes.** Una restauración cortada o una base borrada pueden dejar sus archivos en disco sin base que los use; RESTORE se niega a pisarlos ("cannot be restored over the existing") salvo con REPLACE. `PrepararAsync` busca en `sys.master_files` si algún archivo de destino lo usa **otra** base: si es así frena con un error; si no, el script restaura con REPLACE, que sólo pisa restos o la base que se eligió reemplazar. `SINGLE_USER` (cerrar conexiones) se hace únicamente al reemplazar una base existente (`CerrarConexiones`).
- **Base trabada en RESTORING** (una restauración cortada): restaurar con ese nombre la reemplaza sin pedir confirmación (no tiene datos utilizables) y sin `SINGLE_USER`, que sobre esa base falla (`PlanDeRestauracion.Trabada`). Para sacarla sin restaurar, a mano: `DROP DATABASE`; si quedaran archivos, la próxima restauración los pisa.
- **Trampa: servidor con espacio en el puerto.** Una conexión guardada como `localhost, 1433` creaba perfiles con `Data Source="localhost, 1433"` (SqlConnectionStringBuilder lo pone entre comillas por el espacio). La API lo tolera, pero el componente `state.sqlserver` de Dapr (`inbox.softcereal`, driver de Go) falla con `invalid tcp port ' 1433"'`: **todos los sidecars, empezando por `ui-dapr`, mueren al iniciar y Tye los reinicia en bucle**. `AltaDePerfil.NormalizarServidor` lo deja como `localhost,1433` en toda alta (común, crear desde cero, restaurar). Un perfil ya creado con el espacio se arregla editando `Administration` en su `secrets.env` o volviéndolo a crear.
- **Corre desacoplada, como el 30 y el 31**: `RestauradorDeBases.PrepararAsync` resuelve en DevTools lo previo (FILELISTONLY, destinos, si la base existe: un error de acceso al .bak aparece enseguida) y `LanzadorDevPs1.IniciarRestauracionDesacoplada` lanza `restaurar-backup.ps1` dentro del envoltorio con log. Los datos (con la contraseña) van por **stdin en base64** (`RestauradorDeBases.DatosParaElScript`), nunca por argumentos, log ni disco. El script hace todo: RESTORE con STATS, SIMPLE y logs, ajustes, crea el perfil sin seleccionarlo, `dev.ps1 db adopt -Server -Database` y `dev.ps1 use <anterior>`. `TareaDePerfiles` lo sigue con la acción `Restaurar backup` (`LectorDeProgreso.InterpretarRestauracion`: marcas `> Etapa:` y `N percent processed.`, restaurar ocupa hasta el 80 %): **sigue aunque se cambie de herramienta o se cierre DevTools**, y al volver Perfiles y la barra de estado muestran dónde va. Frenarla a mitad del RESTORE deja la base en RESTORING.
- **Restaurar no cambia el perfil en uso.** El perfil nuevo se crea con `AltaDePerfil.Seleccionar = false` (el alta no llama a `Select-DevelopmentProfile`), y la preparación corre `db adopt -Server <servidor del perfil> -Database <base>`, que encuentra el perfil por servidor y catálogo (`Select-DevelopmentDatabase.ps1`: `DataSource -ieq`, `InitialCatalog -ceq`). Pero **db adopt siempre termina con `Select-DevelopmentProfile`** (`Select-DevelopmentDatabase.ps1:84`): por eso `restaurar-backup.ps1` termina con `dev.ps1 use <anterior>` (el perfil que estaba en uso al lanzar la restauración). Como corre desacoplado, vale aunque DevTools se cierre. Si dos perfiles apuntan al mismo servidor y catálogo, adopt falla con "Hay más de un perfil para el destino".
- Al volver a Perfiles con un db 30 o db adopt en curso (o cuando arranca el adopt que lanza la restauración), la pantalla lo toma y verifica el perfil al terminar.
- **No verificado contra SQL**: se probó la lógica pura con tests; el RESTORE real no se ejecutó al implementarlo.

**Acciones largas desacopladas** (`db 30`, `db 31`, `db adopt`). Corren con `EjecucionDesacoplada` (envoltorio `ejecutar-dev-log.ps1`, log en disco + `<log>.exit`, estado en `ejecuciones\en-curso.json`): siguen aunque DevTools se cierre. `TareaDePerfiles` (singleton de la UI) sondea el log cada 500 ms, calcula el avance con `LectorDeProgreso` y al abrir DevTools retoma la que haya quedado. Se muestran con el componente `AvanceDeTarea` (línea de estado, barra de progreso y botón *Retomar desde*) y en la barra de estado en forma corta (`Actualizar la base: CER 3/18 · compilando`). El 30 y el 31 se ven en **Migraciones**; el adopt, en **Perfiles** (`TareaDePerfiles.EsDeMigraciones`). Al terminar bien, la pantalla que la lanzó verifica el perfil (`db verify`).

- **Si falla**, `LectorDeProgreso.InterpretarError` saca del log la causa (última línea `...Exception: mensaje` o `error CSxxxx`), el paso (línea `ERROR:` final de dev.ps1) y la migración que EF estaba aplicando (`Applying migration '...'`); `AvanceDeTarea` los muestra en un recuadro con un botón para copiar el error completo (`ErrorDeMigracion.ParaCopiar`: el resumen más el bloque del log desde el SQL fallido o la excepción hasta el final, o las últimas 40 líneas sin marca reconocida), y la barra de estado lleva la causa. Para casos conocidos agrega una sugerencia: `There is already an object named 'X'` = `__EFMigrationsHistory` atrasado respecto de la base; `Login failed`; certificado no confiable. Sin marca reconocida no inventa causa: muestra el paso o remite a la salida.
- **Aviso de fin, desde cualquier pantalla** (`Layout/Shell.razor.cs`, `OnTareaTerminada`): cuando termina una tarea de dev.ps1 (31, 30, restaurar, preparar) se muestra una pastilla (`Avisos`), el mensaje en la barra de estado y, si DevTools no es la ventana activa, una notificación de Windows (`INotificacionesDeEscritorio`, implementada en el Shell con un `NotifyIcon` efímero; un clic trae DevTools al frente). Dice si terminó bien, falló (con el dominio y la causa), se pausó o se frenó. Si DevTools estaba cerrado cuando terminó, no hay aviso: el estado se ve al volver a la pantalla.
- **Grupo *Correr migración de* en Migraciones:** *[Sólo ▾dominio | Todos los dominios | Desde ▾dominio]*. Los dos combos son propios, independientes del combo de los comandos `ef.ps1`: los dos arrancan con el dominio que ése tiene al abrir la pantalla y después se mantienen (`_soloElegido ??=` y `_desdeInicial ??=`; no reintroducir un `?? CodigoDelDominio` sin fijar, que deja a *Desde* atado al combo de arriba). *Desde* conserva lo elegido; sólo vuelve a proponer "donde quedó" cuando una corrida termina cortada. Los dos son un `Desplegable` (`Componentes/Desplegable.razor`): el dominio se ve como texto en negrita con una flechita, pegado al botón, y un clic abre la lista debajo (un clic afuera o Escape la cierra). Por eso `.grupo-botones` ya no tiene `overflow: hidden`: las puntas redondeadas las ponen el primer y el último hijo.
- **Detener (corte limpio)** — mientras corre un 31, el avance (`Componentes/AvanceDeTarea.razor`) muestra **Detener**, que llama a `TareaDePerfiles.PedirPausa`: termina el dominio en curso y corta al arrancar el siguiente, así ninguno queda a medias. Se sigue con *Desde [dominio]*, que propone dónde quedó. Vale también para *Sólo faltantes* (corta entre dos `-Domain`). Deshabilitado, con el motivo en el tooltip, en el último dominio de la corrida o con `-Domain` (`EnElUltimoDominio`: no hay siguiente donde cortar), en los objetos finales, o si dev.ps1 no acepta `-FromDomain`. **No** volver a ofrecer el corte inmediato (`Frenar`) como botón: deja el dominio a medias; la lógica sigue en `TareaDePerfiles.Frenar` y `EjecucionDesacoplada.Detener`. Detalle del mecanismo:
  - *Pausar* (31 con `-FromDomain`, antes de los objetos finales): no congela el proceso, porque dejaría transacciones y bloqueos abiertos en SQL. Marca `TareaDePerfiles.PausaPedida`; cuando el log anuncia el dominio siguiente, `Sondear` corta el árbol (`EjecucionDesacoplada.Detener`). El dominio anterior quedó entero y el nuevo apenas empezó (compilando). Si la corrida llega a los objetos finales, ya no hay dominio siguiente y la pausa no corta.
  - *Frenar* (cualquier tarea, con confirmación): corta ya. Lo que EF estaba aplicando se revierte con su transacción.
  - *Reanudar* = *Retomar desde* (`-FromDomain` + avance desde donde quedó). Pausada o frenada, la tarea termina con -1 (no hay `.exit`): `Pausada`/`Frenada` la distinguen de una falla y el avance no muestra el recuadro de error. Los dos flags viven en memoria: si DevTools se reinicia, la corrida cortada se ve como fallida, y se reanuda igual.
- **Retomar** guarda en `EstadoDeEjecucion.Previos` los pasos anteriores al dominio que falló y usa el total de la corrida completa: la barra y `CON 5/18` siguen desde donde quedó en lugar de arrancar de cero (`LectorDeProgreso.Interpretar(..., previos)`).
- **No** quitar `flex-shrink: 0` de `.barra-progreso` ni de `.error-tarea`: el contenido es una columna flex y, con la salida desplegada, la barra (6 px, sin texto) se achicaba a 0 px y desaparecía.
- El porcentaje es una estimación: cada paso del catálogo pesa lo mismo y la fase reparte su tramo; los objetos finales y permisos quedan en 97 % hasta que dev.ps1 termina. Sin total conocido (adopt) la barra es indeterminada.
- **No** cambiar los textos que busca `LectorDeProgreso` sin mirar `Utils/DataBase/Migrations/MigrationsAddUpdateAll.ps1`: si las marcas cambian, el avance se queda quieto (la salida completa se sigue viendo).
| Eliminar | `dev.ps1 profiles remove <p> -Confirm` | No se ofrece para el activo (dev.ps1 lo rechaza). Conserva base y usuarios SQL. |
| Guardar selección de Tye | `dev.ps1 tye services <destinos>` | `all` cuando están todos tildados. `ui` y los sidecars no se ofrecen (el preparador los mantiene siempre). |
| Iniciar entorno | `dev.ps1 run [--no-build] [--watch]` en consola propia | `--watch` (dev.ps1 acepta también `-Watch`) sólo si `dev.help.txt` menciona alguna de las dos: un dev.ps1 que no lo conoce lo rechazaría y no arrancaría nada. `--no-build` desde el Selector si está tildado *Levantar sin compilar* (`ConfiguracionDevTools.LevantarSinCompilar`: tildado por defecto, se recuerda; destildado compila); el cambio de perfil de la barra siempre usa `--no-build`. |
| Sumar servicio en caliente | `dev.ps1 tye add <svc> [--watch]` en consola propia | Segunda instancia de Tye sobre la sesión principal del mismo perfil, sin compilar. Deshabilitado si el checkout no tiene `tye add`. |

**Envoltorio de ejecución** (`%LOCALAPPDATA%\AlgoritmoDevTools\Perfiles\ejecutar-dev.ps1`): Windows PowerShell 5.1 escribe la salida redirigida en la página OEM y los acentos llegan rotos; el envoltorio pone `[Console]::OutputEncoding` en UTF-8 y apaga `Write-Progress`. El ejecutable se resuelve como `SOFTCEREALCORE_PWSH` → `pwsh` en el PATH → `powershell.exe`. Se corre con `-NonInteractive`: un `Read-Host` inesperado falla en lugar de colgar.

## 5. Migraciones (antes Commands Maker)

La herramienta se llama **Migraciones** en la interfaz; su Id sigue siendo `CommandsMaker` (configuración, SQLite y menús contextuales del explorador y de Visual Studio, que conservan el nombre *Commands Maker*). Reúne lo que toca migraciones de una base que ya tiene perfil: los comandos `./ef.ps1` y el grupo *Correr migración de: [dominio | Todos los dominios | Desde dominio en adelante]* (db 31). Crear desde cero y Restaurar backup están en Perfiles, porque terminan creando un perfil.

Plantillas (una línea cada una; `<P>` = `./Microservicios/<Dom>/Algoritmo.<Dom>.Infrastructure`, `<C>` = contexto del catálogo, `<CS>` = Administration del perfil activo + `Multiple Active Result Sets=True`):

```powershell
./ef.ps1 migrations add '<Nombre>' --context <C> --project '<P>' --startup-project '<P>' '--' --Connection '<CS>'
./ef.ps1 database update --context <C> --project '<P>' --startup-project '<P>' --connection '<CS>' '--' --Connection '<CS>'
./ef.ps1 migrations remove --context <C> --project '<P>' --startup-project '<P>' '--' --Connection '<CS>'
```

- **El separador va entre comillas** (`'--'`): sin ellas PowerShell lo consume y la fábrica del contexto no recibe `--Connection`.
- En `database update` la cadena va dos veces: `--connection` la usa EF y `--Connection` la fábrica (`AlgoritmoDbContextFactory`), que la prioriza sobre `SOFTCEREALCORE_ADMINISTRATION_CONNECTIONSTRING`.
- Sin `--force` en `remove`: revertiría la migración aplicada en la base.
- `ef.ps1` no restaura herramientas: Migraciones avisa **sólo cuando falta** la versión de `dotnet-ef` que pide `.config/dotnet-tools.json` (`HerramientasLocales.VersionDeEfFaltante`: busca `<NUGET_PACKAGES o %USERPROFILE%/.nuget/packages>/dotnet-ef/<versión>`) y ofrece un botón que corre `dotnet tool restore` en la raíz de AlgoritmoCore. Un `globalPackagesFolder` de NuGet.config no se lee: el aviso puede aparecer de más, y restaurar igual no hace daño.
- Con un perfil de usuario y contraseña SQL **la contraseña viaja al portapapeles**; la pantalla lo avisa. Decisión aceptada.
- Los dominios salen de `catalog.json` (`DomainRepository.GetAll`), lo que incluye los contextos adicionales (jerarquías). Sin catálogo cae en la lista guardada en SQLite.
- **"Actualizar <dominio>"** corre `db 31 -Domain <código>`: además de migrar, reaprovisiona las identidades `scc_*`. Un `database update` suelto **no** lo hace, y un esquema nuevo queda sin permisos para su identidad.

## 6. Tye

- La selección vive en el perfil (`SOFTCEREALCORE_TYE_SERVICES`). El Selector la lee expandiendo alias, grupos y escenarios de `Dev/services.env` (`LectorDeServiciosDev.Expandir`) y la guarda con `tye services`. Los nombres del `tye.yaml` son app-ids (`cuentacorriente`) y la expansión devuelve ids (`cuenta-corriente`): la comparación usa los dos.
- **Los perfiles de servicios locales se retiraron** (tabla `Profiles` del SQLite `TyeServiceSelector`, `ProfileRepository`, `ConfiguracionDevTools.UltimoPerfilDeTye`, la vista clásica del Selector y su exportación). Eran una tercera fuente de verdad que podía desincronizarse del perfil. En su lugar, el Selector ofrece los **escenarios y grupos de `Dev/services.env`**: elegir uno tilda sus servicios (más los obligatorios y el sugerido) sin guardar nada. Un archivo exportado por una versión anterior se sigue importando: la parte `PerfilesDeTye` se ignora.
- `tye.devtools.yaml` y el yaml suelto de `.devYamels` se retiraron.
- **Cambiar de perfil en la barra** = `use` + frenar Tye + `dev.ps1 run -NoBuild`. Reiniciar servicios por *touch* (`BaseProgram.cs`) **no** cambia de base: sólo recarga código, y requiere que Tye corra con `-Watch`.
- El sello de conexión (`ConfiguracionDevTools.SelloDeConexion`) ahora es `servidor|catálogo|fecha|perfil`. Un sello viejo sin perfil se lee igual y se toma como distinto. Si hay sesión de Tye activa, manda el perfil de su `session.json`.

## 7. Trampas

- **`_` como nombre de parámetro** en un constructor primario anula el descarte: `_ = tarea()` pasa a ser una asignación al parámetro (le pasó a `SalidaEnVivo.Recibir`).
- **Checkout viejo**: si la carpeta de repositorios apunta a un AlgoritmoCore sin `Dev/Config/DevelopmentProfile.psm1`, todo lo de perfiles se deshabilita con el aviso "Checkout sin perfiles de desarrollo". No se cae al modelo de user-secrets.
- **Worktrees**: cada checkout tiene su propio `Dev/Config`, o sea sus propios perfiles. DevTools mira el de `RutasDeTrabajo.AlgoritmoCore`.
- **Tye corriendo**: `db 30/31/adopt` piden servicios detenidos y `dev.ps1 run` falla si ya hay un `tye`.
- **Carpeta ETL**: con SQL Server como servicio local, su cuenta virtual (`NT SERVICE\MSSQLSERVER` o `NT SERVICE\MSSQL$<instancia>`) necesita lectura sobre `.local/FileRepositories/ETL/Data`. Configuraciones muestra el `icacls` de cada cuenta con un botón `>_` que lo corre elevado (`MantenimientoDelEntornoLocal.DarLectura`: llama a `icacls` directo con `runas`, sin pasar por PowerShell, para que las comillas lleguen tal cual) y vuelve a revisar la carpeta; cancelar el cartel de Windows no es un error. El comando también se puede pegar a mano en una consola de administrador. Con SQL en Docker no aplica.

## 8. Verificado y pendiente

Verificado (27/11/2026):
- 32 tests xUnit en `AlgoritmoDevTools.Integrations.SoftCerealCore.Test` (lectores, verificación, sesiones, expansión de selección, generador de comandos). Los 14 del Selector y los 56 del Disk Cleaner siguen en verde.
- Contra un checkout de AlgoritmoCore con el modelo nuevo: el envoltorio lista perfiles y muestra la ayuda de `tye add`; el alta guiada crea y selecciona un perfil; `db verify` devuelve la salida que el parser espera (Administration aprobada); `profiles remove` lo borra.

Sin verificar:
- Pantallas en vivo (Perfiles, Migraciones, Selector, barra, widget, Configuraciones).
- `db adopt`, `db 30` y `db 31` desde la pantalla (escriben en SQL).
- `dev.ps1 run -Watch` y `tye add` con un entorno real, y el cambio de perfil con Tye corriendo.
- Pegar un comando `./ef.ps1` generado en PMC.

## 9. Piezas relacionadas

- AlgoritmoCore: `Dev/README.md`, `Dev/dev.help.txt`, `Dev/dev.ps1`, `Dev/Config/DevelopmentProfile.psm1`, `Dev/Config/DatabaseCredentials.psm1`, `Utils/Run/Start-TyeAuthenticated.ps1`, `Utils/Tye/prepare_authenticated_tye.py`, `Utils/Tye/service_selection.py`, `docs/ef-powershell-nu1903.md`, `ef.ps1`.
- DevTools: [Selector de Servicios](../AlgoritmoDevTools.Tools.TyeServiceSelector/README.referencia-tecnica-funcional-selector-de-servicios.md) (el arranque y la barra), [Commands Maker](../AlgoritmoDevTools.Tools.CommandsMaker/README.referencia-tecnica-funcional-commands-maker.md).
