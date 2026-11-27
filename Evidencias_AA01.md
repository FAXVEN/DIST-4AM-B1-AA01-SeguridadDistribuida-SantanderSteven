# AA01 · Evidencias de funcionamiento

**Laboratorio local · 26 de noviembre de 2026.** La matriz reúne las pruebas de los días 24 al 26. Los resultados HTTP del 25 se obtuvieron con clientes de prueba contra las APIs en ejecución, salvo donde se identifica una prueba aislada. Las capturas de Postman, navegador y SSMS proceden del estudiante. Todos los horarios de la matriz se expresan en UTC.

| Caso | Prueba | Resultado y procedencia |
|---|---|---|
| 01 | Registro de Cliente | Registro HTTP 201, login 200 y perfil propio 200. En SSMS el usuario de auditoría tenía Activa = 1, rol Cliente e Id idéntico al UsuarioId del perfil de UsuariosDB. |
| 02 | Duplicado y datos inválidos | Registro del 24: duplicado 409, confirmación distinta 400. El 25 se reiteró el rechazo 400 de datos inválidos. |
| 03 | Login y bloqueo | Registro del 24: login correcto 200, cinco intentos incorrectos 401 y login rechazado durante el bloqueo. La captura del estudiante muestra cuenta activa y fecha de fin del bloqueo. |
| 04 | Perfil sin token y con JWT vencido | Sin token 401. El perfil propio devolvió 200 con JWT vigente; el mismo JWT expirado devolvió 401. Vencimiento natural el 25 de noviembre a las 22:54:11 UTC. Se conservaron el usuario, la ruta, el reloj y la configuración durante la prueba. |
| 05 | Perfil ajeno y administración como Cliente | El registro del 24 documenta 403 en ambas rutas. Perfil propio: consulta y actualización 200, lectura posterior con el nombre actualizado. |
| 06 | Administración de roles y cuentas | 26 de noviembre. Postman mostró el acceso administrativo con el token de la cuenta promovida (200). El estudiante confirmó la restauración, el rechazo como Cliente (403), la desactivación, el login rechazado (401), la reactivación y el login posterior (200). SSMS mostró al usuario 9d3229a5-b934-46c6-b65c-a852e4c252dd activo como Cliente y al administrador inicial activo como Administrador. |
| 07 | Login real con Google | Evidencia del estudiante: respuesta de Auth con rol Cliente y JWT local. Postman devolvió 200 al consultar el perfil con el mismo UsuarioId. |
| 08 | Respuesta externa inválida | Inicio 302 a Google. Un cliente de prueba devolvió una cancelación al callback con el estado y la cookie del flujo iniciado. Callback 401, final 401 sin JWT. También se verificó 401 en el callback sin correlación. |
| 09 | Recuperación por correo real | Una petición al buzón indicado devolvió 202. SSMS confirmó el envío 13, tipo Recuperacion, AceptadoSMTP, 22:14:21.5952652. El titular confirmó la recepción en Gmail. |
| 10 | Restablecer y acceder | El navegador confirmó el cambio. Postman mostró restablecimiento válido 204 y login de la cuenta recuperada 200, con test aprobado. |
| 11 | Token alterado, reutilizado y vencido | Postman: alterado 400, original 204, reutilizado 400. El estudiante confirmó la espera para un token independiente; Postman mostró rechazo 400 y login posterior 200. Las capturas no muestran la hora de emisión. |
| 12 | Usuarios fuera de servicio | Se inició una réplica real de Usuarios.Api en un puerto local de prueba, se configuró Auth para usarla y se detuvo. Registro 503 y login posterior 401. Tras detener la réplica, SSMS confirmó 0 identidades para el correo empleado. |
| 13 | Notificaciones fuera de servicio | La réplica de Notificaciones.Api respondió antes de detenerla. Ante la recuperación de una cuenta local ficticia, Auth devolvió 202 y solo el mensaje genérico. Después de las dos pruebas de indisponibilidad, SSMS confirmó 0 envíos de recuperación para la cuenta ficticia. Las ventanas habituales siguieron activas. |
| 14 | Latencia superior al tiempo de espera | Se apuntó Usuarios a una conexión local que aceptaba TCP y demoraba la respuesta. Con timeout configurado de 5 s, el registro devolvió 503 a los 5,086 s. SSMS confirmó 0 identidades para el intento. Se retiró la configuración temporal y se comprobó un registro normal posterior. |
| 15 | Notificaciones sin credencial interna | HTTP 401 en POST /api/correos sin X-Servicio, comprobado en las auditorías del 24 y 25. |
| 16 | Cambio con contraseña actual incorrecta | SSMS guardó una referencia temporal en sesión a las 22:21:12. PUT /api/auth/clave devolvió 400 a las 22:21:48. El login con la clave original devolvió 200. A las 22:21:59, SQL devolvió HashCoincide = 1 frente a la referencia previa. |

## Envío real y trazabilidad

La petición de recuperación salió a las 22:14:21.4676294 y terminó a las 22:14:23.6572483. Se cotejaron destinatario, tipo y ventana temporal. La fila 13 corresponde a esta petición. La fila 11 pertenece a una prueba previa. El servicio de correo guarda metadatos de entrega y el estudiante conserva el enlace en su buzón.

## Revisión para la entrega

- Compilación local en directorio de salida temporal: cero errores y cero advertencias con dependencias restauradas.
- La solución contiene Auth.Api, Usuarios.Api y Notificaciones.Api, tres scripts SQL, README con diagrama y contratos, colección de 38 solicitudes con scripts de prueba y entorno con tres URL locales. Las variables de credenciales y tokens de la colección exportada estaban vacías.
- La revisión de los archivos de texto del paquete no encontró coincidencias de los patrones de secreto Google, JWT literal o cabecera de clave privada examinados. La revisión de patrones no equivale a inspeccionar el historial de Git.
- La carpeta local pertenece a un directorio superior con metadatos Git. No se identificó un remoto configurado en ese directorio ni un repositorio independiente dentro de AA01. Queda verificar URL, nombre exigido, contenido publicado y acceso del docente.
- La consigna pide ejecutar las pruebas en Postman y entregar la colección. Para evidenciar el resultado, puede utilizarse una captura o un reporte con el método, la ruta, el estado y el test. Ocultar contraseñas, tokens y enlaces de recuperación. Entregar el enlace y el PDF por el formulario del docente.

## Dictamen de cumplimiento

Los 16 casos cuentan con resultados funcionales según la matriz, las capturas y las confirmaciones del estudiante. La publicación, el acceso del docente y la entrega institucional quedan por verificar.
