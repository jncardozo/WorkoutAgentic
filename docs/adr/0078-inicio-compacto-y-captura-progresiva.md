# ADR 0078 — Inicio compacto y prioridad visual de la captura

- **Estado:** Aceptado (2026-12-04).
- **Amplía:** ADR-0032, ADR-0061 y ADR-0074.

## Contexto

Los alumnos encuentran difícil identificar la acción principal al entrar. El
encabezado con nombre completo, los controles secundarios y el panel de captura
ocupan demasiado espacio antes de las series. El usuario aprobó una distribución
más simple y pidió conservar el naranja, los efectos de vidrio y las animaciones
actuales, protegiendo las correcciones funcionales recientes.

## Decisión

- Encabezado compacto con la marca original, saludo por primer nombre, título
  «Tu entrenamiento de hoy», estado y actualización. Una planilla confirmada
  utiliza «Tu entrenamiento» sin atribuirle la fecha de hoy. El historial y la
  cuenta mantienen sus acciones y diálogos; en móvil la cuenta conserva su nombre
  accesible aunque el control muestre solo el icono. Actualizar continúa disponible.
- «Dictar ejercicio» utiliza el estilo primario existente cuando no hay borrador.
  Con texto, «Revisá tu dictado» y «Agregar a la planilla» toman prioridad, mientras
  «Volver a dictar» pasa a un control secundario. El envío vacío queda oculto con
  `hidden`, y reaparece con texto o durante una captura. Se conserva el mismo
  elemento de textarea y los mismos eventos, condiciones de bloqueo y handlers.
  No se envía automáticamente al reconocer voz ni al escribir.
- Ayuda y borrado como controles secundarios de al menos 44 px. Entrada a 16 px,
  textos de ayuda principales a 14 px y títulos entre 20 y 28 px. El borrador
  puede ampliarse verticalmente. El estado «En curso» sustituye «Capturando» para
  distinguir una sesión abierta de un micrófono que está escuchando.
- Las tarjetas conservan todas las columnas y acciones: series, reps, peso, RM,
  Comentarios y Observaciones. Los nombres completos mantienen sus variantes.
  En móvil la tabla conserva scroll interno, sin desbordar la página. Las series
  preceden al progreso compacto y a las acciones de edición/confirmación para
  acercar los registros al formulario, conservando la información de completitud.
- Reutilizar los tokens de vidrio oscuro, naranja, degradados, brillo y estados
  semánticos. Mantener los campos y tablas opacos. Se conservan las alternativas
  sin transparencia y el movimiento reducido; la animación del micrófono también
  se desactiva con esa preferencia. No agregar bibliotecas ni animación decorativa.
- Los únicos derivados nuevos de TypeScript son el primer nombre y la presencia
  de texto para presentación. Sin cambios a contratos, reconocimiento de voz,
  reglas de sesión, interpretación, persistencia ni migraciones en este rediseño.

## Verificación

- Suite frontend, lint y build de producción; se conserva el presupuesto de
  estilos, reutilizando el botón primario en lugar de duplicar su implementación.
- Las regresiones existentes verifican pausa/retoma, borrador ante error, bloqueo
  durante dictado/envío/edición, edición de notas, historial y confirmación. Se
  actualizan sus etiquetas visibles sin retirar esas comprobaciones.
- Nueva regresión: el paso de escribir a revisar y volver a vacío conserva el
  mismo textarea, mantiene el foco al escribir y no dispara peticiones de captura.
- Revisión de la aplicación compilada en navegador a 320, 390, 768 y 1280 px, con
  respuestas ficticias en memoria: encabezado, campos, ausencia de overflow de
  página, nombres completos, carga, edición de observaciones, historial, pausa y
  retoma, confirmación y entrada a reportes. Sin errores de consola observados.

La revisión visual usa datos ficticios y no reemplaza las pruebas de la API ni una
comprobación física del micrófono y del teclado en Android/iOS. La lógica de voz
se verifica con el reconocedor simulado de la suite, sin pedir permisos de audio
en el navegador de revisión. Los cambios anteriores de técnicas NLU (ADR-0077)
permanecen separados de esta decisión de presentación.
