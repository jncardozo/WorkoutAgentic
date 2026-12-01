# Acceso de alumnos por invitación

La landing y Google Forms reciben solicitudes. El operador verifica contratación
o autoriza pruebas y emite una invitación. No hay activación automática por enviar
el formulario. No compartir contraseñas ni habilitar autorregistro como atajo.

## Configuración

Mantener el mismo origen HTTPS, base persistente y claves Data Protection que
usa la app. `Auth:PublicOrigin` debe contener el origen público real. Se reutiliza
la configuración existente de autenticación; no se debe reemplazar su sección.

Cuando exista Google Forms, configurar `Auth__AccessRequestUrl` con su enlace
público HTTPS y reiniciar. Mientras esté vacío, `/solicitar-acceso` usa
`Legal:ContactEmail`. La pantalla informa que solicitar acceso no crea cuentas.

## Comandos del operador

Ejecutarlos desde `src/api/WorkoutAgentic.Api`, con la configuración, conexión
SQLite y claves del ambiente correcto. Los comandos actúan sobre esa base,
aplican migraciones pendientes y terminan sin levantar el servidor HTTP.
No dejar `AccessAdmin:Command` configurado permanentemente en el servicio.

```powershell
# Después de verificar contratación o autorizar al tester:
dotnet run --no-launch-profile -- --AccessAdmin:Command invite --AccessAdmin:Email alumno@example.com --AccessAdmin:Days 30

# Renovar una cuenta existente por 30 días desde ahora:
dotnet run --no-launch-profile -- --AccessAdmin:Command renew --AccessAdmin:Email alumno@example.com --AccessAdmin:Days 30

# Suspender una cuenta y revocar sus sesiones:
dotnet run --no-launch-profile -- --AccessAdmin:Command suspend --AccessAdmin:Email alumno@example.com
```

En una publicación se puede ejecutar `dotnet WorkoutAgentic.Api.dll` en lugar
de `dotnet run --no-launch-profile --`, seguido de los mismos argumentos.

`invite` imprime el enlace personal que el operador entrega al correo aprobado.
No guardar esa salida en logs públicos, tickets o documentación. El enlace vale
72 horas; `--AccessAdmin:InvitationHours 24` permite cambiarlo. Al emitir otro para
el mismo correo se invalidan los pendientes. Cada invitación solo sirve para su
correo y una creación de cuenta exitosa. Los días de acceso comienzan al registrar.

`renew` exige una cuenta existente y habilita desde hoy, sin sumar al vencimiento
anterior. Tanto `renew` como `suspend` revocan sesiones anteriores; el alumno debe
volver a iniciar sesión. Los entrenamientos no se eliminan.

Las cuentas ACTIVO anteriores a esta versión conservan acceso sin vencimiento
para no interrumpir las pruebas existentes. Revisarlas antes de difundir el
producto: usar `renew` para asignar un plazo o `suspend` para retirar su acceso.
Estos comandos son herramientas locales del operador, no endpoints públicos.

## Límites iniciales

| Configuración (`CaptureLimits`) | Valor inicial | Alcance |
|---|---:|---|
| `MaxTextLength` | 8000 | Caracteres por mensaje interpretado |
| `RequestsPerMinute` | 30 | Solicitudes por cuenta y proceso |
| `DailyRequestsPerStudent` | 100 | Interpretaciones por alumno y día UTC |
| `DailyRequestsGlobal` | 500 | Interpretaciones totales por día UTC |
| `MaxConcurrentRequests` | 4 | Capturas simultáneas por proceso |

Solo se permite una captura simultánea por alumno y proceso. Los límites son
valores operativos iniciales, no promesas de planes comerciales. Ajustarlos según
la cuota real de Gemini y la carga esperada, mediante variables de entorno como
`CaptureLimits__DailyRequestsGlobal`, y reiniciar la app. La configuración inválida
impide arrancar en lugar de dejar el servicio sin protección.

El contador se reserva antes del NLU y persiste aunque Gemini falle: evita
reintentos gratuitos ilimitados. El reintento transitorio existente puede hacer
hasta dos llamadas HTTP por interpretación. Los topes no representan un límite
monetario exacto ni contabilizan consumos ajenos a esta API con la misma clave.

Al agotarse el cupo se devuelve 429 sin aplicar el mensaje. El borrador permanece
en la SPA; los datos guardados no se modifican. Las cuentas vigentes pueden
consultar, editar manualmente y confirmar. El cupo diario se renueva a las 00:00
UTC (21:00 de Argentina del día anterior). No borrar contadores para sortear topes.

## Publicación y comprobación

1. Respaldar la base persistente y las claves según la operación existente.
2. Publicar la versión completa de SPA y API. El arranque aplica la migración
   aditiva; no editar migraciones históricas ni cambiar la base por una vacía.
3. Verificar que el login previo funciona y que un alta sin invitación devuelve
   403. Desde la landing, el CTA nuevo debe llevar al formulario de solicitud.
4. Emitir una invitación de prueba y comprobar alta, login, aceptación del
   acuerdo, dictado, revisión, correcciones y confirmación desde un dispositivo.
5. Revisar las cuentas anteriores y ajustar las cuotas antes de difundir.

El formulario y el correo requieren configuración real del operador. Esta
implementación no envía automáticamente invitaciones, procesa pagos ni despliega
la aplicación.
