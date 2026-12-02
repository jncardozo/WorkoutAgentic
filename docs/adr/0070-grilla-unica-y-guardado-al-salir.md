# ADR 0070 — Grilla única y guardado de fila al salir

- **Estado:** Aceptado (2026-12-02).
- **Reemplaza:** la presentación móvil de ADR-0058 y ADR-0059.
- **Amplía:** ADR-0027 y ADR-0032.

## Contexto

El alumno solicita trabajar únicamente con la grilla y evitar desplazarse hasta
la última columna para guardar una corrección. La prueba móvil con tarjetas y
selector de vistas se retira. La confirmación de la planilla debe seguir siendo
explícita y distinta del guardado de un registro parcial.

## Decisión

- Mostrar la misma grilla agrupada por ejercicio en móvil y escritorio, sin
  selector Tarjetas/Grilla ni editor embebido. Conservar el editor completo
  «Editar entrenamiento» y su guardado múltiple explícito.
- En la primera columna, separar el número de serie del botón de edición: un
  lápiz circular de 44 px, con espacio interior/exterior, estados de interacción,
  foco visible y nombre accesible que identifica serie y ejercicio.
- Una edición inline modificada se guarda mediante el PUT individual existente
  al hacer clic, tocar o mover el foco fuera del conjunto de grillas. Pasar entre
  celdas, tocar otra tabla o desplazarla no guarda. Salir sin cambios solo cierra
  la edición. Guardar y Cancelar siguen disponibles como alternativa explícita.
- Validar antes del envío, sin inventar datos ni corregir RM automáticamente.
  Guardar no confirma la planilla ni modifica otras series.
- Bloquear los controles durante el envío y evitar peticiones duplicadas.
  Una validación fallida, error de red o rechazo de API conserva el borrador y
  muestra el problema. El mismo borrador fallido no se reintenta por los eventos
  posteriores de un mismo gesto: el alumno puede corregirlo o pulsar Guardar.
- Proteger los borradores de operaciones que reemplazan datos y de consultas en
  vuelo. Invalidar consultas anteriores al guardar para evitar que una respuesta
  antigua reemplace los datos recién guardados.

## Verificación

Pruebas de salida con clic/tacto/foco, edición de reps/peso/RM/notas, navegación
entre campos, desplazamiento interno, cancelación, salida sin cambios, errores
de validación/red/conflicto, envíos duplicados y consultas antiguas.
Sin cambios de esquema, contratos de API ni snapshots confirmados.

Verificado con lint, compilación de producción y 237 pruebas del frontend.
Chrome con datos simulados en 320/360/390/768/1280 px: botón circular de
44 × 44 px, sin desbordamiento de página; guardado con clic y toque real,
foco entre campos sin guardar y cancelación sin petición.
