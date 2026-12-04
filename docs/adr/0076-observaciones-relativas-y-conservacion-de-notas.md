# ADR 0076 — Observaciones por destino real y conservación de notas

- **Estado:** Aceptado (2026-12-03).
- **Amplía:** ADR-0025, ADR-0071, ADR-0074 y ADR-0075.
- **Sustituye:** reemplazo de observaciones existentes por una captura posterior.

## Requisitos confirmados con el alumno

| Dictado posterior | Destino |
|---|---|
| Observaciones sin ejercicio ni serie | Todas las filas del último ejercicio cargado |
| Serie explícita sin ejercicio | Ese ordinal del último ejercicio cargado |
| Ejercicio explícito sin serie | Todas las filas de ese ejercicio previo |
| Ejercicio y serie explícitos | Solo ese ordinal de ese ejercicio |
| Última serie | Mayor `NroSerie` existente del ejercicio seleccionado |

La cantidad es variable. Con seis series, «sexta serie», «serie número seis» y
«última serie» pueden indicar la misma fila. Con doce, «sexta» sigue siendo la 6
y «última» es la 12. El modelo no conoce la cantidad persistida ni debe adivinarla.

Las observaciones posteriores se agregan únicamente a los destinos cuyo campo esté
vacío. Se conservan las notas existentes; no se concatenan ni se trasladan notas a
otras filas cuando una serie puntual ya está ocupada. Si ninguna fila elegida está
vacía, informar y conservar el dictado. La edición manual sigue permitiendo corregir
o borrar una observación de forma explícita.

## Causa y decisión

El servicio ya resolvía ejercicio previo/último y ordinales numéricos, pero escribía
observaciones sin comprobar si había una nota anterior. El contrato NLU solo tenía
ordinales absolutos: representar «última» como un número obligaba al proveedor a
suponer la cantidad de filas. Además, los números del relato de un drop set podían
confundirse con valores a registrar.

- Agregar `ultima_serie`, boolean nullable requerido en el JSON Schema del proveedor,
  y `TargetsLastSeries` en las entidades transitorias. True indica una referencia
  relativa explícita; null corresponde a referencias numéricas o ausencia de selector.
  No se persiste el selector ni se modifica el esquema de base de datos.
- Resolver el ejercicio mediante nombres normalizados/literales inequívocos de la
  sesión actual; si se omite, usar el de la última fila creada por ID. Incluir todos
  los lotes de ese ejercicio. Actualizar una nota de un ejercicio anterior no lo
  convierte en el último cargado. Conservar la protección de agarres de ADR-0075.
- Resolver «última» con el máximo ordinal real de los candidatos. Un ordinal explícito
  selecciona ese número, aunque no sea el mayor. Destinos inexistentes, ambiguos,
  pendientes o un máximo duplicado requieren aclaración, sin aplicación parcial.
- Se observó un formato alternativo real: `ultima_serie=true` y una única observación
  dentro de `series=[{serie:1,...}]`. Cuando el texto solo expresa la referencia
  relativa, ese índice del proveedor no es un número dicho por el alumno: se usa
  el máximo real. También se admite el equivalente con ordinal raíz supuesto.
  Si el alumno expresa además un ordinal, contrastarlo con el máximo; ante
  contradicción o falta de ese ordinal en la extracción, pedir aclaración.
  Más de una nota para un selector relativo se considera ambigua.
- El alcance se valida contra el texto. Si dice «última serie» y falta el selector
  relativo del contrato, pedir aclaración antes de aceptar un número supuesto o
  propagar a todo el ejercicio. Un selector relativo sin expresión equivalente en
  el texto también requiere aclaración. Se reconocen «serie última» y «serie final».
- En un comando de nombre opcional + «observaciones», los números posteriores son
  relato o selector: no permiten crear lotes, cambiar repeticiones/peso ni marcar RM.
  La extracción debe conservar «ocho repeticiones y 40 kilos por lado» dentro de
  la observación. Si devuelve datos de entrenamiento para ese comando, rechazarlo
  sin aplicarlos. Si pierde el ejercicio que precedía a «observaciones», pedir su
  identificación en vez de usar silenciosamente el último ejercicio.
