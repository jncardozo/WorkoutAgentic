# ADR 0079 — Borrado masivo visible en la planilla

- **Estado:** Aceptado (2026-12-04).
- **Amplía:** ADR-0078.

## Contexto y decisión

Los alumnos no distinguen «Eliminar todos» como una acción disponible porque se
presenta como un enlace pequeño sobre fondo oscuro. Convertirlo en un botón con
icono de papelera, borde y fondo rosados, texto «Eliminar todos los registros» y
área táctil de al menos 48 px. En móvil ocupa el ancho del bloque de acciones.
El naranja continúa reservado para acciones principales como confirmar.

Mantener el borrado en dos pasos: el primer botón solicita confirmación; solo
«Sí, eliminar todo» ejecuta la operación. La confirmación muestra dos botones
visibles, incluido Cancelar. Se conservan eventos, bloqueos, condiciones de
visibilidad y persistencia. No se modifica TypeScript ni la API.

El estilo reutilizable se define junto a los botones compartidos; la plantilla
solo aplica clases y el icono decorativo. La etiqueta accesible sigue siendo
texto, independiente del color y del icono.

## Verificación

Lint, build de producción sin advertencias y 264 pruebas del frontend aprobadas.
Revisión en navegador con datos ficticios a 390 y 320 px: botón visible, controles
de confirmación de 48 px y sin desbordamiento horizontal. El primer clic muestra
la pregunta; Cancelar restaura el botón y conserva las siete series de prueba.
