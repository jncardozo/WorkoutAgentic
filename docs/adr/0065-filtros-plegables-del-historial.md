# ADR 0065 — Filtros plegables del historial

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0062 y ADR-0063.

## Contexto

Los filtros de nombre, semana y fechas ocupan demasiado espacio al consultar
el historial, especialmente desde un teléfono.

## Decisión

- Iniciar el panel de filtros minimizado. Un botón con icono, texto y flecha
  permite «Mostrar filtros» o «Minimizar filtros», con `aria-expanded` y
  `aria-controls`. Los campos ocultos no reciben foco por teclado.
- Minimizar solo cambia la presentación: conserva valores, resultados y
  borradores de edición. Mantener el estado del panel mientras exista la vista.
- Cuando haya filtros aplicados, mostrar «Filtros activos» en el botón y
  conservar visibles el conteo y «Limpiar filtros», incluso con el panel cerrado.
  Los errores de fechas también permanecen visibles para evitar una lista vacía
  sin explicación. Limpiar respeta el bloqueo de edición/guardado existente.

## Consecuencias y validación

Cambio local de presentación y estado de Angular, sin cambios de API ni datos.
Verificar plegado/restauración, conservación de filtros y resultados, limpieza
con panel cerrado y visibilidad de errores. Ejecutar pruebas, lint y build web.

Validado con 21 pruebas del componente de historial, lint y build de producción
sin advertencias.
