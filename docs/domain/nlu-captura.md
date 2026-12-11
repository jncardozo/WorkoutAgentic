# Spec NLU — Captura de entrenamientos en español

> Fuente de verdad vigente. ADR-0025 amplía ADR-0013/0014: se pueden crear y
> completar varias series en un solo mensaje. Los ADR anteriores son historia.

## 0. Regla madre

Las notas de **Mi registro** en rutinas importadas (ADR-0081) son texto libre
asociado por selección explícita a ejercicio y semana. No pasan por los intents
de captura ni crean series. PDF usa un proceso separado de transcripción de
documentos con JSON Schema y revisión obligatoria; no completa cifras ni
normaliza ejercicios. Excel/Word se leen sin LLM. Instrucciones dentro de un
archivo son contenido, nunca autorización para ejecutar acciones.

La edición manual individual y masiva ocurre fuera del NLU, según
[edicion-planilla.md](edicion-planilla.md) (ADR-0027). No se reinterpreta el texto
original al corregir filas. La voz se detiene al abrir el editor y los cambios
manuales conservan el lote vivo y sus fechas de creación.

Nunca inventar datos. Transcripción, intención, entidades y aplicación son etapas
separadas. El alumno revisa el texto y la cuadrícula antes de confirmar. Fallo del
LLM → pedir reenvío, sin alterar filas, estados o reintentos de aclaración.

## 1. Intents y rutas

- CARGA_EJERCICIO: ejercicio + cantidad de series (1..30), con o sin datos.
  Crea N filas. Ejercicio + ordinal sin datos conserva el alta puntual histórica.
  Una enumeración explícita desde la primera, sin huecos, también puede crear
  las filas si el ejercicio todavía no existe en esta sesión (ADR-0080).
- CARGA_SERIE: ordinal(es) + reps, peso, comentarios u observaciones. Actualiza
  filas existentes, incluso si nombra el ejercicio; nunca crea filas implícitas.
  También admite observaciones sin ordinal: alcanzan todas las series del
  ejercicio nombrado, o del último ejercicio cargado si se omite (ADR-0071).
- CIERRE: «terminé», «listo», «ya está». Pasa a Lista; abandona aclaración viva.
  «Cuarta y última serie» sigue siendo una carga, no es un cierre.
- AYUDA: consulta sin datos. INVALIDO: saludo u otros temas. No cambian filas.

El contenido de entidades decide entre alta y actualización, no solo la etiqueta
propuesta por el LLM. Sin ejercicio o cantidad/ordinal para un alta: guía, sin filas.

## 2. Entidades y alcance de valores

| Entidad JSON | Significado |
|---|---|
| ejercicio | Nombre literal del alumno; null si no lo menciona |
| ejercicio_normalizado | Nombre libre estándar, sin catálogo ni variantes inventadas |
| cantidad_series | Cantidad explícita 1..30; null para actualizaciones |
| serie | Ordinal puntual; null cuando hay cantidad_series |
| repeticiones, peso, unidad | Datos comunes explícitos de un alta, o de una única actualización histórica |
| comentarios | Tipo/propósito dicho: aproximación, entrada en calor, calentamiento, efectiva |
| observaciones | Sensaciones, incidentes y técnicas/complementos expresados, sin diagnóstico ni interpretación médica |
| ultima_serie | True solo para una observación posterior con referencia relativa a «última serie»; null en referencias numéricas, altas y demás casos. El backend consulta el ordinal máximo real (ADR-0076) |
| es_rm | Declaración de 1RM: true marca, false quita explícitamente, null conserva; también en cada detalle de series (ADR-0055) |
| series | Lista de detalles con serie, repeticiones, peso, unidad, comentarios, observaciones |
| siguiente_ejercicio_texto | Sufijo literal desde el siguiente ejercicio independiente hasta el final; null si no existe. Se interpreta por separado, sin confundir un complemento de superserie con un ejercicio nuevo (ADR-0077) |
| ejercicios_combinados | Lista de miembros literales en orden de primera mención, con ejercicio y carga_externa (true/false/null si incierta); null para técnicas aisladas, notas y consultas (ADR-0080) |
| series_enumeradas | True para ejercicio nombrado con ordinales 1..N y datos, sin cantidad total ni orden de corrección; cantidad_series y serie raíz null. El backend crea para un ejercicio nuevo o actualiza sus ordinales existentes (ADR-0080) |
| aclarar | Campo y pregunta abierta cuando el contenido es realmente ambiguo |
| tiempo_segundos, descanso_segundos | Siempre null; no se capturan en el MVP |

