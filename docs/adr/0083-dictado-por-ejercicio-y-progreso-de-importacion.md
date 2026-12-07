# ADR 0083 — Dictado por ejercicio y progreso de importación

- **Estado:** Aceptado (2026-12-07).
- **Actualiza:** interacción y revisión de ADR-0081; conserva ADR-0082.

## Contexto

El texto «Cargando…» no permite distinguir una lectura activa de una espera
bloqueada. La selección manual con «+» y el dictado dentro de un diálogo ocultaban
el registro por ejercicio. El alumno pide un botón junto a cada ejercicio de
cada sesión y una celda al final de la misma fila.

## Decisión

- Preparar IDs de ejercicio a partir de encabezados explícitos o una indicación
  con un único nombre candidato a su izquierda. No interpretar resultados ni
  modificar nombres, orden, días, prescripciones o combinaciones del documento.
  Si no hay estructura inequívoca, pedir la columna de nombres antes de confirmar.
  Se elimina la selección con botones «+» por celda.
- Mantener cada ocurrencia por ID de celda y semana, aunque repita nombre.
  **Dictar observación** se ubica junto al nombre original; **Mi registro** contiene
  un campo de texto al final de esa fila. El ancho puede crecer para mantener
  nombre y botón contiguos; la grilla se desplaza internamente en móvil.
- Dictar activa una sola celda. Mostrar escucha, texto parcial, destino y parada;
  desplazar la grilla hasta el registro sin abrir el teclado. La transcripción
  requiere guardar explícitamente después de revisarla. Bloquear el cambio de
  ejercicio con un borrador pendiente; conservar revisión y conflictos existentes.
  Ninguna nota se convierte en captura NLU. Sin soporte de voz, permitir escritura.
- Las rutinas ya confirmadas pueden ampliar sus IDs mediante
  `PUT /api/rutinas/{alumnoId}/{routineId}/ejercicios`: solo celdas existentes con
  texto, cuenta y propietario válidos, unión aditiva y comparación de la selección
  anterior para detectar concurrencia. No se borran notas ni se modifica el layout.
  No se necesita migración. La apertura habilita filas inequívocas antes de cargar
  las notas; un error mantiene la edición bloqueada y permite reintentar.
- Mostrar progreso de subida con eventos reales del transporte XHR de Angular.
  La lectura PDF/IA y la descarga desde Drive no exponen avance fraccionario:
  mostrar actividad animada, etapa y segundos transcurridos sin inventar porcentajes.
  El 100% de importación se muestra únicamente al recibir la grilla. Un fallo
  conserva el archivo/enlace y permite reintentar. Limpiar temporizadores al terminar.

## Consecuencias

La disposición original sigue siendo revisable antes de confirmar y los
registros anteriores se conservan. El ancho visual cambia para alojar controles
y la altura crece con el texto. El alumno siempre puede comparar el original.
La identificación es limitada a estructuras reconocibles, con aclaración de
columna para formatos distintos; no se presenta como clasificación universal.
El progreso numérico corresponde a la transferencia, no a una estimación de IA.
