# OneDrive in the file dialog

## English

### What changed

The places list on the left side of the file dialog (for example, **Open PDF**) now includes OneDrive when it is installed and signed in, similar to Windows File Explorer.

- Each signed-in account (personal or work) gets its own entry, named after its sync folder. An account is shown only if that folder exists.
- The entry appears right below **Pictures**. If Pictures is not listed, it appears after the pinned folders.
- A OneDrive folder that you pinned yourself stays where you put it.
- The entry uses the icon that File Explorer registers for OneDrive. If no icon is registered, the standard folder path icon is used.
- Without OneDrive, no entry is added.

### How it works

| File | Change |
| --- | --- |
| `Services/OneDriveFolders.cs` (new) | Reads the sync folders from `HKCU\Software\Microsoft\OneDrive\Accounts` and the icon location from Explorer's navigation pane registration. It only reads the registry. |
| `Controls/FileDialog.xaml.cs` | Places the OneDrive entries in the list. |
| `Services/ShellIcons.cs` | Loads the OneDrive icon. |

No new interface strings or package dependencies were added.

### Testing

- The Release build of the application succeeded. Some earlier build attempts failed with `.baml` and `.xaml` errors; the cause was not confirmed.
- 87 tests selected for the file dialog and related interface code passed. No new tests were added, and they do not run the new OneDrive code.
- The full application test suite did not finish: the test host hung and the run was aborted, with some failures reported before that. It was not compared against a run without this change.
- The dialog has not been visually verified as part of this change. The icon was extracted separately and checked.

## Español

### Qué ha cambiado

La lista de lugares del lado izquierdo del diálogo de archivos (por ejemplo, **Abrir PDF**) incluye ahora OneDrive cuando está instalado y con la sesión iniciada, de forma parecida al Explorador de archivos de Windows.

- Cada cuenta con sesión iniciada (personal o profesional) tiene su propia entrada, con el nombre de su carpeta de sincronización. Una cuenta solo aparece si esa carpeta existe.
- La entrada aparece justo debajo de **Imágenes**. Si Imágenes no está en la lista, aparece después de las carpetas ancladas.
- Una carpeta de OneDrive que hayas anclado tú se queda donde la pusiste.
- La entrada usa el icono que el Explorador de archivos tiene registrado para OneDrive. Si no hay ninguno registrado, se usa el icono habitual de la ruta de la carpeta.
- Sin OneDrive, no se añade ninguna entrada.

### Cómo funciona

| Archivo | Cambio |
| --- | --- |
| `Services/OneDriveFolders.cs` (nuevo) | Lee las carpetas de sincronización en `HKCU\Software\Microsoft\OneDrive\Accounts` y la ubicación del icono en el registro del panel de navegación del Explorador. Solo lee el registro. |
| `Controls/FileDialog.xaml.cs` | Coloca las entradas de OneDrive en la lista. |
| `Services/ShellIcons.cs` | Carga el icono de OneDrive. |

No se han añadido textos de interfaz ni dependencias de paquetes.

### Pruebas

- La compilación Release de la aplicación terminó correctamente. Algunos intentos anteriores fallaron con errores de archivos `.baml` y `.xaml`; no se confirmó la causa.
- Pasaron 87 tests seleccionados del diálogo de archivos y de código de interfaz relacionado. No se han añadido tests nuevos, y esos no ejecutan el código nuevo de OneDrive.
- La batería completa de tests de la aplicación no terminó: el proceso de tests se bloqueó y se anuló la ejecución, con algunos fallos notificados antes. No se comparó con una ejecución sin este cambio.
- El diálogo no se ha comprobado visualmente como parte de este cambio. El icono se extrajo y se revisó por separado.