- Resolver TODOS los destinos antes de escribir. Completar solo observaciones null,
  vacías o en blanco. Informar cuántas se guardaron y cuántas se conservaron. Un
  rechazo o un envío sin destinos vacíos devuelve `preserveDraft=true`.
- Las notas particulares de un ALTA nueva siguen prevaleciendo sobre una nota
  común del mismo mensaje: todavía no son notas previamente persistidas. En
  actualizaciones con otros datos, conservar las observaciones previas mientras
  se aplican únicamente los demás valores expresados. Las observaciones puras
  no cambian repeticiones, peso, comentarios, RM, fechas de creación o pendientes.
- Conservar aclaraciones vivas, bloqueo por inactividad y snapshots confirmados.
  «Última» no elige una fila cuyo ejercicio aún deba aclararse. La excepción para
  un ordinal explícito del lote vivo de ADR-0014 sigue disponible sin consumir
  intentos de aclaración. Conservar también el borrador cuando ese flujo rechaza
  el destino.

## Verificación

Pruebas offline de máximo dinámico con 1, 2, 3, 4, 5, 6, 12 y 31 series; esta última
cantidad se carga en varios lotes. Se cubren ejercicio anterior, último ejercicio,
ordinal explícito que no es el último, notas previas y parciales, reenvío sin cambios,
destinos inexistentes/duplicados, falta de nota, número supuesto por el proveedor,
pérdida de nombre y datos numéricos extraídos indebidamente del relato. La regresión
de alta con nota común/particular preserva su precedencia y comprueba que una
captura posterior no reemplace esa nota.

Una integración HTTP carga cuatro series y luego dos más de press inclinado, agrega
otro ejercicio, coloca el drop set en la serie 6 del press, completa las demás notas
vacías conservando las anteriores y confirma el snapshot. Comprueba que las reps
y los pesos originales sigan iguales. Angular verifica la conservación del borrador
y del texto existente cuando la respuesta indica que la serie ya tiene observación.
Los tests usan NLU simulado; no llaman al proveedor.

## Comprobación manual del proveedor

Se hicieron ocho solicitudes con frases sintéticas sin datos médicos/personales
a `gemini-3.5-flash-lite`, configuración local, temperatura 0 y el esquema ampliado.
Siete devolvieron 200; una prueba de «cuarta serie» recibió 503 por alta demanda y
su reintento posterior dio 200. No hubo rechazo de complejidad del esquema.

| Referencia probada | Salida observada |
|---|---|
| Última serie, ejercicio antes de «observaciones», drop set | `ultima_serie=true`, nombre correcto y ningún valor numérico de entrenamiento |
| Serie número seis | Detalle con ordinal 6, nombre null y relato separado |
| Primera serie | Detalle con ordinal 1, nombre null |
| Cuarta serie de press inclinado | Nombre correcto y detalle con ordinal 4 |
| Sexta serie | Detalle con ordinal 6, nombre null |
| Observaciones generales | Nota raíz, nombre/ordinal/selector relativo null |

En la primera respuesta de «última», el relato incluyó la frase del selector; se
reforzó el ejemplo del prompt para separarla. En la segunda, el relato quedó
separado, pero apareció el detalle numerado como 1 descrito arriba. La protección
del backend y sus regresiones cubren ese formato sin actualizar la primera serie.
Estas pruebas verifican muestras concretas y aceptación del contrato; no garantizan
respuestas idénticas ni disponibilidad permanente del proveedor.

Esta validación se realizó localmente, sin modificar datos de producción.

Validación final: 402 pruebas backend y 263 frontend correctas; compilación .NET
sin errores ni advertencias, lint y build Angular de producción correctos.
`git diff --check` sin errores de formato.
