# Referencia técnica y funcional — Commands Maker

> **Ahora se llama Migraciones (27/11/2026).** La pantalla suma actualizar (db 31) y crear (db 30) la base del perfil, que salieron de Perfiles. El Id `CommandsMaker` no cambió. Ver [Perfiles de desarrollo](../AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md#5-migraciones-antes-commands-maker).

> **Ventana clásica retirada (27/11/2026).** La vista de Windows Forms y su implementación de `ITool` se eliminaron junto con `--clasico`; la herramienta vive sólo en su pantalla HTML.

> **Cambio de modelo (27/11/2026).** Los comandos son ahora `./ef.ps1` (CLI nativa de EF) con la conexión Administration del perfil activo, y los dominios y contextos salen de `catalog.json`. Los cmdlets de PMC y el secreto Development que describe este documento quedaron como historia; el contrato vigente está en [Perfiles de desarrollo](../AlgoritmoDevTools.Tools.Perfiles/README.referencia-tecnica-funcional-perfiles-de-desarrollo.md#5-migraciones-antes-commands-maker).

Arma los comandos de migraciones de EF Core para el dominio elegido y los deja en el portapapeles.

Referencia general: [README.md](../README.md) · Interfaz: [interfaz HTML](../AlgoritmoDevTools.UI/README.referencia-tecnica-funcional-interfaz-html.md)

---

## 1. Objetivo funcional

Que armar un `Add-Migration` no implique acordarse de la cadena de conexión, del formato del nombre ni de qué parámetros de cifrado hacen falta.

## 2. Qué hace

Genera los tres comandos —`add-migration`, `remove-migration` y `update-database`— listos para pegar en la consola del administrador de paquetes, y los copia al portapapeles.

- Toma `Server` y `Database` del secreto `SoftCerealCore.Development.ConnectionString`.
- Mantiene una lista local de dominios, **compartida con el Schema Change Detector**.
- El nombre de la migración ya no se edita: se arma al copiar como `[Dominio].MIG<yyyyMMdd-HHmmss>`. Los tres comandos son un grupo de íconos junto al combo de DbContext: + (add), database-up (update), tacho (remove).

## 3. Reglas en vigor

### La cadena que se arma no es la del secreto

Se reemplazan las credenciales por:

```text
Integrated Security = true; MultipleActiveResultSets=True;Encrypt=True;TrustServerCertificate=True;
```

Es lo mismo que usan los scripts de PowerShell del backend: corre como el usuario de Windows, que tiene permisos de administrador en el SQL de desarrollo.

**`Encrypt` y `TrustServerCertificate` no son opcionales**: `Microsoft.Data.SqlClient` cifra por defecto y el SQL de desarrollo usa un certificado autofirmado. Sin esos dos parámetros el comando falla al conectarse.

La cola vive en una sola constante (`CONNECTION_SUFFIX`), así que la toman los tres comandos. Cambiarla en un solo lugar es lo que evita que se desincronicen.

### El dominio usado queda como el último

Al copiar un comando se registra el uso del dominio. Ese dato define cuál destaca el menú contextual del explorador, que se reescribe en el momento.

### El prefijo del nombre

Con la casilla tildada, el nombre queda `[Dominio].LoQueEscribasVos`. Al cambiar de dominio o destildar, se rearma respetando lo que se haya escrito después del punto.

## 4. El menú contextual y su presupuesto

Cuelga del grupo `DevTools` del clic derecho sobre el fondo de una carpeta, con los tres comandos del dominio destacado y el resto bajo *Otro dominio*.

**El explorador admite 16 ítems y el presupuesto es compartido entre herramientas.** Pasarse no da error: el explorador descarta el resto en silencio. Por eso la pantalla muestra cuántos se están usando —es la única pista de por qué faltan opciones— y el cartel se recalcula cada vez que la pantalla vuelve a mostrarse, porque lo que haga otra herramienta cambia la cuenta.

El menú es estático: se reescribe solo al agregar, borrar o usar un dominio.

**Este menú es además la fuente del menú de Visual Studio.** La extensión de la Consola del Administrador de paquetes no decide el dominio activo ni sabe armar un comando: lee de estas mismas claves el ejecutable y el dominio, y relanza DevTools con el mismo verbo. Es decir que **si se renombra el grupo `20Comandos`, la clave `10Add` o cualquiera de los cuatro verbos, el menú de Visual Studio deja de funcionar sin que nada lo avise en compilación**. Ver [el menú dentro de Visual Studio](../AlgoritmoDevTools.Integrations.VisualStudio/README.referencia-tecnica-funcional-menu-visual-studio.md).

## 5. Almacenamiento

`%LOCALAPPDATA%/AlgoritmoDevTools/CommandsMaker/data.db` — tabla `DOMINIOS`.

Lo comparte el Schema Change Detector: los dominios son los mismos.

## 6. Piezas

| Archivo | Rol |
|---|---|
| `AlgoritmoDevTools.UI/Paginas/CommandsMakerPagina.razor(.cs)` | Pantalla (interfaz HTML) |
| `Services/GeneradorDeComandos.cs` | Arma los comandos y resuelve la cadena |
| `Services/MenuContextualComandos.cs` | Alta y baja del grupo en el registro |
| `AlgoritmoDevTools.Integrations.SoftCerealCore/DomainRepository.cs` | CRUD de dominios y registro de uso |

## 7. Qué tendrían que cubrir las pruebas

- Los tres comandos terminan con la misma cola de conexión.
- La cadena generada nunca lleva usuario ni contraseña.
- El prefijo de dominio se pone y se saca sin perder lo escrito a mano.
- Copiar un comando registra el uso del dominio y reescribe el menú.
- Borrar el dominio destacado deja el menú apuntando a otro existente.

## 8. Deuda conocida

| Qué | Por qué |
|---|---|
| El presupuesto de 16 ítems se reparte a ojo | Es un límite del explorador; sólo se puede avisar |
| Los textos están en el código | Convención vigente del repositorio |

---

**Este documento debe actualizarse** cuando cambien los parámetros de conexión que exige el backend, la forma de los comandos o el contrato del menú contextual.
