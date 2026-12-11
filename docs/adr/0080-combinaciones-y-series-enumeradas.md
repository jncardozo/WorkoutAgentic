# ADR 0080 — Combinaciones por serie y altas desde ordinales

- **Estado:** Aceptado (2026-12-04).
- **Amplía:** ADR-0025, ADR-0056, ADR-0075, ADR-0076 y ADR-0077.

## Causa y requisitos confirmados

Un dictado que anuncia superserie antes de enumerar las series podía activar el
control de observaciones aisladas: toda la continuación se interpretaba como nota.
Sin cantidad total, los ordinales con datos se dirigían además a actualizar filas
que todavía no existían. El control anterior exigía encontrar el nombre principal
antes del término técnico, por lo que impedía seleccionar correctamente un miembro
posterior con carga externa cuando el primero era de peso corporal.

El usuario confirmó: principal = primer ejercicio con carga externa (barras,
mancuernas, poleas y máquinas); si todos son corporales, el primero «al cuerpo».
Los demás miembros van a Observaciones de su serie, incluso los mencionados antes
del principal. Una triserie con solo dos nombres se carga y avisa, sin inventar el
tercero. Los ordinales expresados pueden crear las filas sin exigir cantidad total.

## Decisión

- Extender el JSON Schema con dos claves requeridas y nullable:
  `ejercicios_combinados`, lista de objetos con `ejercicio` literal y
  `carga_externa` boolean nullable; y `series_enumeradas`, boolean nullable.
  Son metadatos transitorios; no se persisten ni requieren migraciones. Mantener
  las claves internas de los miembros requeridas para limitar estados del esquema.
- El NLU clasifica los miembros, conserva su orden original y separa las cifras
  principales de las notas. Superserie, súper serie, super serie, superset y
  biserie indican dos miembros; triserie y tri serie indican tres. El contexto
  de la combinación permanece al empezar otra serie; sus datos se separan por fila.
- Comprobar los miembros contra el texto literal y su orden, unicidad y tamaño.
  Verificar que el principal sea el primero externo o el primero corporal cuando
  todos lo sean. Una clasificación incierta o una extracción contradictoria pide
  aclaración sin cambios. No hay catálogo ni emparejamiento por similitud.
- Cada serie debe conservar el término técnico y los nombres de sus complementos
  en su observación efectiva. Si se pierde una nota o un miembro, rechazar el
  mensaje completo. Las notas particulares prevalecen sobre la nota común del
  mismo mensaje; las observaciones previamente guardadas siguen protegidas.
- Proteger el agarre contra el nombre literal del principal, sin mezclar agarres
  de complementos. Si la normalización agrega, pierde o cambia los modificadores
  de equipo o inclinación comprobados, conservar ese literal. La regla no produce
  variantes nuevas ni selecciona otro miembro para corregir una etiqueta.
- En combinaciones enteramente corporales, los datos principales usan
  PesoCorporal con peso null. La clasificación no autoriza inventar kilos ni reps.
- Una enumeración requiere nombre, ordinales únicos y continuos 1..N, hasta 30,
  y detalles sin datos numéricos comunes. La unidad común se distribuye a los
  detalles. Huecos, duplicados, cantidad simultánea u órdenes explícitas de
  corrección no habilitan un alta inferida.
- Consultar la sesión actual antes de aplicar: si ya existe ese ejercicio mediante
  la coincidencia inequívoca vigente, actualizar sus ordinales. Si no existe,
  convertir la enumeración a un lote de las N filas expresadas. Cantidades totales
  explícitas conservan el alta/continuación anterior. Validar otra vez RM y datos
  del lote antes de crear filas; no omitir pausa, aclaraciones ni completitud.
- Mostrar el aviso solo después de una operación aceptada y efectiva:
  «Dictaste triserie pero mencionaste dos ejercicios, así que te cargué dos
  ejercicios. El principal está en la planilla y el complemento en Observaciones».
  El aviso se entrega mediante el mensaje existente de la SPA. No se crean dos
  bloques principales ni se anuncia éxito ante pausa, rechazo o una nota sin cambios.

## Evidencia y verificación

Regresiones del dictado reportado: tres filas de press 12/8/8, kg 20/60/80 y notas
con 20/10/10 flexiones. Casos corporales, dos/tres miembros con carga, reordenación
del principal, límites 30/31, metadatos corruptos, notas incompletas, agarres,
conservación de observaciones y actualización sin duplicados. Pruebas del endpoint
incluyen confirmación/snapshot con las mismas notas y aviso de triserie incompleta.

Validación autorizada con Gemini `gemini-3.5-flash-lite`, esquema local y ejemplos
ficticios: ocho ejemplos distintos obtuvieron respuesta 200. Incluyen tres series
tras «súper serie», corporal primero, todos corporales, dos ejercicios cargados,
triserie de dos miembros, enumeración común y regresión de drop set. Dos llamadas
devolvieron 503 y respondieron en un único reintento acotado por ejemplo; no hubo
rechazo del esquema. Un caso propuso «con barra» sin haberlo dicho: se agregó la
protección y regresiones del nombre literal, en vez de aceptar ese equipo supuesto.
Una respuesta real de superserie se reproduce localmente por parser y persistencia.

Las pruebas automáticas no llaman al proveedor. La validación manual del esquema
no garantiza disponibilidad ni precisión semántica permanente del servicio.
El cambio visual de borrado masivo (ADR-0079) es independiente de esta corrección.
