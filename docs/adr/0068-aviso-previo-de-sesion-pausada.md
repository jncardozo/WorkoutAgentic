# ADR 0068 — Aviso de sesión pausada antes del dictado

- **Estado:** Aceptado (2026-11-30).
- **Amplía:** ADR-0004 y ADR-0009.

## Contexto

La pausa por inactividad se evaluaba recién al procesar un mensaje. La consulta
de sesión mostraba el estado persistido anterior, y el alumno podía dictar todo
su entrenamiento antes de enterarse de que debía enviar «seguir». La SPA también
borraba ese texto al recibir la respuesta informativa de pausa.

## Decisión

- Compartir la regla de inactividad entre la captura y la proyección de sesión.
  Exponer `resumeRequired` e `inactivityExpiresUtc` en el DTO; las consultas
  siguen siendo de solo lectura, sin actualizar la actividad ni expirar registros.
  Mantener el límite estricto de más de dos horas para EnCurso y
  EsperandoAclaracion, el bloqueo de Expirada y el tratamiento existente de Lista.
  Serializar los tiempos UTC con zona explícita, incluso tras leer SQLite.
- Mostrar un aviso persistente encima del cuadro de dictado con «Retomar sesión».
  Mientras esté pausada, bloquear dictado nuevo y envío de entrenamientos, con
  explicación accesible. El botón envía solo «seguir» por el endpoint existente;
  nunca concatena ni envía automáticamente el borrador del entrenamiento.
- Esperar la respuesta del servidor, bloquear solicitudes duplicadas y conservar
  el texto, las filas y las aclaraciones. Si falla la retoma, mantener el aviso y
  permitir reintentar. Mostrar el mensaje recibido al retomar para conservar las
  instrucciones de cualquier aclaración pendiente.
- Avisar al alcanzar el vencimiento informado, comprobarlo también al tocar
  dictar/enviar y actualizar la disponibilidad al recuperar foco o visibilidad.
  Si vuelve sin conexión, pedir reintentar la comprobación antes de habilitar la
  captura. Detener el dictado en curso conservando los resultados finales.
- Las comprobaciones no reemplazan borradores abiertos. Ignorar consultas que
  empezaron antes de una nueva captura/retoma. Si el servidor detecta la pausa
  al recibir una captura, conservar el texto en el cuadro para que pueda reenviarse
  después de retomar explícitamente.

## Consecuencias y validación

No hay migraciones ni cambios de autenticación o interpretación del entrenamiento.
El botón reutiliza el flujo NLU existente y puede informar sus errores sin perder
el borrador. La lectura periódica no prolonga una sesión inactiva.

Verificar vencimiento y frontera de dos horas, estados excluidos, consulta sin
escritura, retoma con aclaración pendiente, aviso previo, regreso desde segundo
plano, protección de borradores, errores/reintentos y respuestas tardías.

Validado con 301 pruebas backend y 223 frontend, lint y build de producción
sin advertencias. Revisión en navegador a 320 px con datos sintéticos: aviso
visible antes de la captura, controles bloqueados, estado «Retomando sesión…» y
habilitación posterior del cuadro y los controles. La ruta temporal se retiró.
