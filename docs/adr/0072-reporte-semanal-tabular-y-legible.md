# ADR 0072 — Reporte semanal tabular y legible

- **Estado:** Aceptado (2026-12-02).
- **Amplía:** ADR-0064.

## Contexto

El profesor reportó dificultad para asociar ejercicios, series, repeticiones y
notas en el PDF semanal. El listado de líneas no tenía columnas ni jerarquía
suficiente, y la paginación por cantidad fija de líneas separaba un nombre de
ejercicio de sus series.

## Decisión

- Presentar cada entrenamiento con nombre y fecha de confirmación en Argentina.
  Cada ejercicio tiene encabezado, grupo muscular declarado y cantidad de series.
- PDF A4 vertical: tabla por ejercicio con Serie, Reps, Carga, RM, Comentarios y
  Observaciones. Tipografía regular/negrita, contraste para impresión, márgenes,
  separación entre columnas y fondos alternados permiten seguir cada fila.
- Medir el texto con anchos de Helvetica antes de distribuirlo en columnas.
  Ajustar notas, nombres y palabras largas sin truncar datos. Los valores ausentes
  conservan su significado; RM e incompletitud tienen indicadores y leyenda.
- Paginar por altura de los bloques. Conservar el ejercicio completo cuando cabe
  en una página; nunca dejar su cabecera sin datos. Si continúa, repetir nombre,
  cabeceras y contexto del entrenamiento. Las notas que exceden una página se
  dividen conservando referencia de serie, reps/carga/RM y marca de continuación.
- La vista web utiliza la misma organización por columnas. En móvil, las filas
  se adaptan a bloques con etiquetas y notas a todo el ancho, manteniendo una
  sola representación de los datos y la relación semántica entre filas/cabeceras.
- Conservar origen confirmado, agrupación, orden, metadatos explícitos, permisos,
  descarga y envío. El adjunto se genera con la misma función que el descargable.
  No modificar snapshots, contratos, captura, NLU ni esquema de base de datos.
- Mantener intactas las exportaciones individuales: la fuente en negrita se
  habilita solo en el constructor PDF usado por el reporte semanal.

## Verificación

Probar asociación de notas por fila, ejercicios sin cortes innecesarios,
continuación de notas extensas, palabras sin espacios, encabezados largos,
datos faltantes, carga corporal y RM. Renderizar y revisar todas las páginas
de las muestras antes de entregar. Verificar la vista web en móvil y escritorio,
además de las suites backend/frontend, lint y compilación.

Validado con 346 pruebas backend y 238 frontend aprobadas, lint y compilación
correctos. Se renderizaron y revisaron las nueve páginas de dos PDFs sintéticos
(ejemplo representativo y notas extensas), con comprobación de límites de texto.
Chrome en 320/360/390/768/1280 px: filas adaptadas, notas asociadas a cada serie,
sin desbordamiento horizontal, sin errores de ejecución y descarga PDF correcta.
