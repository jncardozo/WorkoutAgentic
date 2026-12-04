# ADR 0077 — Técnicas implícitas y continuación de captura

- **Estado:** Aceptado (2026-12-04).
- **Amplía:** ADR-0025, ADR-0056, ADR-0071 y ADR-0076.

## Problema y requisitos confirmados

El contrato describía Observaciones como sensaciones/incidentes y no indicaba cómo
separar técnicas sin la palabra «observaciones». Una superserie podía confundirse
con el nombre del ejercicio; las cifras de un drop set, con la serie principal.
Además, la captura representaba un solo ejercicio principal por mensaje.

El alumno confirmó que las técnicas son observaciones, que sin selector se llenan
solo los campos vacíos de todas las series del ejercicio y que empezar otra serie
o ejercicio independiente termina el tramo de observación. Un complemento de
superserie permanece en la nota y no crea otra fila de ejercicio.

## Decisión

- Instruir al NLU para separar superserie/super serie/superset, biserie, triserie,
  serie gigante, drop set/dropset/drop-set, serie descendente, descarga y rest
  pause/rest-pause. Conservar términos, negaciones y detalle del complemento.
  Datos explícitamente atribuidos al principal siguen siendo suyos, aunque
  aparezcan después de «superserie». No inventar cantidad ni valores faltantes.
- Mantener Comentarios para aproximación, calentamiento y efectiva. Reutilizar
  la resolución de destino y conservación de notas de ADR-0076, incluida «última
  serie» contra el máximo real, en lugar de crear un flujo de persistencia nuevo.
- Validar antes de escribir: una técnica no puede desaparecer de las notas,
  convertirse en el nombre del complemento ni recibir sus cifras en lugar de
  cifras principales inequívocas anteriores. Los controles de cifras comprueban
  dígitos explícitos para una sola serie; no constituyen un intérprete alternativo
  ni deducen números ausentes. Rechazar selectores de otra serie absorbidos por el
  relato. Las dudas conservan el borrador y requieren aclaración.
- Agregar al JSON Schema la clave requerida nullable `siguiente_ejercicio_texto`.
  Contiene solo el sufijo literal del siguiente ejercicio principal; no un JSON
  anidado ni una transcripción reformulada. Se evita expandir el esquema de
  detalles (ADR-0056). El endpoint verifica que el sufijo exista al final y sea
  más corto, y lo interpreta como otro bloque bajo la misma exclusión por alumno.
- Máximo configurable de cinco bloques por mensaje. Cada llamada lógica reserva
  cuota antes de interpretar; fallos consumen la reserva como en capturas simples.
  «Seguir» continúa sin NLU ni cuota. No aplicar el primero antes de interpretar
  todos, ni aceptar un sufijo inventado/cíclico o una mezcla con ayuda/cierre.
- Aplicación transaccional de la secuencia completa. Un rechazo, aclaración,
  pausa o bloqueo revierte filas y estado de todos los bloques; la cuota conserva
  las reservas consumidas. Un resultado interno `Accepted` distingue aceptación
  de rechazo sin analizar mensajes de UI. Cada lote recibe una fecha distinta
  por un tick para mantener el lote vivo del último ejercicio inequívoco.
- No cambiar base de datos ni interfaz de captura de la SPA. Las observaciones
  siguen confirmándose y exportándose mediante los campos existentes.

## Verificación y límites

Regresiones de persistencia, separación de cifras, observaciones previas, destino
anterior/última serie, cambio de serie, contrato del proveedor y propagación de la
continuación. Pruebas del endpoint para sufijos inválidos, cuotas/límites y fallo
del segundo análisis; pruebas transaccionales sin aplicación parcial y del lote
vivo después de una secuencia.

Validación manual completada el 04/12/2026 con autorización explícita del usuario,
usando el prompt y esquema locales, el modelo configurado
`gemini-3.5-flash-lite` y ejemplos ficticios. El proveedor aceptó el esquema y
devolvió los resultados esperados en ocho casos:

| Caso | Resultado observado |
|---|---|
| Tríceps 12/40 con drop set 8/10 | Principal 12/40; complemento solo en Observaciones |
| Press inclinado en superserie con flexiones | Principal 12/20; «Super serie con 20 flexiones de brazo» como nota, sin filas del complemento |
| Tercera serie con drop set, luego cuarta serie | Tercera 12/40 con nota; cuarta 10/50 sin nota |
| Press con drop set seguido de remo | Datos solo del press y sufijo literal «Remo dos series 10 con 60» |
| Rest pause posterior sin destino explícito | Solo Observaciones, sin inventar cifras de entrenamiento ni nombre |
| Press inclinado, última serie, drop set | Observación sin cifras principales; `ultima_serie=true`, sin ordinal supuesto |
| Prensa con aproximación, efectiva y descarga | Ambas series 12/60; comentarios independientes; descarga solo en la segunda |
| Continuación de remo | Dos series 10/60 sin heredar la observación del press |

El caso de última serie respondió primero 503 y funcionó en un único reintento
acotado. No fue un rechazo de esquema ni un fallo semántico. La respuesta de la
prensa se conserva como regresión local del parser, pipeline y persistencia.
Las pruebas automáticas no llaman al proveedor; las comprobaciones manuales no
garantizan precisión semántica ni disponibilidad permanente del servicio externo.