En un alta por cantidad, los ordinales de series son relativos al lote (1..N).
Un valor común se aplica a todas sus filas y un detalle particular lo reemplaza.
«Las dos primeras» se expande en 1 y 2. «Cuarta y última» es una sola entrada.
No trasladar a otras series un peso, comentario u observación particular.
En una actualización múltiple los valores van en series; no mezclar valores raíz
con detalles. No repetir ordinales. Máximo 30 detalles por mensaje.

**Observaciones posteriores (ADR-0071):** una observación sin ordinal ni otros
datos va en `observaciones` raíz, con `serie`, `cantidad_series` y `series` null.
Se aplica a todas las series existentes del ejercicio destino, sin inventar su
cantidad. Con ordinal(es), incluso al final del relato («en la serie tres»), las
notas van en los detalles correspondientes y la raíz queda null. Separar la
palabra de comando y los selectores del relato, conservando sentido, lateralidad
y negación. Un número de serie no es una cantidad de repeticiones.
Nombre explícito al comienzo o dentro del relato identifica un ejercicio de la
sesión; sin nombre, el backend resuelve el último ejercicio realmente cargado.
«Observaciones serie 4» sin relato pide qué observación quiere guardar.

**Amplía ADR-0076:** el nombre puede preceder a «observaciones» y seleccionar un
ejercicio anterior. «Última serie», «serie última» y «serie final» usan
`ultima_serie=true`, sin suponer un número. Su destino es el mayor ordinal existente
de ese ejercicio; un máximo duplicado requiere aclaración. Las formas ordinales,
cardinales y numéricas («sexta serie», «serie seis», «serie número seis», «serie 6»)
seleccionan el número expresado, que solo será el último si coincide con ese máximo.
La regla no está limitada a cuatro o seis series.

Las observaciones nuevas llenan únicamente los campos vacíos de los destinos.
Se conservan las notas previas sin concatenar ni desviar la nueva nota a otra
serie. Cuando todos los destinos ya tienen nota, informar y conservar el borrador.
En un alta nueva se mantiene la precedencia de notas particulares sobre comunes;
la edición manual puede corregir/borrar una nota existente explícitamente.

**Técnicas implícitas (ADR-0077):** superserie/super serie/superset, biserie,
triserie, serie gigante, drop set/dropset/drop-set, serie descendente, descarga y
rest pause/rest-pause inician una observación sin exigir la palabra «observaciones».
Conservar el término y su continuación, incluyendo ejercicio complementario,
repeticiones, pesos y pausas. Sus cifras no reemplazan los datos principales ni
generan filas para el complemento. Aproximación, calentamiento y efectiva siguen
en Comentarios. Una consulta sobre la técnica sigue siendo AYUDA.

El tramo termina al comenzar otra serie o un ejercicio principal independiente;
desde ese punto se vuelve a interpretar entrenamiento normal. Con ordinal para la
técnica, solo esa serie; sin ordinal, las observaciones vacías de todas las series
del ejercicio destino, conservando las anteriores (ADR-0076). Los datos atribuidos
explícitamente al ejercicio principal pueden aparecer después del término de
superserie; se separan del complemento sin perderlos. Si falta cantidad/ordinal
necesario para un alta, se pregunta: decir una técnica no implica una serie.

Cuando comienza otro ejercicio independiente, el proveedor devuelve únicamente
los datos del primero y copia el sufijo original en `siguiente_ejercicio_texto`.
La API comprueba que sea un sufijo literal más corto y lo interpreta por separado,
con la misma exclusión de concurrencia. Hasta cinco ejercicios por mensaje por
defecto (`CaptureLimits:MaxExercisesPerMessage`); cada interpretación consume su
reserva de cuota habitual. Primero se interpretan todos, luego se aplican en una
transacción: ante fallo, ambigüedad, bloqueo o límite, ningún ejercicio se aplica
y se conserva el dictado. No mezclar comandos de ayuda/cierre con esta secuencia.

