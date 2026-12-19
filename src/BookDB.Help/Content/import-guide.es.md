# Guía de importación

BookDB puede importar su colección de libros existente desde una copia de seguridad de Readerware — ya sea el propio archivo ZIP de la copia o la carpeta de copia de seguridad extraída. Sus libros llegan con sus portadas, colaboradores, categorías, préstamos y prestatarios, y con sus volúmenes y capítulos.

## Flujo del asistente de importación

1. **Seleccionar archivo de copia de seguridad** — Elija un ZIP de copia de seguridad o una carpeta extraída, y la colección a la que se importa
2. **Vista previa de importación** — Vea lo que contiene la copia antes de escribir nada
3. **Libros que ya están en su biblioteca** — Elija qué ocurre con los libros que ya tiene (solo aparece cuando los hay)
4. **Confirmar importación** — Revise el resumen y responda a las preguntas sobre monedas
5. **Importando** — Siga el progreso mientras se importan los registros
6. **Importación completada** — Revise el resultado

## Instrucciones paso a paso

## Paso 1 — Seleccionar un archivo

Abra el asistente de importación desde **Archivo > Importar copia de seguridad de Readerware…**.

Haga clic en **Buscar archivo ZIP de copia de seguridad…** o **Seleccionar carpeta de copia de seguridad…** y seleccione una de las siguientes opciones:
- Un **ZIP de copia de seguridad** de Readerware (.zip) — un archivo de copia creado con la función *Backup* de Readerware
- Una **carpeta de copia de seguridad** de Readerware — el contenido extraído de dicho ZIP

Elija la **colección** a la que van los libros nuevos, o escriba un nombre y haga clic en **Crear** para crear una nueva.

Haga clic en **Siguiente** para ver la vista previa.

## Paso 2 — Vista previa

Antes de escribir nada, BookDB lee la copia de seguridad y muestra:
- **Total de registros** — cuántos libros se encontraron
- **Con ISBN** y **Sin ISBN**
- **Ya en su biblioteca** — libros que ya tiene (vea el paso 3)
- **Con portadas**
- **Préstamos** y **Prestatarios** — cuántos se traerán
- **Filas de muestra** — libros de la copia, con su título, autor, ISBN y portada

Todo lo que en la copia no pueda llegar tal como se escribió se señala en la vista previa: haga clic en la línea para ver los detalles. Vea *Lo que le indica la importación* más abajo.

No se importa ningún dato hasta que haga clic en **Importar** en el paso de confirmación.

## Paso 3 — Libros que ya están en su biblioteca

Un libro de la copia ya está en su biblioteca cuando tiene el mismo ISBN que uno de los suyos. Un libro sin ISBN, o cuyo ISBN usted corrigió o añadió después de importarlo, se reconoce por su título y el día en que se registró. Por eso, importar dos veces la misma copia no añade nada dos veces.

Este paso solo aparece cuando algunos libros ya están. Elija qué ocurre con ellos:

- **Completar lo que falta** (la opción predeterminada) — cada campo vacío se rellena desde la copia, y también cada lista de la que el libro no tiene ningún elemento: colaboradores, categorías, imágenes de un tipo que le falta, volúmenes y capítulos, y préstamos. No se sobrescribe nada que usted haya rellenado o cambiado. El paso enumera, libro por libro, cada campo que se rellenará y su valor, antes de escribir nada.
- **Añadir solo libros nuevos** — estos libros se dejan como están. Sus préstamos llegan igualmente.
- **Sobrescribir con los valores de la copia de seguridad** — cada valor que contiene la copia sustituye al de la biblioteca.

Su elección se recuerda para la próxima importación. También puede fijarla en **Configuración > Importar**, en *Libros que ya están en su biblioteca*.

Así recibe una biblioteca importada con una versión anterior de BookDB lo que esta versión trae: importe de nuevo la misma copia y complete lo que falta.

## Paso 4 — Confirmar

El paso de confirmación muestra el resumen y los libros que se añadirán. Haga clic en **Importar** para empezar.

## Monedas

