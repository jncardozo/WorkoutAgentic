# ADR 0063 — Historial filtrable por día o rango de fechas

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0062.

## Contexto

Los nombres de entrenamiento se repiten entre semanas. El alumno necesita
encontrar uno por día o rango sin conocer el número interno de su planilla.

## Decisión

- El buscador muestra «Nombre del entrenamiento» y busca sobre el título
  visible, sin agregar el ID interno a los términos de búsqueda. El mensaje
  sin coincidencias propone cambiar nombre, semana o fecha.
- Agregar «Fecha de confirmación», con «Cualquier fecha», «Día puntual» y
  «Rango de días». El día usa un campo de fecha; el rango usa «Desde» y «Hasta».
  Se combinan con la búsqueda por nombre y el selector de semana.
- Comparar días civiles de Argentina, usando la misma zona horaria que el
  historial semanal. Incluir ambos extremos del rango y todas las horas del
  día elegido; una fecha UTC del día siguiente puede pertenecer al día anterior
  en Argentina. No se deduce una fecha de entrenamiento distinta.
- Las fechas vacías no restringen resultados. Un solo extremo del rango
  permite consultar desde o hasta ese día. Un rango invertido muestra un error
  accesible y pide corregirlo, sin presentar resultados como coincidencias válidas.
- Cambiar de modo limpia las fechas del modo anterior. «Limpiar filtros»
  restablece nombre, semana, fechas y modo. Los nuevos controles respetan los
  bloqueos de edición/guardado y abren los grupos con coincidencias.

## Consecuencias y validación

Cambio frontend, sin persistencia ni modificaciones de API. Verificar nombres
repetidos, combinaciones de filtros, extremos inclusivos, cambio de día en
Argentina, rango invertido y limpieza/bloqueo de controles. Ejecutar lint,
pruebas y build del frontend y revisar los campos en móvil.

Validado con 182 pruebas del frontend, lint y build de producción sin
advertencias. Revisión en navegador a 320 y 390 px con nombres repetidos:
rango inclusivo, día puntual combinado con nombre y limpieza de filtros.
Los campos de fecha se mantienen dentro del panel, sin errores de consola.