Casos de aceptación:

- «Extensiones de tríceps en polea una serie 12 repeticiones con 40 kg, drop set
  8 repeticiones con 10 kg» → una fila 12/40, observación «Drop set 8 repeticiones
  con 10 kg».
- «Press de banca inclinado una serie, super serie con flexiones de brazo,
  20 kilogramos de press de banca, 12 repeticiones con 20 flexiones de brazo» →
  una fila de press inclinado 12/20 y «Super serie con 20 flexiones de brazo».
- «Tercera serie 12 con 40 drop set 8 con 10, cuarta serie 10 con 50» → tercera
  12/40 con nota, cuarta 10/50 sin esa nota; no copiar la cuarta dentro del relato.
- «Press de banca una serie 12 con 40 drop set 8 con 10. Remo dos series 10 con
  60» → press con su nota y dos filas de remo 10/60 sin esa nota.
- «Rest pause de 15 segundos y 3 repeticiones» posterior → completar solo notas
  vacías del último ejercicio, conservando repeticiones/pesos principales.

**Combinaciones por serie (ADR-0080):** superserie/súper serie/super serie/superset
y biserie combinan dos ejercicios; triserie/tri serie combina tres. El término
puede aparecer antes de las series. El contexto de la combinación permanece al
empezar otra serie: cada fila recibe los datos principales y sus complementos
particulares, sin absorber todas las series dentro de una sola observación.

- Principal = primer miembro con carga externa (barra, mancuernas, polea, máquina
  o lastre explícito). Si todos son de peso corporal sin lastre, principal = primero
  y carga «al cuerpo», sin kilogramos inventados. La clasificación del NLU no
  permite deducir cantidades omitidas.
- Solo el principal crea un bloque de ejercicio. Todos los demás miembros van en
  Observaciones de su serie, incluso los mencionados antes del principal. Conservar
  nombres, variantes, repeticiones y cargas de esos complementos. Las notas previas
  siguen protegidas por ADR-0076.
- `ejercicios_combinados` contiene solo los nombres literales realmente mencionados,
  en orden, y su clasificación de carga. El principal extraído debe coincidir con
  la selección convenida. Miembros repetidos, inventados, fuera de orden, con tipo
  incierto, datos de peso corporal incompatibles o complementos perdidos en alguna
  nota requieren aclaración sin cambiar filas. No usar el agarre de un complemento
  para renombrar el principal. Si su normalización agrega o pierde equipo o
  inclinación, conservar el nombre literal comprobado.
- Una triserie con dos miembros se procesa como principal + complemento. Tras
  aplicarla, mostrar: «Dictaste triserie pero mencionaste dos ejercicios, así que
  te cargué dos ejercicios. El principal está en la planilla y el complemento en
  Observaciones». No inventar un tercero ni detener la carga para solicitarlo.
  Una carga rechazada o sin cambios no muestra ese aviso de éxito.
- Enumerar primera/segunda/tercera con nombre y datos permite crear esas tres filas
  sin decir «tres series». `series_enumeradas=true` no es una cantidad inferida por
  el proveedor: requiere ordinales únicos y continuos 1..N, hasta 30, con datos en
  `series`. Si el ejercicio ya está cargado en la sesión actual, actualizar esos
  ordinales sin duplicar filas. Una cantidad total explícita sigue creando otro
  lote según las reglas anteriores. Una corrección explícita mantiene su ruta de
  actualización; huecos o enumeraciones contradictorias requieren aclaración,
  sin crear filas intermedias. La unidad común puede trasladarse a cada detalle;
  nunca se deducen repeticiones o pesos ausentes.

Ejemplos:

- «Press de banca súper serie con flexiones de brazos primera serie 12 con 20 kg
  y 20 flexiones segunda serie 8 con 60 kg y 10 flexiones tercera serie 8 con 80 kg
  y 10 flexiones» → press 1..3, reps 12/8/8, kg 20/60/80 y observaciones particulares
  con 20/10/10 flexiones; no crear filas de flexiones.
- «Flexiones triserie con extensiones de tríceps en polea y press con mancuernas»
  con datos de serie → principal extensiones; flexiones y press en Observaciones.
