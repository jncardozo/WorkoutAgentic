# Rutinas importadas — contrato y uso

## Experiencia del alumno

Después de iniciar sesión, **Mi entrenamiento** y **Mis rutinas** se ven como
dos destinos principales. Mis rutinas permite cargar PDF, Excel `.xlsx`, Word
`.docx` o un enlace accesible de Drive. El alumno revisa una grilla con el formato
del documento y compara el original descargable. Se preparan automáticamente
los registros cuando el documento identifica los ejercicios por encabezado o
por una fila de indicación inequívoca. Si no es claro, el alumno indica la columna
de nombres; no hay botones «+» por celda. Cada celda identificada representa una
ocurrencia concreta, no todos los ejercicios que compartan nombre.

Al confirmar se habilita **Mi registro**. Contiene texto libre por ejercicio y
semana: carga, series, RIR, back off, sensaciones o cualquier detalle que el
alumno quiera conservar. Los valores prescritos no se convierten en resultados
realizados. No hay requisitos de peso/reps para poder escribir una nota.

La semana empieza el lunes; elegir una fecha selecciona la semana que la contiene.
Las columnas de semanas de la plantilla conservan sus textos originales; no se
asigna automáticamente una de esas columnas a una fecha real. El alumno selecciona
la semana en la que registra su actividad, sin borrar las semanas anteriores.

**Dictar observación** aparece junto al nombre de cada ejercicio de cada sesión.
El texto reconocido llega a la celda editable de **Mi registro**, al final de
esa misma fila. No se abre un diálogo ni se requiere buscar el micrófono dentro
de un editor. La grilla mantiene desplazamiento interno en móvil; al dictar se
desplaza hasta la celda de destino, que también permite detener la escucha.
El reconocimiento de voz se realiza en el navegador y requiere revisar el texto
y elegir **Guardar observación** antes de salir o cambiar de semana/pestaña.
La API solo almacena texto. Sin reconocimiento disponible, las celdas permiten
escribir y el botón visible explica la limitación.

La importación muestra nombre del archivo, barra animada, etapas y tiempo
transcurrido. El porcentaje de subida proviene de eventos HTTP reales; la lectura
del documento es indeterminada porque el proveedor no informa un porcentaje.
Solo se anuncia importación completa (100%) después de recibir la grilla válida.
Drive muestra actividad indeterminada durante la descarga y lectura. Los fallos
conservan la selección para volver a intentar.

## Fidelidad y revisión

- No inventar nombres, días, cifras, ejercicios ni resultados. Celdas vacías
  permanecen vacías. El alumno elige dónde registrar su entrenamiento.
- Excel: texto, celdas combinadas, pestañas, dimensiones, colores RGB y estilo
  básico; fórmulas como valores guardados. Imágenes y gráficos en el original.
- Word: secuencia de bloques y tablas, combinaciones horizontales/verticales
  y formato directo básico; estilos heredados y diseño de página pueden variar.
- PDF: reconstrucción por IA con validación estructural. Puede diferir visualmente
  o contener errores; comparar antes de confirmar. No guardar lecturas truncadas.
  Filas ordenadas y continuaciones verticales determinan la geometría; la API
  deriva sus coordenadas y exige cobertura completa por fila, sin corregir
  superposiciones moviendo texto ni completar ejercicios ausentes.
- Mostrar avisos antes de la confirmación. El archivo original siempre está
  disponible para su dueño. La copia en Workout Agentic no se sincroniza con Drive.
- Un enlace privado no implica permiso para cambiar su visibilidad ni para
  solicitar acceso en nombre del alumno: ofrecer cargar el archivo descargado.

## API

Todos los endpoints requieren cookie, cuenta activa y acuerdo vigente; validan
`alumnoId` contra el usuario autenticado y la propiedad de la rutina. Las
mutaciones requieren CSRF. Errores esperados se devuelven como ProblemDetails.

Base: `/api/rutinas/{alumnoId}`.

| Método y ruta | Resultado |
|---|---|
| `GET /` | Lista de rutinas confirmadas, sin contenido de archivos. |
| `POST /archivo` | Multipart con un archivo; devuelve vista previa persistida. |
| `POST /drive` | JSON `{ url }`; descarga copia y devuelve vista previa. |
| `GET /{id}` | Grilla tipada, estado y celdas elegidas. |
| `GET /{id}/original` | Copia original como descarga autenticada. |
| `DELETE /{id}/borrador` | Descarta solo una importación pendiente propia. |
| `POST /{id}/confirmar` | `{ name, exerciseIds }`; confirma la selección sin modificar celdas. |
| `PUT /{id}/ejercicios` | `{ exerciseIds }`; agrega registros de filas existentes a una rutina confirmada, sin quitar IDs ni alterar notas. |
| `GET /{id}/semanas` | Semanas que tienen registros, incluso notas borradas explícitamente. |
| `GET /{id}/semanas/{lunes}` | Notas de esa semana. |
| `PUT /{id}/semanas/{lunes}/{exerciseId}` | `{ text, revision }`; devuelve nota con nueva revisión. |

`lunes` tiene formato `yyyy-MM-dd` y debe ser lunes. `revision: null` solo crea
una nota nueva. Reemplazar o borrar texto exige la revisión recibida del servidor.
Un 409 conserva el borrador y permite comparar con la versión guardada; nunca
se reintenta sobrescribiendo automáticamente. Una nota vacía expresa borrado
explícito del texto, no de las otras semanas ni del ejercicio.

Al abrir una rutina confirmada se habilitan los ejercicios identificados que
faltaban en la selección anterior. La actualización valida propiedad e IDs del
documento, une la selección y detecta cambios concurrentes. Conserva notas,
semanas y estructura; no requiere una migración de base de datos.

## Operación

Aplicar la migración nueva mediante el arranque normal de la API. La lectura de
PDF requiere la configuración Gemini existente (`Gemini:ApiKey` o `GEMINI_API_KEY`,
`Gemini:BaseUrl`). PDF elige su modelo mediante `RoutineImports:PdfModel`
(`RoutineImports__PdfModel` en producción), inicialmente `gemini-3-flash-preview`
con razonamiento mínimo, independiente de `Gemini:ModeloNlu` (ADR-0082).
Sin proveedor, responder 503 y conservar
la selección de archivo; Excel/Word y notas siguen disponibles. PDF comparte
cuota diaria y concurrencia con captura. Los fallos del proveedor consumen una
reserva de cuota. No agregar secretos a archivos versionados.

Límites y decisiones completas: [ADR-0081](../adr/0081-rutinas-importadas-y-registro-semanal.md)
y [ADR-0083](../adr/0083-dictado-por-ejercicio-y-progreso-de-importacion.md).
