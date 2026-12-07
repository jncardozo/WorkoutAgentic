# ADR 0081 — Rutinas importadas con diseño propio y registro semanal

- **Estado:** Aceptado (2026-12-06).
- **Amplía:** ADR-0018, ADR-0070 y ADR-0078.
- **Interacción actualizada por:** ADR-0083 (dictado visible, celdas de registro e identificación de columnas).

## Contexto

El alumno recibe rutinas de su profesor en PDF, Excel, Word o Google Drive.
Sus formatos difieren: días y grupos musculares en filas, sesiones, varias
semanas en columnas y pestañas con distintas propuestas. Convertirlas a la
grilla de series actual pierde su organización. El alumno solicita conservar
la presentación y agregar una celda de texto libre por ejercicio y semana.

## Decisión

- Navegación principal visible después del acceso: **Mi entrenamiento / Mis
  rutinas**, antes del contenido, con ambos destinos visibles también en móvil.
  Se recuerda la última vista por alumno en el dispositivo al iniciar sesión;
  un enlace directo conserva su destino. La preferencia no contiene entrenamientos.
- `Routines` es un slice independiente. No crea `RegistroParcial`, no confirma
  `PlanillaConfirmada` ni interpreta comentarios como cifras o comandos NLU.
- Importar crea una **vista previa pendiente de revisión**. El alumno compara
  con el original y marca las celdas que nombran ejercicios, recorriendo todas
  las pestañas. No se adivina si una fila es un ejercicio, una nota o un descanso.
  La confirmación requiere nombre y al menos una celda seleccionada.
- Grilla propia con texto literal, filas, columnas, combinaciones de celdas,
  dimensiones y estilos limitados a valores tipados. HTML, CSS arbitrario,
  macros, fórmulas y vínculos del documento nunca se ejecutan. Cada ocurrencia
  de un ejercicio tiene identidad por celda, aun cuando repita nombre.
- Excel `.xlsx` y Word `.docx`: lectura determinista de ZIP/XML, sin IA. Excel
  conserva valores guardados, no recalcula fórmulas. Los documentos antiguos
  `.xls`/`.doc` requieren conversión explícita. No se anuncia soporte inexistente.
- PDF: reconstrucción multimodal con el Gemini configurado y JSON Schema,
  usando el cliente existente, temperatura cero y límite de salida explícito.
  El modelo devuelve filas en orden y continuaciones explícitas de celdas
  verticales. La API deriva coordenadas, IDs, cantidades y spans desde esa
  secuencia: no se solicitan contadores o coordenadas independientes que puedan
  contradecirse. Cada fila debe cubrir exactamente sus columnas; continuaciones
  huérfanas, parciales o con texto nuevo se rechazan sin mover ni borrar contenido.
  No aceptar respuestas truncadas ni grillas inválidas. Las instrucciones del
  documento son datos no confiables; no autorizan acciones. El formulario
  informa el envío a IA antes de importar. Se reutilizan cuota diaria y control
  de concurrencia de captura; escribir notas y leer Office no consumen IA.
- Drive: descargar una copia completa de Google Sheets como XLSX, Google Docs
  como DOCX, o el archivo compartido. Solo HTTPS y hosts Google permitidos,
  redirecciones acotadas, sin cookies de usuario ni OAuth. Si exige sesión o
  permiso, informar y ofrecer carga de una copia desde el dispositivo.
- La rutina confirmada es una copia independiente; cambios posteriores en Drive
  no sincronizan ni sobrescriben comentarios. Se conserva el original descargable
  para comparación, protegido por cuenta, acuerdo, propiedad y estado de acceso.
- Columna **Mi registro** a la derecha, por ejercicio y semana. Semanas lunes
  a domingo; fecha inicial según Argentina. Selector semanal y acceso directo
  al editor por ejercicio evitan recorrer columnas anchas en el celular.
  La grilla tiene desplazamiento interno; un diálogo amplio sirve para escribir
  o dictar. Se conserva el orden original de hojas y celdas.
- Texto escrito: guardado automático tras una pausa de edición; texto dictado:
  revisión explícita con Guardar registro o Guardar y cerrar. No se envía audio
  a la API ni se ejecuta NLU sobre las notas. Conserva negaciones, cifras y técnicas
  tal como el alumno las revisa, sin completar datos ausentes.
- Revisión de cada nota para detectar actualizaciones concurrentes. Conflictos
  muestran ambas versiones y requieren elegir antes de reemplazar. Fallos conservan
  el borrador; salir intenta guardar y se bloquea si falla. La pestaña del navegador
  conserva borradores por alumno/rutina/semana/celda en sessionStorage, eliminándolos
  al guardar. La descarga del original no expone una URL externa activa.
- Nueva migración aditiva `AddImportedRoutines`: tablas `ImportedRoutines` y
  `RoutineNotes`; no se modifican migraciones históricas ni sesiones existentes.

## Límites y fidelidad

10 MB por archivo; ZIP descomprimido hasta 30 MB y 3000 entradas; grillas de hasta
20 hojas, 1500 filas y 60 columnas por hoja, 20000 celdas totales, 1000 ejercicios
y notas de 12000 caracteres. Hasta 50 rutinas por alumno. Los borradores abandonados
se depuran al importar después de 24 horas; cancelar borra solo la vista previa.

La fidelidad es un objetivo, no una promesa de reproducción píxel por píxel.
Los logos, imágenes y gráficos de Office se consultan en el original. Estilos
heredados de Word, formatos numéricos especiales y formato condicional de Excel
pueden diferir. PDF puede tener errores de lectura o geometría: la revisión es
obligatoria. La grilla conserva texto sin normalizar y expone avisos específicos.
No hay sincronización de Drive, exportación de notas ni cálculo de progresión
automático en esta entrega.

## Verificación

Pruebas de importación, confirmación, pertenencia, CSRF, originales, aislamiento
por ejercicio/semana, revisión concurrente, lectura de combinaciones Excel/Word,
destinos Drive, formatos inválidos y separación del pipeline existente. Frontend:
selección de ejercicios, texto libre, dictado pendiente de revisión, recuperación
de errores, conflictos y guardados en vuelo. Se revisa también el Excel real
de referencia sin conservarlo como fixture versionado.

## Referencias técnicas

- [Procesamiento de documentos de Gemini](https://ai.google.dev/gemini-api/docs/document-processing).
- [Estructura de SpreadsheetML](https://learn.microsoft.com/en-us/office/open-xml/spreadsheet/structure-of-a-spreadsheetml-document).