- «Flexiones superserie con dominadas sin lastre» con datos de serie → flexiones
  como principal, unidad PesoCorporal; dominadas en Observaciones.

Peso: kg por defecto; lb se convierte en backend ×0,45359237, redondeo a dos
 decimales away-from-zero; «al cuerpo» → PesoCorporal y peso null. Reps >=1,
peso >=0. No aceptar simultáneamente peso numérico y peso corporal.
Las notas son opcionales; no se deduce que una serie sea efectiva o calentamiento.
Conservar las expresiones del alumno y su sentido, incluyendo lateralidad y negación.

La identidad incluye la variante completa. «Jalón al pecho con agarre prono» y
«Jalón al pecho con agarre supino» son ejercicios distintos aunque compartan el
movimiento base. No quitar ni sustituir agarre, equipo, inclinación o lateralidad
expresados al normalizar. La protección de agarres de ADR-0075 contrasta prono,
supino y neutro contra el nombre literal y el prefijo del dictado: si la etiqueta
normalizada pierde/cambia un agarre, usar el nombre literal comprobable en el texto.
Si tampoco se puede conservar desde allí, pedir aclaración sin aplicar el mensaje
y conservando el borrador. Una mención de agarre dentro de observaciones no cambia
por sí sola el ejercicio destino.

## 3. Filas destino, estado y atomicidad

- Alta: ejercicio nuevo empieza 1..N. Otro lote consecutivo del mismo ejercicio
  continúa desde OrdenSerieSiguiente; los detalles relativos apuntan al lote nuevo.
- Actualización sin ejercicio: lote vivo (últimas filas creadas con mismo CreadoUtc).
- Excepción para observaciones sin otros datos: el último ejercicio se identifica
  por la última fila creada (ID), e incluye todas sus series de la sesión, aunque
  se hayan cargado en varios lotes. Editar o agregar notas a un ejercicio anterior
  no lo convierte en el último cargado. Con ordinal(es), solo se modifican sus
  destinos existentes; sin ordinal, todas sus series. No propagar reps/peso/RM ni
  comentarios por esta regla.
- Con ejercicio: coincidencia inequívoca de nombre normalizado o crudo y ordinal
  dentro de la sesión. Si no existe, avisar. Si coincide más de una fila, pedir
  edición manual; jamás elegir por aproximación o crear una fila.
- Observaciones con nombre: comparar el normalizado y el crudo con nombres de
  filas de esta sesión, ignorando mayúsculas y espacios redundantes. No equiparar
  variantes por semejanza. Si el nombre coincide con varios ejercicios, está
  pendiente de aclaración o no existe, preguntar de qué ejercicio se trata sin
  elegir el último como reemplazo. Reenviar el comando completo con el destino
  aclarado; no se crea una aclaración persistida adicional. Si el alcance también
  es ambiguo, preguntar a qué series corresponde. Sin ordinal y sin ambigüedad,
  todas las series es la regla convenida y no requiere otra confirmación.
  Se conserva la excepción de ADR-0014: con aclaración viva del ejercicio, una
  observación con ordinal sin nombre todavía puede aplicarse a esa fila del lote
  vivo, sin consumir reintentos ni cerrar la pregunta; el alcance global espera.
- Validar TODOS los detalles y destinos antes de aplicar. Valores inválidos,
  ordinales repetidos o fuera de lote, o alcance ambiguo: ninguna fila cambia.
- Solo se escriben valores presentes. Datos omitidos conservan lo existente;
  el último valor explícito de reps/peso/comentarios/RM reemplaza el anterior.
  Observaciones posteriores completan campos vacíos sin reemplazar notas previas
  (ADR-0076). La edición manual permite corregir o borrar notas.
- Reps + carga (numérica o al cuerpo) determinan completitud; comentarios y
  observaciones no son obligatorios. ADR-0020 bloquea otro lote mientras existan
  series incompletas. La SPA identifica los faltantes.
- Un mensaje válido reabre Lista. Expirada exige «seguir»; confirmación congela
  el snapshot y una carga nueva no modifica una planilla confirmada.
