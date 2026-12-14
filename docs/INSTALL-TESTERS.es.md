# Before You Send: cómo instalarlo y probarlo

Before You Send es un pequeño complemento de Revit que revisa un modelo antes de enviarlo a otra persona.
Gracias por probarlo.

El complemento sigue el idioma de Revit: si Revit está en español, los botones, el panel, los mensajes
y los informes aparecen en español; en cualquier otro idioma, en inglés.

## Qué necesita

- Windows con **Revit 2026** (cualquier actualización de 2026). No funciona en Revit 2024, 2025 ni 2027:
  no copie los archivos en la carpeta de otra versión de Revit.
- Nada más. No necesita Visual Studio ni .NET.

## Instalación

1. Cierre Revit.
2. Haga clic derecho en `BeforeYouSend-Revit2026.zip` y elija **Extraer todo**. Abra la carpeta extraída.
3. Haga doble clic en `install.cmd`. Una ventana negra muestra lo que hizo. Presione cualquier tecla para cerrarla.
   - Si Windows muestra "Windows protegió tu PC", haga clic en **Más información** y luego en **Ejecutar de todas formas**.
     Si pregunta "¿Desea ejecutar este archivo?", haga clic en **Ejecutar**.
   - Si aparece un error en rojo que dice que la ejecución de scripts está deshabilitada en este sistema,
     el equipo está administrado por su organización: consulte a su departamento de TI o use un equipo personal.
4. Inicie Revit 2026. Revit avisa que el complemento no está firmado y pregunta si desea cargar
   "Before You Send". Elija **Cargar siempre** (el primer botón). Revit ya no volverá a preguntar.

Ahora tiene una ficha **Before You Send** en la cinta de opciones.

## Pruébelo

1. Cree un proyecto nuevo y vacío: **Archivo > Nuevo > Proyecto**, con una plantilla métrica
   (por ejemplo DefaultMetric).
2. En la pestaña **Before You Send**, abra la flecha pequeña bajo el panel **Revisar** y haga clic en **Crear modelo de prueba (demo)**. Dibuja un modelo pequeño con tres
   errores intencionales. Solo funciona en un proyecto vacío, así que nunca modifica su propio trabajo.
3. Haga clic en **Before You Send > Revisar > Revisar modelo**. El panel de resultados debería mostrar tres fallas:
   un muro sin valor de Resistencia al fuego, una puerta de menos de 900 mm de ancho y un muro en el nivel equivocado.
4. Haga clic en una fila para mostrar el elemento en magenta y hacer zoom. Pruebe **Colorear en la vista**, **Quitar colores** y **Revisar de nuevo**.
   Antes de guardar, pulse **Dejar de mostrar** o **Quitar colores**: si no, el magenta y los colores se guardan en el archivo.
5. Después pruébelo en uno de sus propios proyectos (en una copia, si lo prefiere).

## Dónde se guardan los informes

Cada revisión también guarda dos archivos CSV (resultados y niveles) en **Documentos\Before You Send**.
Se abren en Excel.

## Cambiar las reglas

Los límites están en `rules.json`, en
`%APPDATA%\Autodesk\Revit\Addins\2026\BeforeYouSend` (pegue esa ruta en la barra de direcciones del Explorador de archivos).
Si lo cambia y más adelante instala una versión nueva, se conserva su `rules.json` y la nueva versión
predeterminada se guarda a su lado como `rules.default.json`. Si no lo cambió, la nueva versión predeterminada lo reemplaza.

Los niveles cuyo nombre contiene una de las palabras de `ignoreLevels` (por ejemplo Parapet o Pretil) no se
cuentan como plantas. La comparación no distingue mayúsculas de minúsculas y también encuentra la palabra dentro
de nombres más largos, así que elija palabras específicas.

## Desinstalación

Cierre Revit y haga doble clic en `uninstall.cmd` en la carpeta extraída. Esto quita el complemento.
Sus informes CSV no se tocan. Si cambió `rules.json` y desea conservarlo, cópielo antes en otro lugar.

## Enviar comentarios

Envíe: su versión de Revit (**Ayuda > Acerca de Autodesk Revit 2026**), el idioma de Windows,
qué hizo, qué esperaba y qué pasó. Una captura de pantalla ayuda. Si Revit mostró un error,
copie su texto.

Envíelo a: la persona que le dio el complemento
