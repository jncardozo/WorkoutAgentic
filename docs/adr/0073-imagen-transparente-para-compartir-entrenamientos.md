# ADR 0073 — Imagen transparente para compartir entrenamientos

- **Estado:** Aceptado (2026-12-02).
- **Amplía:** ADR-0019, ADR-0057 y ADR-0064.

## Decisión

La vista confirmada y el selector de reportes, también desde el historial,
ofrecen «Compartir entrenamiento». Un diálogo muestra una ilustración propia
con marca Workout Agentic, estadísticas y siluetas de frente y espalda. Se
descarga como PNG con canal alfa de 1080 × 1920. Los fondos claro/oscuro de
prueba pertenecen a la vista previa y no al archivo. No se incluyen nombre del
alumno, correo, comentarios ni observaciones; sí el título del entrenamiento
y el nombre del ejercicio de la carga máxima, visibles en la vista previa.

La composición se crea con SVG propio y se rasteriza con Canvas en el navegador,
sin dependencias, servicios externos ni generación por IA. La vista previa y
el PNG usan la misma composición. El logotipo adapta el símbolo de barra/onda
y el nombre existentes, sin copiar marcas de la referencia.

- Grupos generales: pecho, espalda, hombros, brazos, abdomen, glúteos, piernas
  y pantorrillas. El alumno selecciona explícitamente las zonas para esta
  imagen; todas se resaltan con el mismo naranja. No se infieren del nombre del
  ejercicio ni se representan intensidad, porcentaje de activación o anatomía
  exacta. Sin selección se mantienen siluetas neutras y estadísticas.
- No se reutilizan automáticamente las etiquetas libres de ADR-0064: convertirlas
  a zonas cerradas podría inventar equivalencias. Esta selección es local y no
  cambia esas etiquetas ni los snapshots.
- Series realizadas: cantidad de filas confirmadas, incluidas las aceptadas
  como incompletas. No incluye parciales de otra sesión.
- Volumen: suma de kg × repeticiones en filas con ambos valores. Se usan los kg
  registrados exactamente una vez, sin duplicar mancuernas o lateralidad ni
  estimar peso corporal. Se excluyen filas por tiempo, corporales, unidades
  desconocidas y datos faltantes. Si no aportan todas las series, se rotula
  «Volumen registrado»; sin filas calculables se omite. Unidad: kg·reps.
- Carga máxima: mayor carga externa registrada, acompañada de su ejercicio.
  No se presenta como RM ni comparación de fuerza. Sin datos se omite.
- Duración: minutos enteros declarados por el alumno (1–1440), opcionales.
  No se deduce desde creación/confirmación ni suma de tiempos por serie. Vacía
  se omite; inválida bloquea exportación. La duración y las zonas se conservan
  al cerrar/reabrir el diálogo mientras vive el componente y se limpian al
  cambiar planilla o salir de esa vista. No se persisten en servidor.

El archivo se prepara al abrir o personalizar, antes del clic de compartir,
para conservar la activación del usuario. Web Share se ofrece solo cuando el
navegador declara soporte para compartir el archivo. El destino depende del
dispositivo; no se promete publicar directamente en Instagram. Descargar PNG
está siempre disponible tras generar. Cancelar el menú nativo no es un error.
Generaciones obsoletas se descartan y los errores permiten reabrir/reintentar.

## Validación

Pruebas de cálculos con datos incompletos, peso corporal, tiempo, cero declarado,
unidades desconocidas, duración explícita y texto escapado. Pruebas del diálogo,
aislamiento entre planillas, generaciones obsoletas, error/reintento y compartir
sin duplicados. Lint, pruebas y build frontend; revisión visual y verificación
de transparencia del PNG generado en navegador. No cambia API ni esquema.

Validado con lint, build de producción y 257 pruebas frontend. En navegador se
recorrieron confirmación → reportes → compartir e historial → reportes →
compartir, selección de piernas/glúteos/pantorrillas, duración de 75 minutos y
descarga efectiva. Se revisaron anchos de 320 y 390 px sin desbordamiento
horizontal ni errores de consola. El PNG de prueba tiene 1080 × 1920 píxeles,
RGBA de 8 bits y alfa de 0 a 255, con píxeles totalmente transparentes fuera
de la composición. El menú nativo se cubre con simulaciones; queda pendiente
validar la incorporación a Instagram en dispositivos reales.

[Ejemplo descargado con datos ficticios](../images/training-share-example.png).