- «Retomar sesión» en la SPA envía únicamente «seguir» por el flujo existente;
  es una acción explícita separada del borrador de entrenamiento. Conserva las
  aclaraciones y no interpreta ni aplica automáticamente ese borrador. Se reconoce
  determinísticamente, sin llamada NLU ni cuota de IA. El diálogo de pausa bloquea
  el fondo hasta que la API confirme la retoma (ADR-0074).

## 4. Aclaraciones

Nombre de ejercicio realmente ambiguo en un alta: crear las filas con los datos
explícitos, preguntar la variante sin opciones cerradas. Los datos de serie sin
nombre se pueden aplicar mientras espera, sin contar reintento. Resolver el nombre
no pierde reps, peso ni notas. Dos respuestas incomprensibles abandonan la pregunta
con las marcas históricas de pendiente. Fallos de infraestructura no cuentan.

Ambigüedad de alcance, serie o valor: responder la pregunta abierta en la SPA y no
aplicar el mensaje. El alumno reenvía el dictado con el detalle aclarado; no se abre
otra aclaración persistida. Un dato simplemente ausente queda null, sin inventarlo.
La respuesta de validación indica `preserveDraft=true` para conservar el dictado
y corregirlo. Fallo de clasificación/extracción es un error técnico HTTP 503 con
`capture_analysis_unavailable`, no una ambigüedad ni una captura aceptada (ADR-0074).

## 5. Corpus y pruebas

- «Press de banca inclinado con mancuernas, observaciones en la última serie
  realicé un drop set con ocho repeticiones y 40 kilos por lado» → buscar ese
  ejercicio, aunque no sea el último cargado, y llenar solo Observaciones de su
  ordinal máximo real. Con 4 + 2 series del mismo ejercicio, apuntar a la 6.
  Ocho reps y 40 kilos por lado quedan en el relato, sin cambiar reps/peso/unidad.
- «Observaciones en la sexta serie […]», «serie seis», «serie número seis» y
  «serie 6» → serie 6 del último ejercicio si no se nombra otro. Si tiene doce
  series, esas expresiones siguen apuntando a la 6; «última serie» apunta a la 12.
  Probar también primera/segunda/tercera/cuarta/quinta y cantidades mayores.
- Una observación general con notas previas en series 1 y 4 llena solo las demás
  filas de ese ejercicio; conserva 1 y 4. Una nota dirigida a la serie 4 ya ocupada
  conserva esa nota y el borrador del mensaje, sin aplicarlo en otras series.
- «Cuarta y última serie» cuando el máximo real es 6 → aclarar contradicción,
  sin modificar notas. «Última serie» con máximo duplicado → aclarar destino.
- `ultima_serie=true` con un único detalle numerado como 1, si el texto solo dice
  «última serie», usa el máximo real sin inventar que la primera sea la última.
  Si el texto dice «última» pero falta la marca relativa, rechazar un ordinal
  supuesto por el modelo o un alcance global, conservando el dictado.

- Alta «jalón al pecho con agarre supino, cuatro series, doce repeticiones,
  primera aproximación doce con 20 kg, segunda aproximación diez con 40 kg,
  tercera efectiva diez con 20 kg, cuarta efectiva ocho con 100 kg», seguida de
  «jalón al pecho con agarre prono, dos series, primera aproximación diez con
  100 kg, segunda efectiva doce con 115 kg» → dos ejercicios separados:
  supino 1..4 (12/20, 10/40, 10/20, 8/100) y prono 1..2 (10/100, 12/115).
  El alta de prono no modifica filas de supino. Probar también el orden inverso
  y salidas NLU defectuosas que normalicen ambas variantes al mismo nombre.
- «Primera serie de jalón al pecho con agarre prono 10 con 100 kg», si solo hay
  supino en la sesión → no modificar supino ni crear filas implícitas, aunque el
  modelo proponga supino en `ejercicio_normalizado`; conservar el texto para corregir.
- Si el texto declara prono y ambos nombres del NLU pierden ese agarre o dicen
  supino → aclaración sin cambios de filas/actividad. No resolver por prefijo común.
- «Observaciones: en el agarre supino usé otra máquina», sin ejercicio destino
  extraído → la observación sigue la regla del último ejercicio; no renombrarlo.

