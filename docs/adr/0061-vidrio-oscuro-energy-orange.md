# ADR 0061 — Acabado de vidrio oscuro con Energy Orange

- **Estado:** Aceptado (2026-11-28).
- **Amplía:** ADR-0032, ADR-0039, ADR-0046 y ADR-0058.

## Contexto

El usuario solicita aplicar el acabado de vidrio del mockup conservando los
colores actuales. Glass UI sirve como referencia de materiales; sus componentes
React no corresponden al frontend Angular de la SPA.

## Decisión

- Implementar el acabado con SCSS y variables CSS compartidas, sin dependencias
  adicionales. Mantener Energy Orange (`#ff6a00`), marca, tipografías y colores
  semánticos de advertencia y error.
- Usar superficies oscuras con un reflejo superior, bordes claros finos, radios
  consistentes y sombras suaves. El fondo de la planilla incorpora luz naranja
  estática; no se agregan animaciones decorativas.
- Dar al encabezado existente un marco flotante. Captura, menú de cuenta,
  historial y diálogos usan desenfoque limitado a esas superficies. Las tarjetas
  contenedoras de edición no llevan filtros, transformaciones ni recorte para
  conservar la barra fija de guardado móvil y su relación con el teclado.
- Limitar la regla que oculta el encabezado y retira márgenes al editor de
  pantalla completa. Las tarjetas embebidas conservan el marco principal de la
  app; en pantallas menores de 360 px, Mi cuenta usa un ícono con nombre accesible.
- Mantener campos, tablas y tarjetas de serie sobre fondos sólidos. El selector
  móvil Tarjetas/Grilla indica la selección mediante tinte y borde naranja.
- Las superficies son opacas por defecto. Solo habilitar transparencias cuando
  el navegador soporte `backdrop-filter` o su variante WebKit. La preferencia
  `prefers-reduced-transparency: reduce` restaura fondos opacos y elimina el
  desenfoque; la impresión también lo desactiva. Respetar movimiento reducido.
- Conservar navegación, acciones, textos, borradores, confirmaciones y estados.
  La barra inferior ilustrada en el mockup no se introduce. El historial sigue
  siendo modal/panel y la edición móvil conserva Tarjetas/Grilla.

## Consecuencias y validación

Cambio de presentación frontend, sin contratos, NLU, migraciones ni recursos
remotos nuevos. La pantalla de acceso mantiene su composición y animaciones;
los reportes conservan su formato de impresión.

Validación realizada con lint, 168 pruebas del frontend y build de producción
sin advertencias. Revisión en navegador con datos ficticios en memoria a
320, 390, 768 y 1280 px: sin scroll horizontal de página, tablas con scroll
interno, edición y guardado explícito con barra fija, marco del editor completo,
menú de cuenta, ayuda, historial y diálogo de confirmación. Sin errores de
consola durante esa revisión.

Los fondos de campos y tablas se comprobaron opacos en el navegador. La
alternativa sin soporte y las preferencias de transparencia están definidas en
CSS; su revisión visual en otros motores, la posición sobre un teclado nativo
y el rendimiento final se completan con prueba en dispositivos reales.
