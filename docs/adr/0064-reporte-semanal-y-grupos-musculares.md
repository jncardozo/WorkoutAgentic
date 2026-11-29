# ADR 0064 — Reporte semanal y etiquetas de grupo muscular

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0019, ADR-0054, ADR-0062 y ADR-0063.

## Decisión

- Cada semana del historial ofrece «Ver reporte semanal». Se consulta la semana
  completa de lunes a domingo según `America/Argentina/Buenos_Aires`, aunque
  la lista tenga filtros de nombre/día. No se deduce una fecha de entrenamiento.
- La vista muestra rango, cantidad de entrenamientos, ejercicios distintos y
  series; tarjetas plegables por entrenamiento con ejercicios, grupos musculares,
  series, reps, cargas, RM y notas. El primer entrenamiento comienza abierto.
  Volver conserva el historial y sus filtros, sin modificar la captura actual.
- PDF y email PDF se generan en servidor desde las planillas confirmadas del
  alumno en el período. No incluyen sesiones parciales, planillas eliminadas ni
  datos de otros alumnos. Cada generación consulta los datos vigentes: nombres,
  etiquetas y nuevas confirmaciones/eliminaciones pueden actualizar el reporte.
- El grupo muscular es una etiqueta **explícita y opcional del alumno** por
  nombre exacto de ejercicio (ignorando solo mayúsculas y espacios redundantes).
  Se guarda en `StudentExerciseGroup`, con clave alumno/ejercicio. No se infiere
  por nombre, título de entrenamiento, catálogo aproximado ni IA. Las variantes
  no se fusionan. Sin etiqueta se muestra «Sin especificar».
- «Asignar grupo»/«Editar grupo» abre un único campo opcional de hasta 120
  caracteres. La etiqueta se reutiliza en las otras semanas del mismo alumno.
  Es metadata de los reportes semanales, independiente de los snapshots
  inmutables; no reescribe series ni modifica exportaciones individuales.
- Agregar una migración nueva para la tabla. Las planillas existentes siguen
  disponibles y no reciben etiquetas inventadas.
- Reutilizar el transporte de correo configurado. Comprobar disponibilidad
  antes de pedir destinatario; el envío requiere acción explícita, bloquea
  duplicados y conserva el destinatario ante error. Los controles de PDF/email
  se bloquean mientras existe una edición de etiqueta pendiente.
- Los endpoints pertenecen al grupo autenticado de planillas, con acuerdo,
  propiedad del alumno y CSRF en las mutaciones. Asignar un grupo requiere que
  el ejercicio aparezca en alguna planilla confirmada visible del propio alumno.

## Validación

Cubrir límites de semana en Argentina, aislamiento de alumnos, borrado lógico,
etiquetas persistentes, snapshots individuales intactos, errores de correo y
adjunto idéntico al PDF descargado usando un proveedor simulado. Revisar
paginación de notas largas y diseño móvil. Ejecutar build/tests backend y
lint/tests/build frontend antes de publicar en dev.

Validado con 293 pruebas backend y 189 frontend. La ejecución general inicial
en paralelo sufrió timeouts por contención del equipo; las suites completas
pasaron al ejecutarlas separadas y con concurrencia reducida. Lint y build
frontend correctos. La migración generada coincide con el modelo EF y se prueba
con bases temporales. El correo se valida con un transporte HTTPS simulado,
sin enviar emails reales.

Se renderizaron y revisaron las tres páginas del PDF de prueba, incluyendo la
continuación de notas largas. Revisión en navegador con datos ficticios a
320 y 390 px: acceso desde una búsqueda, reporte completo, asignación de grupo,
correo no configurado y retorno preservando filtro/borrador. Sin errores de
consola durante esa revisión.
