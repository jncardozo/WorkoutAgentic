# ADR 0069 — Acceso por invitación y cuotas de captura

- **Estado:** Aceptado, solicitado por el usuario.
- **Fecha:** 2026-11-30.
- **Contexto:** la landing será pública. El autorregistro de ADR-0038 permitía
  crear cuentas sin aprobación y consumir la base y la cuota de Gemini.

## Decisión

- Se reemplaza el autorregistro abierto por invitaciones emitidas por el operador
  después de verificar contratación o aprobar un tester. No se integra una pasarela
  de pago ni se considera que completar un formulario otorgue acceso.
- `POST /api/alumnos` conserva el alta explícita, Identity, cookies, CSRF y la
  transacción. Exige además `invitationToken`, asociado al correo normalizado,
  no consumido y vigente. La reserva condicional del enlace y la creación de
  identidad/alumno se confirman en la misma transacción. Un fallo revierte ambas.
- Tokens aleatorios de 256 bits; la base solo conserva SHA-256. El operador
  recibe el enlace por consola, nunca mediante logs ni un endpoint administrativo
  público. El token y el correo van en el fragmento de `/registro`, evitando
  enviarlos en solicitudes HTTP y cabeceras Referer. El alumno elige su contraseña.
- Al emitir otra invitación para ese correo se vencen las anteriores pendientes.
  El operador elige explícitamente los días de acceso (1–366), contados desde
  el registro. La invitación vence a las 72 horas por defecto (configurable 1–168).
- `ApplicationUser.AccessExpiresUtc` controla el vencimiento. Login, `/me` y el
  filtro existente de recursos del alumno validan vigencia y estado ACTIVO.
  Suspender y renovar también rotan el security stamp para revocar cookies.
  Las cuentas históricas conservan `null` y su acceso ACTIVO previo, evitando
  interrumpir pruebas y entrenamientos existentes. Se pueden suspender o asignar
  un vencimiento explícitamente con los comandos de administración.
- La SPA reemplaza el enlace al alta por `/solicitar-acceso`. Muestra el Google
  Form configurado en `Auth:AccessRequestUrl` (HTTPS), o el correo existente
  `Legal:ContactEmail` si todavía no hay formulario. Abrir `/registro` sin una
  invitación con formato válido muestra esta solicitud, sin formulario de alta.
  La API sigue siendo la autoridad para verificar vigencia, correo y consumo.
- Antes del NLU se limita longitud, frecuencia por cuenta, concurrencia por
  alumno y global por proceso, y capturas diarias por alumno y globales.
  Las reservas diarias se guardan en SQLite, sobreviven reinicios y se actualizan
  atómicamente entre solicitudes/procesos que compartan la base. Se conservan
  siete días anteriores de contadores; no se guardan textos en ellos.
- Una reserva representa una interpretación lógica, incluso si el proveedor
  falla. El reintento de transporte existente sigue disponible (máximo dos
  solicitudes HTTP por interpretación). La cuota limita cantidad de capturas,
  no tokens facturados ni un presupuesto monetario exacto. No reemplaza los
  controles del proveedor. Frecuencia y concurrencia se mantienen por proceso;
  escalar a varias instancias requiere coordinarlas en almacenamiento compartido.
- Cuota agotada o captura simultánea devuelve 429 con un mensaje en español.
  No llama al NLU ni modifica la sesión. La SPA conserva el borrador, las series
  y las opciones de edición manual, consulta y confirmación para cuentas vigentes.
- No se cambia reconocimiento de voz, contratos de interpretación, prompts,
  aclaraciones ni reglas de entrenamiento. Voz y texto usan el mismo endpoint.

## Persistencia y operación

`AddInvitationsAndCaptureBudgets` agrega invitaciones, contadores y una columna
nullable de vencimiento. No modifica migraciones anteriores ni entrenamientos.
La inicialización existente aplica la migración al arrancar una nueva versión.
Ver [operación de acceso](../operations/student-access.md) para emisión de
invitaciones, renovación, suspensión, configuración y despliegue.

## Verificación

Pruebas con SQLite real, cookies y CSRF: alta cerrada, correo de invitación,
vencimiento, un solo uso concurrente, rollback, revocación y renovación;
cuotas persistentes, atómicas y anteriores al NLU; edición y confirmación
después de agotar cuota. Las regresiones existentes mantienen cobertura de
captura, aclaraciones, historial, reportes, aislamiento y dictado simulado.
Las pruebas automatizadas no certifican micrófonos físicos ni la disponibilidad
del proveedor Gemini.
