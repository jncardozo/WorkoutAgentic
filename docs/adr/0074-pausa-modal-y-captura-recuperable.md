# ADR 0074 — Pausa modal y captura recuperable

- **Estado:** Aceptado (2026-12-03).
- **Amplía:** ADR-0068, ADR-0069 y ADR-0025.

## Contexto

Un alumno encontró su entrenamiento pausado al volver a iniciar sesión. Retomar
demoró y un dictado posterior devolvió «No pude leer bien esos datos». La pausa
pertenece a la carga persistida, no a la autenticación: iniciar sesión no renueva
las dos horas de actividad. El aviso inline podía pasar inadvertido.

El endpoint consultaba al NLU y reservaba presupuesto incluso para «seguir».
La retoma dependía así de la latencia, disponibilidad y cuotas de Gemini. Los
fallos de clasificación se respondían como HTTP 200 con un mensaje informativo;
la SPA borraba el texto al recibir esa respuesta. Esto no demuestra qué fallo
del proveedor ocurrió en la solicitud original.

## Decisión

- Sustituir el aviso inline por un diálogo modal obligatorio. Bloquear el fondo
  con `showModal`, conservar foco accesible y no ofrecer cancelar ni permitir
  cerrarlo con Escape/Atrás. Usar `closedby=none`, prevenir `cancel` y restaurarlo
  si un WebView emite un cierre mientras sigue siendo obligatorio.
- Mantener el diálogo hasta una retoma explícita y una respuesta que indique
  que ya no hay pausa. Una consulta o una retoma en otra pestaña no sustituye
  esa acción. Durante el envío, impedir duplicados; ante error, mostrarlo dentro
  del mismo diálogo y permitir reintentar. Conservar dictado y borradores de edición.
- Retomar con el endpoint existente y el comando completo «seguir», reconocido
  determinísticamente antes del NLU y sin reservar cuota de IA. Mantener acceso,
  CSRF, rate limit y exclusión mutua. Repetir «seguir» con una aclaración viva no
  responde a ella ni consume sus intentos.
- Si falla clasificación o extracción, devolver HTTP 503 con código
  `capture_analysis_unavailable` antes de aplicar estado, filas o actividad.
  No exponer detalles internos del proveedor al alumno; registrar el motivo en
  el log del pipeline. Los intentos reales al NLU siguen consumiendo presupuesto.
- Para rechazos de validación/ambigüedad sin aplicar datos, devolver
  `preserveDraft=true` en la respuesta de captura. La SPA conserva el texto para
  corregirlo. Los fallos HTTP también lo conservan; las capturas aceptadas siguen
  vaciando el cuadro. La pausa detectada en la respuesta conserva su protección.
- El prompt distingue observaciones incluidas en un alta de observaciones
  posteriores. Fragmentos ilegibles de voz exigen aclaración, sin reconstruir
  números u ordinales por contexto ni reemplazar el ejercicio por la máquina
  mencionada en las observaciones.

## Consecuencias y validación

Sin migraciones ni cambios en autenticación. Se elimina una llamada externa por
retoma y se puede retomar aun con la cuota de interpretación agotada. No se promete
un tiempo total de respuesta de la API: red y disponibilidad del servicio siguen
influyendo.

Pruebas de API: retoma sin NLU/cuota, presupuesto agotado, aclaraciones conservadas
incluso al repetir, errores sin cambios de filas/estado/actividad, propagación de
fallos de extracción y dictado ambiguo sin aplicación parcial. Las pruebas usan
fixtures offline, incluidos dos resultados reales reducidos; no vuelven a llamar
al proveedor ni acreditan por sí solas su calidad general.

Pruebas de SPA: diálogo obligatorio, bloqueo y duplicados, fallos y reintento,
borradores de captura y edición, respuestas tardías y aceptación explícita aunque
otra consulta ya vea actividad. Revisión en navegador a 360 px con datos sintéticos:
Escape no cierra, controles bloqueados, estado de retoma y habilitación al finalizar.
La ruta y los datos de la revisión se retiraron del código entregado.

Validación final: 353 pruebas backend y 261 frontend correctas; compilación .NET,
lint y build de producción Angular sin advertencias.

La consulta de logs de Railway respondió «RailQL is not enabled for this account».
Tras la autorización específica del alumno, las tres consultas externas devolvieron
200. El primer ajuste del prompt pidió solo reps de la cuarta serie e infirió el
ordinal 2; la revisión final reforzada ya preguntó por ordinal/reps de los 90 kg
y reps de la cuarta, sin generar el ordinal 2. El backend bloquea el mensaje entero
y conserva el dictado por esa aclaración. Se agregaron las dos respuestas reales
reducidas a la regresión offline. No atribuir el incidente a timeout, cuota o salida
corrupta sin los registros originales.
Ver [investigación](../investigacion-pausa-captura.md).