Readerware guarda un símbolo de moneda con cada libro, como `$` o `kr`, no la moneda en sí, y un símbolo representa muchas monedas. Antes de empezar la importación, BookDB muestra cada símbolo que llevan sus libros con precio, con cuántos libros lo llevan, y pregunta qué moneda significa. Un símbolo que es un código de moneda, o que es el símbolo propio de la moneda predeterminada de su biblioteca, se responde por usted. **Importar** no está disponible hasta que cada símbolo tenga respuesta.

Un precio que Readerware escribió como 0.00 llega como sin precio: Readerware escribe 0.00 en los precios que nadie introdujo. Lo mismo vale para un valor del ejemplar, un precio de Amazon o una posición en ventas de cero. Un precio de venta de cero junto a una fecha de venta, o un valor del ejemplar de cero junto a una fecha de valoración, se conserva, porque alguien lo introdujo.

Una biblioteca importada antes de BookDB 4.2 puede mostrar USD junto a cada precio, y 0.00 donde no se introdujo ningún precio. **Herramientas › Mantenimiento › Monedas** corrige ambas cosas: muestra cada moneda que llevan sus precios, cambia una por otra en toda la biblioteca (los importes no se convierten) y vacía los precios cero. Cada cambio hace primero una copia de seguridad.

## Paso 5 — Progreso de la importación

BookDB importa los registros por lotes. La barra de progreso muestra cuántos registros se han procesado.

Puede hacer clic en **Cancelar importación** en cualquier momento. Los libros ya importados se conservan.

## Paso 6 — Informe de importación

El informe final muestra:
- **Importados** — libros nuevos añadidos
- **Actualizados** y **Completado desde la copia de seguridad** — libros que ya tenía, y lo que recibieron
- **Omitidos**
- **Marcados (sin ISBN)**
- **Prestatarios añadidos** y **Préstamos añadidos**, y los que ya estaban en la biblioteca
- **Errores** y **Notas** — vea *Lo que le indica la importación*

Su lista de libros se actualiza al cerrar el asistente.

## Préstamos y prestatarios

Cada préstamo llega vinculado a su libro y a su prestatario, con la fecha del préstamo, la fecha de vencimiento y la fecha de devolución. Un préstamo con fecha de devolución llega como devuelto; uno sin ella sigue prestado.

Cada prestatario llega con lo que Readerware le permite rellenar: nombre y apellido, ID, estado, correo electrónico, ambos teléfonos, fax, organización, ambas líneas de dirección, ciudad, estado o provincia y código postal. Un prestatario que ya está en la biblioteca no se añade dos veces.

## Volúmenes y capítulos

Los volúmenes y capítulos de un libro llegan con todo lo que Readerware guarda de ellos: el título de cada volumen, y el título, autor, ilustrador, traductor, editor, valoración, favorito, veces leído, comentarios y enlace de cada capítulo. Puede verlos en la pestaña **Contenido** de la ventana **Detalles completos** del libro.

Readerware da a cada libro un volumen predeterminado con capítulos vacíos. Esos se dejan atrás: un capítulo solo llega si tiene un título, una persona, una valoración, favorito, veces leído, comentarios o un enlace, y un volumen solo si tiene un título o un capítulo así.

Un libro que ya está en su biblioteca y tiene volúmenes conserva los suyos, y el informe lo indica.

## Campos

Además de los campos habituales del libro, la importación trae el código de barras, el número propio, la condición de la cubierta, el precio y la fecha de venta, *comprador en espera*, el peso con su unidad (por ejemplo, 7,8 onzas) y el nivel Lexile tal como lo escribió Readerware ("710L", "AD590L"). La fecha **Actualizado** de un libro es la fecha en que Readerware lo actualizó por última vez, no la hora de la importación.

## Lo que le indica la importación

La importación nunca descarta nada en silencio. En la vista previa y en el informe, menciona:
- Un valor que no puede leer, como una fecha, un precio o un número sin sentido, con el libro y el campo.
- Un valor en una columna de Readerware para la que BookDB no tiene lugar, y una columna que no conoce.
- Un elemento de lista, como una editorial o una ubicación, al que un libro hace referencia pero que la copia no contiene.
- Un préstamo cuyo libro o prestatario no llegó.

