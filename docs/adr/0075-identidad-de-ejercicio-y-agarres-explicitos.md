# ADR 0075 — Identidad de ejercicio y agarres explícitos

- **Estado:** Aceptado (2026-12-03).
- **Amplía:** ADR-0016, ADR-0025, ADR-0071 y ADR-0074.

## Contexto y causa reproducida

El alumno informó que un alta de jalón al pecho con agarre prono terminó junto
al jalón con agarre supino cargado anteriormente. No se dispone del JSON/log de
esa petición de producción; la captura parcial no permite demostrar qué nombre
entregó el NLU ni si el mensaje fue clasificado como alta o actualización.

La investigación local encontró y reprodujo una vulnerabilidad de identidad:

- El alta prefería `EjercicioNormalizado` sin comprobar que preservara la variante
  de `EjercicioTexto`. Dos nombres completos distintos podían convertirse en
  «Jalón al pecho» o en el mismo agarre equivocado.
- El contador de series continuaba si coincidía ese nombre normalizado. La SPA
  también agrupaba por él. Ambas comparaciones usan el nombre completo, no su
  prefijo: la confusión ocurría cuando ya se había perdido el calificador.
- Las actualizaciones admitían coincidencia por nombre normalizado **o** literal.
  Si un mensaje de prono llegaba normalizado como supino, podía seleccionar y
  modificar las filas de supino. También podía seleccionar varias variantes por
  un nombre literal genérico compartido.

Cinco casos de regresión fallaron antes de corregir el código: nombre normalizado
genérico en ambos órdenes, agarre cambiado en la normalización, modificación de
supino mediante una actualización de prono y agarre perdido en ambos campos del
NLU. Esto prueba el mecanismo del fallo; no identifica retrospectivamente cuál
de esas salidas produjo la petición original.

Dos consultas reales con frases sintéticas genéricas y sin datos del alumno,
antes de reforzar el prompt, devolvieron 200 y nombres distintos correctos:
supino en 3,90 s y prono en 1,63 s (`gemini-3.5-flash-lite`, configuración local).
No reproducir el fallo en esas consultas no elimina la vulnerabilidad del backend.

## Decisión

- Mantener nombres libres sin catálogo obligatorio ni elección por similitud.
  El prompt exige preservar agarre, equipo, inclinación y lateralidad declarados.
- Agregar una protección determinística para agarres prono, supino y neutro,
  incluidas formas de género/plural y pronación/supinación. Son calificadores
  protegidos, no una lista cerrada de ejercicios. Otros calificadores siguen
  siendo responsabilidad de la extracción/normalización y su revisión por el alumno.
- Antes de aplicar una carga, contrastar el agarre del nombre literal, el nombre
  normalizado y el prefijo del dictado anterior a series/repeticiones/notas.
  Las observaciones posteriores no aportan agarre al ejercicio por mencionar
  una variante dentro de su relato.
- Si la normalización borra o cambia el agarre, conservar el nombre literal
  completo solo si contiene el agarre declarado y se puede comprobar como frase
  en el texto recibido, ignorando mayúsculas, acentos, separadores y espacios.
  No reconstruir una variante ni anexar calificadores deducidos.
- Si hay contradicción, varios agarres sin resolver o ambos nombres extraídos
  perdieron el agarre declarado al principio, pedir aclaración sin crear/modificar
  filas ni renovar actividad; devolver `preserveDraft=true`. Proteger también la
  resolución del nombre de un ejercicio con aclaración pendiente.
- Un alta con cantidad de series y otro agarre explícito no puede resolver una
  aclaración previa renombrando sus filas. Primero pedir que aclare ese ejercicio,
  conservando el nuevo dictado y sin consumir intentos de la pregunta viva.
- Al resolver filas por nombre, descartar agarres incompatibles y filas cuyo nombre
  normalizado/literal contengan agarres contradictorios. Si los candidatos restantes
  abarcan identidades distintas, pedir aclaración sin aplicar ninguna actualización.
  Un agarre explícito tampoco coincide con una fila histórica de agarre desconocido
  por compartir un nombre genérico.
  No usar la variante activa como reemplazo de una variante nombrada inexistente.
- Mantener la numeración: un ejercicio distinto empieza en 1; un nuevo lote del
  mismo ejercicio inequívoco continúa la numeración. Confirmar conserva ambas
  identidades y sus series en el snapshot.

## Consecuencias y validación

Sin migraciones ni cambios de UI de producción. Una normalización defectuosa puede
conservar la redacción literal en vez de la etiqueta estándar; se prioriza preservar
la variante. Las filas históricas ya mezcladas no se renombrarán automáticamente:
sus datos deben revisarse, sin adivinar intención ni alterar snapshots confirmados.

Las pruebas offline simulan deliberadamente normalizaciones defectuosas y verifican
ambos órdenes, nombres completos correctos, repeticiones/pesos originales, prono,
supino, neutro, otro ejercicio libre, continuidad de la misma variante, actualizaciones,
observaciones y filas históricas con nombres colapsados. Una integración HTTP usa
los dos dictados reportados con NLU simulado y confirma el snapshot con cuatro
series de supino y dos de prono. La prueba Angular verifica dos bloques visibles,
con sus títulos y numeración 1..4 / 1..2. Los tests no llaman al proveedor externo.

Validación final: 369 pruebas backend y 262 frontend correctas; compilación .NET
sin advertencias, lint y build Angular de producción correctos. `git diff --check`
sin errores de formato. Esta validación se realizó localmente, sin modificar la
base de producción.
