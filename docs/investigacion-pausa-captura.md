# Investigación de pausa y fallo de captura — 2026-12-03

## Evidencia disponible

El alumno informó inicio de sesión, pausa por inactividad, demora al retomar y
rechazo de un dictado multiserie. Las capturas muestran la carga actualizada el
2 de diciembre a las 21:42 y pausada el 3 a las 13:34; después figura Capturando,
con la respuesta «No pude leer bien esos datos». Son horas visibles en las
capturas, no tiempos medidos por la API ni pruebas de cuánto demoró una petición.

## Hallazgos confirmados en el código

1. La inactividad corresponde a `SesionCaptura.UltimaActividadUtc`. Iniciar sesión
   autentica al alumno y no renueva la carga. Tras más de dos horas, encontrarla
   pausada es el comportamiento vigente; no implica que haya vencido la cuenta.
2. `CapturaTextoModule` llamaba al proveedor antes de aplicar «seguir». Por ello
   retomar dependía de Gemini y consumía cuota. El cliente de NLU admite 150 s por
   llamada y reintenta una vez ante 503 o determinados 429; esto explica una vía
   posible de espera larga, sin demostrar que ocurrió en esta petición.
3. `ValidateCapture` devuelve `TextosBot.FalloLectura` cuando falla el análisis.
   No es el mensaje para una ambigüedad normal de repeticiones o pesos. El endpoint
   lo empaquetaba como HTTP 200. `enviarCaptura` borraba el texto si la sesión no
   estaba pausada, aun cuando ninguna fila se había aplicado.
4. Si falla la extracción independientemente de la clasificación, el pipeline
   anterior conservaba una clasificación exitosa sin entidades. Ahora ambas
   etapas deben tener éxito antes de entregar un análisis aplicable.
5. El dictado reportado incluye «estimación y es repeticiones» y «bendiciones».
   No permiten afirmar por sí solos el ordinal y las repeticiones involucrados.
   La respuesta adecuada ante esos fragmentos es solicitar aclaración sin
   adivinar valores. Que el texto sea ambiguo no demuestra un fallo técnico del NLU.

## Correcciones

La [ADR-0074](adr/0074-pausa-modal-y-captura-recuperable.md) registra el diálogo
bloqueante, la retoma determinística sin IA, errores HTTP recuperables, propagación
de fallo de etapas y conservación del dictado ante aclaraciones de validación.
Las pruebas cubren el dictado informado con fixtures offline, incluidos los
resultados reales reducidos de las consultas autorizadas descritas a continuación.
Los fixtures publicados conservan los fragmentos ambiguos de series y sustituyen
el relato físico personal por una observación sintética equivalente para la prueba.

## Reproducción autorizada contra Gemini

El alumno autorizó expresamente compartir el dictado completo con Gemini después
del bloqueo inicial de aprobación. Se ejecutaron tres consultas de diagnóstico a
`gemini-3.5-flash-lite`, el modelo predeterminado del código local, con el esquema
vigente, temperatura 0 y la misma clave local. No se consultó ni modificó la base.
No se verificó que ese modelo/configuración coincida con el despliegue del incidente.

| Variante | HTTP | Tiempo observado | Resultado |
|---|---|---|---|
| Primer ajuste del prompt | 200 | 5,29 s | CARGA_EJERCICIO, cuatro series, `aclarar.campo=reps`; pregunta por las repeticiones de la cuarta serie |
| Prompt anterior (`HEAD` del checkout) | 200 | 3,52 s | CARGA_EJERCICIO, cuatro series, sin aclaración; repeticiones de segunda/cuarta null |
| Prompt final, con revisión de todos los fragmentos ambiguos | 200 | 11,11 s | CARGA_EJERCICIO, cantidad cuatro; detalles solo de ordinales 1 y 3; `aclarar.campo=valor_exacto`, pregunta por ordinal/reps de los 90 kg y reps de la cuarta serie |

Son observaciones puntuales, no un benchmark ni una garantía de latencia. Ningún
resultado inventó una cantidad para las repeticiones ilegibles. Con ambos ajustes
del prompt, la observación se conservó a nivel raíz; con el anterior se asignó
únicamente a la cuarta serie.

En el primer ajuste, el modelo todavía propuso el ordinal 2 para el fragmento
de 90 kg y preguntó solo por la cuarta serie. Se reforzó la revisión final de
TODOS los fragmentos ambiguos, evitando reconstruir ordinales por posición. La
tercera consulta ya pidió ambos datos y omitió el ordinal inferido. También omitió
el detalle de la cuarta serie mientras pidió sus repeticiones. La validación
atómica del backend bloquea TODO el mensaje por `aclarar` y devuelve
`preserveDraft=true`: ningún dato se aplica y el dictado completo conserva también
los 115 kg para corregirlo y reenviarlo. Ambas respuestas reales reducidas quedaron
en la regresión offline, que verifica parsing, preservación del borrador y ausencia
de filas nuevas. No se deduce de una sola consulta que el proveedor nunca vuelva
a producir una interpretación incorrecta.

No se reprodujo el fallo técnico original: las tres llamadas devolvieron JSON
interpretable. La prueba verifica la ruta actual de aclaración y respalda conservar
el texto para corregirlo; no permite atribuir retrospectivamente el incidente a
cuota, red o salida corrupta.

## Límites de la investigación

Railway identificó el proyecto, pero su herramienta de observabilidad respondió
«RailQL is not enabled for this account». No se obtuvieron los logs del incidente;
no se puede distinguir retrospectivamente cuota, red, timeout, rechazo del modelo
o JSON inválido con las imágenes y el código disponibles.

La consulta directa inicial desde el sandbox no salió por falta de resolución de
red; el primer intento externo fue rechazado por aprobación. Tras la autorización
específica del alumno se pudieron completar las consultas descritas arriba.
Una prueba nueva, incluso exitosa, no sustituye los logs originales ni acredita
la causa histórica. Durante la investigación no se modificó la base de producción.
