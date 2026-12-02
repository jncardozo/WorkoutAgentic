# ADR 0071 — Observaciones posteriores por ejercicio y serie

- **Estado:** Aceptado (2026-12-02).
- **Amplía:** ADR-0025 y la especificación NLU.

## Contexto

El alumno necesita agregar observaciones después de dictar sus series, tanto al
último ejercicio como a otro cargado previamente. Exigir siempre un ordinal
rechazaba las notas del ejercicio completo. Usar solo el último lote tampoco
permitía referirse a una serie cargada en un lote anterior del mismo ejercicio.

## Decisión

- Interpretar observaciones posteriores como actualizaciones de filas existentes.
  Sin ordinal, usar `observaciones` raíz, `serie/cantidad_series/series=null` y
  los demás datos ausentes null. No ampliar el JSON Schema del proveedor.
- El nombre, al inicio o dentro del relato, selecciona un ejercicio de la sesión
  actual. Si se omite, seleccionar el de la última fila creada por ID. Incluir
  todas las series de ese ejercicio, aunque provengan de varios lotes. Una edición
  no cambia ese orden. Sin ordinal, la nota se aplica a todas; con ordinal(es),
  únicamente a sus destinos existentes. No completar ni inventar ordinales.
- Extraer el relato separado de la palabra de comando y de los selectores de
  destino, conservando sentido, lateralidad y negaciones. Sin relato, preguntar
  qué observación quiere agregar. No convertir el ordinal en reps.
- Resolver nombres normalizados/crudos contra las filas de esta sesión, ignorando
  mayúsculas y espacios redundantes. Sin semejanza difusa ni catálogo cerrado.
  Un nombre inexistente o que corresponde a varias variantes requiere aclaración
  en la SPA. Nunca usar el último ejercicio como reemplazo de uno explícito que
  no se pudo resolver. Un ejercicio pendiente también requiere aclaración.
  Se conserva ADR-0014: un ordinal del lote vivo sin nombre puede recibir datos
  mientras la pregunta por ejercicio sigue viva, sin consumir reintentos. Esta
  excepción no habilita observaciones globales sobre un ejercicio sin resolver.
- Las preguntas de destino/alcance no crean otro estado persistido: el alumno
  reenvía el comando completo aclarado, como en el resto de actualizaciones NLU.
  El mensaje explica cómo hacerlo. Sin ordinal y con destino inequívoco no se
  pregunta si aplica a todas: es la regla expresamente acordada con el usuario.
- Solo observaciones sin otros datos admiten el nuevo alcance por defecto.
  Comentarios, reps, peso y RM conservan sus reglas. No crear filas, renumerar,
  cambiar fechas de creación ni tocar datos no intervenidos. El último relato
  explícito reemplaza Observaciones según la semántica existente de ADR-0025.
- Mantener validación atómica de todos los destinos. Un ordinal inexistente o
  duplicado impide toda la actualización. Mantener los bloqueos de sesión
  pausada/confirmada y el snapshot inmutable.

## Verificación

Pruebas de interpretación del contrato y aplicación sobre SQLite: último ejercicio,
ejercicio previo, ordinal al final, varios ordinales, lotes continuados, tiempos
de creación iguales, nombres ambiguos/inexistentes, falta de relato/destino,
conservación de otros datos y snapshots. Las pruebas con salida NLU simulada
verifican parsing y aplicación; la interpretación del prompt requiere proveedor real.

Verificación local: solución .NET compilada sin errores ni advertencias y 341
pruebas aprobadas, incluidas las de integración del endpoint de captura y su
proyección a la grilla.

Validación real autorizada el 2026-12-02 con `gemini-3.5-flash-lite`, usando el
prompt y esquema actuales: seis casos aprobados. Observaciones sin ordinal con
ejercicio en el relato o al inicio devolvieron la nota raíz y el nombre correcto;
sin nombre devolvieron ejercicio null para que la sesión resuelva el último.
«En la serie tres» produjo únicamente el detalle de la serie 3, separado del
relato. «Observaciones serie 4» pidió el texto faltante sin inventar la nota.
Una carga de cuatro series de doce con veinte kilos conservó cantidad y valores.
Los ejemplos fueron sintéticos; las credenciales no se imprimieron ni guardaron
en fixtures. Esta comprobación puntual complementa las pruebas locales y no
garantiza respuestas idénticas ni disponibilidad permanente del proveedor.