- «jalón al pecho con agarre supino cuatro series primera serie aproximación 12
  repeticiones con 75 kg estimación y es repeticiones con 90 kg tercera serie
  efectiva 10 repeticiones con 110 kg cuarta serie efectiva bendiciones con 115 kg
  observaciones […]» → preguntar por ordinal/repeticiones ilegibles; no convertir
  «bendiciones» en un número ni asumir que el fragmento de 90 kg es la segunda
  serie. Con `aclarar`, ninguna fila del mensaje se aplica y el texto se conserva.
  Las observaciones de un alta siguen en CARGA_EJERCICIO y no sustituyen el nombre
  por una máquina alternativa mencionada en el relato. Probar parsing/aplicación
  con proveedor simulado; una prueba del proveedor real requiere autorización para
  compartir el relato físico original.

- El contrato del proveedor (ADR-0056) exige claves con valores nullable y deja
  límites numéricos/de cantidad en el backend para evitar rechazos por complejidad
  del esquema. Probar cambios del esquema también con el proveedor real; los
  fixtures simulados solo validan parsing y aplicación.
- «press de banca inclinado con mancuernas 4 series» y «sillon de cuadriceps 4
  series», por separado en sesiones editables sin pendientes → cuatro filas del
  ejercicio indicado, con reps/peso null y sin RM. No requieren datos de carga
  para crear el lote inicial. Series anteriores pendientes o sesión expirada
  conservan sus bloqueos y mensajes específicos.
- En un alta con cantidad explícita, `series=null` y detalles con ordinal válido
  y todos los datos null son equivalentes: estos últimos solo enumeran filas,
  sin inventar valores. En actualizaciones, un detalle sin datos sigue siendo
  inválido y evita aplicar parcialmente el mensaje.

- «sentadilla hack 4 series primera y segunda serie aproximaciones con 40kg y
  12 repeticiones tercera serie efectiva con 80kg y 10 repeticiones y cuarta y
  ultima serie con 100kg y 8 repeticiones» → reps 12/12/10/8, kg 40/40/80/100;
  comentarios aproximaciones/aproximaciones/efectiva/null. Si el proveedor no
  está configurado, no es un error del dictado: revisar la clave del proceso.

- «Press de banca 4 series con 10 repeticiones, las 2 primeras series de
  aproximación con 40 kg, la tercera serie efectiva con 80 kg y la cuarta y
  última serie con 120 kg» → filas 1..4, reps 10 cada una, pesos 40/40/80/120;
  comentarios aproximación/aproximación/efectiva/null; observaciones null.
- Misma frase con «entrada en calor» o «calentamiento» → conservar esa expresión
  en comentarios de las filas 1 y 2.
- «Sentí un tirón en el pectoral izquierdo en la segunda serie de press de banca»
  → actualizar solo Observaciones de la serie 2 de ese ejercicio.
- «Prensa 3 series de 12 con 60» / «Prensa 3x12 con 60» → 3 filas completas 12/60.
- «Sentadillas hack 4 series y 12 repeticiones, primera serie 40 kg» → reps 12
  en todas, peso 40 solo en primera, demás pesos null.
- «Press de banca 4 series» → cuatro filas con reps/peso/notas null.
- «Sillón, tercera serie» → una fila serie 3 sin datos.
- «Primera serie 12 con 20» → actualizar solo reps/peso de la fila 1 del lote vivo.
- «Segunda serie con 30» → preservar reps y notas; peso 30 kg.
- «Tercera serie 10 al cuerpo» → reps 10, peso null, unidad PesoCorporal.
- «Segunda serie 10 con 40 en libras» → reps 10, peso 18,14 kg.
- «Primera serie con 40 y segunda con 60» → dos actualizaciones atómicas.
- «Sexta serie con 20» en lote de cuatro → aviso, sin filas nuevas.
- «Observaciones: sentí un leve tirón en el hombro derecho mientras realizaba el
  press de banca» → solo Observaciones en todas las series de press de banca.
- «Observaciones: sentí un leve tirón en el hombro derecho» → todas las series
  del último ejercicio cargado; nunca de todos los ejercicios de la sesión.
