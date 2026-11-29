# ADR 0062 — Historial semanal con búsqueda y progresión plegable

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0046, ADR-0054 y ADR-0060.

## Contexto

El historial acumula entrenamientos de varias semanas. Se necesita encontrar
uno por nombre dentro de una semana y reducir la cantidad de entradas visibles.
Las gráficas por ejercicio también necesitan una opción para minimizarse.

## Decisión

- Agrupar el historial de lunes a domingo usando la fecha de confirmación
  convertida a `America/Argentina/Buenos_Aires`. Las etiquetas de fecha y hora
  del historial usan esa misma zona. No se deduce una fecha de entrenamiento
  distinta. Las semanas y sus entrenamientos se ordenan del más reciente al
  más antiguo, con ID descendente como desempate.
- Abrir inicialmente la semana más reciente y plegar las anteriores. Cada
  cabecera muestra rango y cantidad de entrenamientos y permite desplegar o
  minimizar. Solo se montan las entradas de los grupos abiertos.
- Ofrecer búsqueda por nombre o número de planilla, ignorando mayúsculas,
  acentos y espacios sobrantes, combinable con un selector de semana. La
  búsqueda abarca todas las semanas salvo que se seleccione una. Los grupos
  con coincidencias se abren al modificar los filtros. Mostrar cantidad de
  resultados, ausencia de coincidencias y una acción para limpiar filtros;
  el contador general conserva el total confirmado.
- Proteger el borrador de renombrado bloqueando filtros y plegado durante la
  edición o el guardado. Mantener selección del snapshot, confirmación de
  eliminación, manejo de errores y foco del modal. Si desaparece la semana
  seleccionada al eliminar entrenamientos, volver a todas las semanas.
- Mostrar las gráficas de carga abiertas inicialmente, con «Minimizar gráficas»
  y «Ver gráficas» para plegar/restaurar toda la sección. La vista PDF de
  impresión conserva las gráficas completas, sin este control.

## Consecuencias y validación

Presentación y estado local de Angular, sin cambios de API ni persistencia.
Verificar fechas limítrofes en UTC/Argentina, semanas que cruzan el año,
orden, filtros combinados, borradores y restauración de gráficas. Ejecutar
lint, pruebas y build del frontend y revisar la presentación móvil.

Validado con lint, 177 pruebas y build de producción sin advertencias. La
revisión en navegador usó 156 entrenamientos ficticios repartidos en 52 semanas
a 320, 390 y 1280 px: agrupación inicial, búsqueda con acentos omitidos, filtro
combinado de semana, ausencia de coincidencias, limpieza de filtros, plegado
con teclado y restauración de gráficas. Sin errores de consola en esa revisión.
