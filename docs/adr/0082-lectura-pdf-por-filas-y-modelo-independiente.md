# ADR 0082 — Lectura PDF por filas y modelo independiente

- **Estado:** Aceptado (2026-12-06).
- **Amplía:** ADR-0081.

## Contexto

La validación autorizada con el PDF real encontró que una respuesta JSON válida
podía tener coordenadas superpuestas o declarar menos alturas que filas de celdas.
El validador rechazó esas respuestas sin importar parcialmente. Un segundo problema
fue el consumo del límite de salida en razonamiento antes de completar la grilla.

## Decisión

- Pedir filas en orden, altura por fila y celdas de izquierda a derecha. El modelo
  declara combinaciones horizontales y continuaciones verticales explícitas;
  la API deriva coordenadas, IDs y spans. No hay un contador separado de filas.
- Cada fila debe cubrir exactamente sus columnas. Continuaciones huérfanas,
  de ancho distinto o con texto nuevo son errores, nunca se reparan moviendo
  celdas, truncando notas o inventando ejercicios. Se mantiene validación final.
- Separar `RoutineImports:PdfModel` de `Gemini:ModeloNlu`. El valor inicial
  `gemini-3-flash-preview`, con razonamiento `minimal`, completó la referencia
  sin agotar el límite de salida. La clave, URL y cliente siguen compartidos.
  La captura NLU conserva su modelo y configuración de razonamiento.
- El nivel `minimal` se envía solo para modelos cuyo identificador empieza por
  `gemini-3-flash`. Otros modelos configurados conservan sus valores por defecto.
  No degradar silenciosamente a otro modelo si falla el elegido.
- Mantener la revisión del alumno y el aviso de diferencias visuales. El éxito
  estructural y textual no certifica reproducción de colores o fuentes.

## Evidencia y límites

La lectura real final recuperó una tabla de 56 filas y cuatro columnas, los siete
días, sus agrupaciones y los 54 ejercicios. Se compararon las dos columnas de
ejercicios e indicaciones con extracción local independiente: coincidieron todos
sus textos, ignorando únicamente espacios y saltos de línea. La segunda página,
vacía, no generó otra hoja.

Los colores no tienen fidelidad completa: se perdió la alternancia blanca/negra
del cuerpo, aunque se conservó el resaltado amarillo del descanso. Esa limitación
permanece visible y pendiente de mejora. El archivo original es la referencia
visual; no se certifica una copia idéntica.

Las pruebas permanentes usan respuestas simuladas. Los documentos, respuestas
reales y el runner temporal se eliminan del workspace de verificación y no se
conservan como fixtures en el repositorio.

Referencia: [control del razonamiento de Gemini](https://ai.google.dev/gemini-api/docs/thinking).
