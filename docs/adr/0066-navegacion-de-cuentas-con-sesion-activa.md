# ADR 0066 — Navegación de cuentas con sesión activa

- **Estado:** Aceptado (2026-11-29).
- **Amplía:** ADR-0038 y ADR-0049.

## Contexto

Ingresar dejaba el login en el historial del navegador. Volver desde la
planilla podía mostrar ese formulario aun con una sesión activa, porque
las rutas de login y registro no comprobaban la cuenta autenticada.

## Decisión

- Login y registro verifican la sesión mediante el servicio existente y el
  servidor. Una cuenta activa vuelve a su planilla, o al acuerdo si falta su
  aceptación vigente, reemplazando la entrada de navegación. Sin sesión se
  permite el formulario. Recuperación y restablecimiento conservan su acceso.
- Al completar login, registro o aceptación, reemplazar la entrada actual en
  lugar de agregar el formulario anterior al historial. No interceptar ni
  bloquear globalmente el botón Atrás del navegador o del teléfono.
- «Cerrar sesión» y «No acepto, salir» usan una intención transitoria en
  `NavigationBehaviorOptions.info`, sin guardarla en `history.state`. El guard
  de login revoca la sesión antes de activar el formulario en esa navegación
  explícita, después del guard de salida que protege los borradores. Cancelar
  la salida no ejecuta logout. Un fallo de logout mantiene la pantalla actual
  y se informa mediante el manejo de errores existente.
- La comprobación de sesión no usa credenciales en almacenamiento local y
  mantiene los controles de propiedad y autorización de API existentes.

## Consecuencias y validación

Cambio en navegación de la SPA, sin cambios de API, cookies ni migraciones.
Pruebas de regresión con las rutas reales: retorno por historial, entrada
directa con cookie, sesión vencida, acuerdo pendiente, reemplazo del login,
logout explícito y protección de borradores ante cancelación o fallo.

Validado con las 200 pruebas del frontend, lint y build de producción sin
advertencias. La regresión de Atrás usa eventos de historial con el router real
en pruebas; no sustituye una prueba física en el teléfono.

Referencias: [redirección desde guards](https://angular.dev/api/router/RedirectCommand)
y [opciones de navegación](https://angular.dev/api/router/NavigationBehaviorOptions).