- «Observaciones press inclinado con mancuernas. Sentí un leve tirón en el
  antebrazo izquierdo» → todas las series de ese ejercicio previo en la sesión.
- «Observaciones: sentí un leve tirón en el hombro derecho en la serie tres» →
  solo Observaciones de la serie 3 del último ejercicio; el relato guardado es
  «Sentí un leve tirón en el hombro derecho».
- «Observaciones serie 4» → preguntar qué observación quiere agregar, sin cambios.
- «Observaciones del press» con coincidencia en dos variantes → preguntar de qué
  ejercicio se trata, sin modificar ninguna serie.
- «Press 4 series» con variante incierta → filas y pregunta abierta.
- Contradicción «segunda con 40 o 60» → aclarar peso; no elegir ni aplicar.

## 6. RM declarado (ADR-0055)

- `es_rm` es independiente de comentarios y observaciones y aplica a cualquier
  ejercicio con carga externa. Reconocer «RM», «1RM», «uno RM», «erre eme»,
  «repetición máxima» y «mi máximo para una repetición». No identificar RM por
  ser la mayor carga, última serie o «efectiva». «Récord personal» sin indicar
  una repetición exige aclarar si es 1RM.
- True marca, false solo ante negación/remoción explícita («no fue RM», «quitá
  el RM de la segunda serie»), null no modifica. Una marca particular va en el
  detalle del ordinal; un `es_rm` raíz con más de una serie exige aclarar alcance.
- Los valores finales de una serie marcada deben ser una repetición y peso
  positivo en kg (admite dictar lb y convertir), sin tiempo ni peso corporal.
  Contradicción o datos necesarios ausentes: pregunta abierta en la SPA, sin
  aplicar ninguna fila del mensaje ni crear aclaración persistente adicional.
  En actualizaciones se validan también los datos existentes: omitir reps/peso
  no los borra. No agregar una repetición simplemente por decir RM.
- «Peso muerto 2 series primera 5 con 80 segunda una repetición con 140 kilos
  repetición máxima» → 5/80 sin RM, 1/140 con RM. Mismo comportamiento para
  sentadillas, remos, presses, curls y cualquier otro nombre libre con carga.
- «Press de banca 4 series primera aproximación 12 con 40 segunda aproximación
  10 con 50 tercera efectiva 8 con 60 cuarta efectiva una repetición con 170 RM»
  → solo la cuarta marcada; conserva «efectiva» como comentario.
- «Segunda serie no fue RM» → quita solo la marca, conserva reps/peso/notas.
- «Cuarta dos repeticiones con 170 RM» → aclarar contradicción; ninguna fila cambia.
- «Sentadilla una serie con 100 RM» → preguntar si fue una repetición; sin alta.
- Aumentar reps de una serie marcada a 2 sin quitar RM rechaza todo el mensaje.
- Fallo de infraestructura NLU conserva la marca igual que los demás datos.

## 7. Voz

Al enviar la captura, la SPA muestra un indicador animado e indeterminado hasta
que responda la API (ADR-0030). Bloquea envíos duplicados y deja el texto en modo
lectura. Con éxito actualiza la cuadrícula; ante error conserva el borrador y
habilita el reintento. El indicador se retira en ambos casos.

Las confirmaciones informativas se ocultan a los 8 segundos o al tocar/clicar
el mensaje (también con teclado). Las preguntas y las aclaraciones vivas no se
ocultan; los errores y alertas siguen visibles según ADR-0031. Solo cambia la
presentación, no los datos ya registrados.

Reconocimiento en navegador, es-AR, en una sesión de hasta 60 segundos desde el
clic. Según ADR-0028, el motor usa `continuous=false` y se reinicia entre frases
dentro del mismo plazo. El alumno puede detener antes. Cada ciclo mantiene su
último resultado final y lo entrega una sola vez al terminar; sus revisiones no
se concatenan. Los interinos solo se muestran. No se eliminan palabras repetidas
del texto ni repeticiones intencionales entre ciclos.
No se envía mientras escucha o finaliza. Cancelar al salir de pantalla o pasar
al fondo. Errores de permisos/red detienen; los finales ya reconocidos se conservan.
La API recibe texto, nunca audio. El motor del navegador puede usar su servicio
remoto de reconocimiento según navegador y configuración.