La contabilidad interna de Readerware (el diseño de los registros, las fechas de la última ejecución, los roles predeterminados de una persona y la marca de formato de la copia) se deja fuera a propósito y no se menciona.

## Formatos de archivo compatibles

| Formato | Creado por | Notas |
|---------|-----------|-------|
| ZIP | Readerware > Backup | Archivo de copia con los datos de los libros y las imágenes de portada |
| Carpeta | Extraer el ZIP | El contenido extraído de un ZIP de copia de seguridad de Readerware |
| Base de datos activa | Readerware (la carpeta `.rw4`) | Se convierte al momento — vea *Importar desde una base de datos de Readerware activa* más abajo |

## Imágenes de portada

Las imágenes de portada incluidas en el archivo de copia se importan automáticamente y se asocian a cada libro. Se admiten portadas en **JPEG, PNG, GIF y BMP**.

## Varias imágenes del mismo tipo

Un libro puede acabar con más de una imagen del mismo tipo — Readerware suele almacenar varias imágenes de portada o miniatura por libro, y es posible que todas se importen como el mismo tipo (por ejemplo, dos imágenes de *Portada*). BookDB conserva todas las imágenes, pero cada tipo muestra solo una en la vista previa: la que tiene el orden más bajo.

Estos libros se señalan en la lista de libros con una insignia **!** en la miniatura ("Tipos de imagen duplicados — comprueba la pestaña Imágenes").

Para resolverlo, abra el libro para editarlo y vaya a la pestaña **Imágenes**. Cuando un tipo tiene dos o más imágenes, aparece la sección **Administrar todas las imágenes**, que enumera cada imagen. Para cada una puede:

- **Reasignarla a un tipo de imagen diferente** — por ejemplo, cambiar una segunda *Portada* a *Contraportada* o *Lomo*.
- **Moverla hacia arriba o hacia abajo dentro del tipo** — la imagen superior (con el orden más bajo) se convierte en la vista previa de ese tipo.
- **Eliminar la imagen**.

Guarde el libro para conservar los cambios. Cuando cada tipo tenga como máximo una imagen, la insignia **!** desaparece.

## Importar desde una base de datos de Readerware activa

Si no tiene una copia de seguridad pero todavía tiene su base de datos de Readerware activa (la carpeta `.rw4`, p. ej. `MyBooks.rw4`), BookDB puede leerla directamente:

1. Abra **Archivo > Importar base de datos de Readerware…**.
2. Haga clic en **Examinar** y seleccione su carpeta de base de datos `.rw4`.
3. Haga clic en **Convertir**. BookDB copia primero la base de datos — su original nunca se abre ni se modifica — y la convierte en una carpeta de copia de seguridad.
4. Cuando finalice la conversión, haga clic en **Abrir el asistente de importación** para continuar con los mismos pasos descritos arriba. Los préstamos y prestatarios llegan igual que desde una copia de seguridad.

Esto requiere una configuración única: indique la carpeta de herramientas HSQLDB + Java en **Configuración > Importar**. Esa carpeta debe contener `jre\bin\java.exe` y `lib\hsqldb.jar`.

### Versión de Readerware compatible

Esta función admite bases de datos de **Readerware 4** — el formato `DBCATALOG40`, almacenado como una base de datos HSQLDB 1.8.x. Se importan las imágenes de portada y miniatura en formato **JPEG, PNG, GIF o BMP**.

## Solución de problemas

**"Esto no es una copia de seguridad de Readerware"** — El archivo o la carpeta no tiene el archivo de libros de Readerware. Elija el archivo ZIP de la copia, o la carpeta en la que se extrajo, creada con la función de copia de seguridad de Readerware y no con una exportación.

**Caracteres ilegibles en la vista previa** — BookDB gestiona por sí mismo la codificación de caracteres de Readerware. Si los títulos siguen viéndose mal, la copia puede estar dañada — intente crear una copia de seguridad nueva desde Readerware.

**Muchos libros ya están en su biblioteca** — Si ya importó esta copia, o añadió algunos de sus libros por búsqueda de ISBN, se encuentran y no se vuelven a añadir. Elija **Completar lo que falta** para conservar todo lo que ha editado, o **Añadir solo libros nuevos** para dejar esos libros sin tocar.
