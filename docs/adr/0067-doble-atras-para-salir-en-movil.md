# ADR 0067 — Doble Atrás para salir en móvil

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0066 por solicitud explícita del usuario.

## Contexto

El alumno quiere evitar salir accidentalmente desde la pantalla principal
mediante el botón Atrás del teléfono.

## Decisión

- Activar solo en la planilla autenticada, en dispositivos táctiles o modo
  instalado. El login y las demás rutas conservan su navegación habitual.
- Agregar un único punto de retorno de igual URL, conservando el estado del
  router. La primera pulsación vuelve a la entrada base y muestra «Tocá otra
  vez para salir» durante tres segundos, sin navegar ni cerrar sesión.
- Mientras se muestra el aviso, la segunda pulsación sigue el historial normal
  del navegador. No se usa `window.close()` ni una salida programática: el
  navegador/SO determina si vuelve a una página anterior o sale de la PWA.
- Al vencer el plazo o volver a interactuar con la página, ocultar el aviso y
  rearmar el mismo punto de retorno; no acumular entradas por cada intento.
  Al vencer el plazo, reutilizar la entrada de avance existente para evitar que
  Chrome salte entradas creadas por un temporizador sin activación del usuario.
  Suspender el temporizador al dejar el documento y rearmar al restaurarlo.
- Los diálogos, Mi cuenta y vistas internas consumen Atrás antes de ofrecer
  salir. Reutilizar la cancelación de cada diálogo y editor, incluidos bloqueos
  por operaciones y borradores. No ofrecer salida con edición o envío en curso.
  Si hay dictado activo, detenerlo primero conservando sus resultados finales.
- Limpiar eventos y temporizadores cuando se destruye la pantalla. Mantener
  la protección de cuentas y el cierre explícito de ADR-0066.

## Consecuencias y validación

Solo SPA, sin cambios de API ni persistencia de credenciales. El comportamiento
de salida requiere comprobación física en cada navegador/PWA. Los navegadores
pueden limitar los eventos de historial hasta que exista interacción del usuario.

Verificar primer intento, segunda pulsación, vencimiento, interacción nueva,
restauración, no acumulación, diálogos, borradores y salida explícita. Ejecutar
pruebas, lint y build del frontend.

Validado con 216 pruebas del frontend, lint y build de producción sin advertencias.

Revisión real en Chrome con datos sintéticos y detección táctil simulada:
primer aviso, vencimiento y rearme, segunda pulsación que vuelve a la página
anterior, cierre previo del historial y presentación del aviso. Se retiró la
ruta temporal de prueba; resta la prueba física del botón del teléfono/PWA.

Referencia: [evento popstate](https://developer.mozilla.org/en-US/docs/Web/API/Window/popstate_event).
