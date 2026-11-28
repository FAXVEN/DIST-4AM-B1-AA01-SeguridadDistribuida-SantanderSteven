# AA01 · Seguridad distribuida

**Estudiante:** Steven Santander

Continuación del comercio multibodega de AD01 para Aplicaciones Distribuidas. Catálogo, Inventario y Pedidos justifican el control de acceso al sistema comercial. AA01 contiene los tres servicios de identidad y seguridad.

| Servicio | Puerto HTTPS | Base | Datos propios |
|---|---|---|---|
| Auth.Api | 7161 | AuthDB | Identidad ASP.NET Core, estado, roles y vinculaciones Google |
| Usuarios.Api | 7162 | UsuariosDB | Perfiles con UsuarioId |
| Notificaciones.Api | 7163 | NotificacionesDB | Destinatario, tipo, fecha y resultado del envío |

```mermaid
flowchart TD
    C["Navegador / Postman"] --> A["Auth.Api"]
    C --> U["Usuarios.Api"]
    A -->|"OpenID Connect"| G["Google"]
    A -->|"Crear perfil"| U
    U -->|"Verificar cuenta y roles"| A
    A -->|"Solicitar correo"| N["Notificaciones.Api"]
    N -->|"SMTP con TLS"| S["Proveedor de correo"]
    A --> DA[("AuthDB")]
    U --> DU[("UsuariosDB")]
    N --> DN[("NotificacionesDB")]
```

Los contextos EF Core y las tablas son independientes. UsuarioId se comparte por HTTP/JSON y carece de una FK entre bases de datos.

## Preparación local

Requisitos de laboratorio. SDK que compile .NET 10, runtime ASP.NET Core 10, SQL Server o LocalDB, y PowerShell. Ejecuta desde la raíz. Si usas otra instancia, configura ConnectionStrings:SqlServer en cada proyecto con su respectiva base. Conserva los perfiles HTTPS o ajusta todas las URL de manera consistente.

```powershell
dotnet dev-certs https --trust
dotnet build AA01.slnx
```

Guarda dos valores aleatorios distintos fuera del repositorio. Usa la misma clave JWT en Auth y Usuarios y la misma credencial interna en los tres proyectos.

```powershell
function New-AA01Secret {
    $bytes = New-Object byte[] 32
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $generator.GetBytes($bytes)
        [Convert]::ToBase64String($bytes)
    } finally {
        $generator.Dispose()
    }
}

$aa01Jwt = New-AA01Secret
$aa01Interno = New-AA01Secret
foreach ($aa01Servicio in 'Auth','Usuarios','Notificaciones') {
    dotnet user-secrets set 'Interno:Clave' $aa01Interno --project "$aa01Servicio.Api"
}
foreach ($aa01Servicio in 'Auth','Usuarios') {
    dotnet user-secrets set 'Jwt:Key' $aa01Jwt --project "$aa01Servicio.Api"
}
```

Crea los tres esquemas con los scripts de `sql/` desde SSMS sobre una instancia de desarrollo. Alternativamente, ejecuta:

```powershell
dotnet run --project Usuarios.Api -- --crear-bd
dotnet run --project Notificaciones.Api -- --crear-bd
dotnet run --project Auth.Api -- --crear-bd
```

Inicia primero Usuarios y Notificaciones, en terminales separadas, con `dotnet run --project Usuarios.Api` y `dotnet run --project Notificaciones.Api`. Configura en Auth `Admin:Correo` y `Admin:Clave` con User Secrets antes de iniciar Auth con `dotnet run --project Auth.Api`. Usa un correo exclusivo para el administrador inicial y una clave de al menos 12 caracteres con minúscula, mayúscula, número y símbolo. Auth asigna el rol inicial y confirma la identidad al recibir éxito en la creación del perfil.

## Google y envío real

- En Google Cloud, configura una aplicación OAuth de prueba e incluye el correo probador. Crea un cliente de tipo **Aplicación web** y registra la URI exacta `https://localhost:7161/signin-google`. Guarda `Google:ClientId` y `Google:ClientSecret` en User Secrets de Auth.
- Abre `https://localhost:7161/api/auth/google` en el navegador. Se usa código de autorización con PKCE, estado de correlación y nonce. Auth comprueba firma con claves publicadas por Google, emisor, audiencia, expiración y correo verificado. La vinculación usa `sub`. Si ya existe una cuenta local con ese correo, el flujo devuelve 409. El primer acceso crea un Cliente y devuelve un JWT local. Usa una cuenta Google de prueba distinta de la usada para registro local.
- Configura en Notificaciones `Smtp:Servidor`, `Smtp:Puerto` (587 para STARTTLS), `Smtp:Usuario`, `Smtp:Clave` y `Smtp:Remitente`. Usa los datos del proveedor real y un remitente autorizado. Si usas Gmail con contraseña de aplicación habilitada, el servidor es `smtp.gmail.com` y la clave es la contraseña de aplicación.
- Para configurar cualquier valor usa `dotnet user-secrets set 'Clave:Nombre' 'VALOR_LOCAL' --project Nombre.Api`. Abre el enlace de recuperación en el mismo equipo donde corre Auth. El estado AceptadoSMTP significa que el servidor aceptó el mensaje. La recepción se comprueba en el buzón.

## Flujos y contratos

| Iniciador → receptor | Método y ruta | Entrada JSON o datos | Resultado y errores |
|---|---|---|---|
| Cliente → Auth | POST /api/auth/registro | nombre, correo, clave, confirmacion | 201 Cliente, 400 inválido, 409 duplicado, 503 perfil indisponible |
| Auth → Usuarios | POST /api/perfiles/interno | usuarioId, nombre y X-Servicio | 201 creado, 204 existente, 401 credencial inválida |
| Auth → Notificaciones | POST /api/correos | destinatario, tipo Bienvenida o Recuperacion, enlace si aplica y X-Servicio | 200 aceptado por SMTP, 400 datos inválidos, 401 sin credencial, 503 error de envío |
| Cliente → Auth | POST /api/auth/login | correo, clave | 200 JWT y roles, 401 inválido, bloqueado o deshabilitado |
| Navegador → Auth → Google | GET /api/auth/google, /signin-google, /api/auth/google/fin | Código y estado manejados por el middleware | 200 JWT local, 401 fallo externo, 409 conflicto de identidad, 503 integración o perfil indisponible |
| Cliente → Auth | POST /api/auth/recuperacion | email | 202 genérico, con o sin envío |
| Navegador → Auth | GET /api/auth/restablecer | Identificador y token en fragmento | 200 formulario local |
| Cliente → Auth | POST /api/auth/restablecer | usuarioId, token, clave | 204 actualizado, 400 inválido, reutilizado o vencido |
| Cliente → Auth | PUT /api/auth/clave | actual, nueva y Bearer | 204 actualizado, 400 clave actual incorrecta, 401 JWT inválido |
| Cliente → Usuarios | GET /api/perfiles/me o /api/perfiles/{id}; PUT /api/perfiles/me | Bearer; nombre y telefono en PUT | 200, 401 no autenticado, 403 perfil ajeno, 404 perfil ausente |
| Administrador → Usuarios | GET /api/perfiles | Bearer | 200 lista, 401 JWT inválido, 403 Cliente |
| Administrador → Auth | GET /api/cuentas | Bearer | 200 lista, 401 JWT inválido, 403 Cliente |
| Administrador → Auth | PUT /api/cuentas/{id}/rol o /estado | rol o activa y Bearer | 204, 400 inválido, 403 sin permiso, 404 cuenta ausente, 409 si se intenta quitar el último administrador activo |
| Usuarios → Auth | POST /api/auth/interno/estado | usuarioId, roles y X-Servicio | 204 cuenta activa con roles vigentes, 401 en caso contrario |

Auth confirma el registro después del perfil. Si Usuarios falla, revierte su transacción y responde 503. Si Usuarios guarda el perfil pero se pierde la respuesta, puede quedar un perfil huérfano en UsuariosDB, inaccesible con JWT. Identifícalo por UsuarioId en una conciliación de laboratorio. Un fallo de correo de bienvenida permite continuar con la cuenta y devuelve `correoEnviado: false`.

La recuperación devuelve el mismo 202 para cuentas elegibles, inexistentes y fallos del servicio de correo. Identity invalida los tokens anteriores al cambiar el hash y sello de seguridad. El enlace viaja en el cuerpo del correo y en el fragmento de la URL. Notificaciones guarda metadatos del envío y Auth registra solo servicio, código HTTP o clase de fallo. Un timeout local produce cancelación del cliente HTTP y se distingue de una caída por `HttpRequestException`. Durante el registro ambos devuelven 503. Durante la recuperación se conserva 202.

## Pruebas y evidencias

Importa también `AA01_Local.postman_environment.json` y selecciona el entorno **AA01 Local** para usar las URL de desarrollo. El entorno exportado contiene únicamente las tres URL locales. Consulta [Evidencias_AA01.md](Evidencias_AA01.md) para revisar las comprobaciones realizadas y las pendientes.

Importa `AA01.postman_collection.json`. Completa las variables sensibles como valores locales de Postman. La carpeta Registro, acceso y perfiles genera un correo ficticio único bajo example.com y deja el bloqueo para el final. Registra por separado un correo de prueba real para la demostración de recuperación. Mantén tokens y contraseñas fuera de las exportaciones y capturas.

| Casos del PDF | Instrucciones y evidencia |
|---|---|
| 1–5 y 16 | Ejecuta Registro, acceso y perfiles. Comprueba filas de identidad y perfil, rol, actualización de perfil y 401/403. Para el JWT vencido, conserva uno hasta que transcurran 15 minutos y úsalo en el caso dedicado. |
| 6 | Ejecuta Administración después del registro. Comprueba los cambios en la lista de cuentas y el rechazo del login deshabilitado. Para comprobar cambio de rol, vuelve a iniciar sesión con la cuenta promovida y observa el rol emitido. Si sigue bloqueada por la prueba 3, espera 5 minutos. Con solo el administrador inicial activo, intenta deshabilitarlo y verifica 409. |
| 7–8 | Realiza el acceso desde el navegador y usa el JWT local en la carpeta Google. Comprueba la vinculación en AspNetUserLogins; la consulta al final sin sesión externa devuelve 401. Repite el flujo cancelando el consentimiento y verifica que no se emite JWT. |
| 9–11 | Registra el usuario local con el correo de prueba y guarda la evidencia de recepción con el enlace oculto. Abre el enlace y cambia la contraseña, o copia id y token del fragmento al caso 10 de Postman. Verifica el login, el rechazo del token usado y alterado. Para caducidad, solicita otro enlace y espera el tiempo configurado, o reduce temporalmente `RecuperacionMinutos` antes de emitirlo. |
| 12 | Detén Usuarios, usa un correo de prueba nuevo, envía registro y verifica 503, ausencia de identidad activa y 401 en login. Restablece Usuarios. |
| 13 | Detén Notificaciones, solicita recuperación y verifica 202 genérico sin token. Consulta el mensaje de fallo en Auth. Restablece Notificaciones y repite con un correo real. |
| 14 | En Visual Studio coloca un punto de interrupción dentro de `PerfilesController.Crear` antes de guardar. Lanza el registro y mantén la pausa más de 5 s. Comprueba timeout en Auth y 503 en Postman. Para dejar limpia la prueba, cancela esa ejecución de Usuarios y vuelve a iniciarlo. |
| 15 | Envía la solicitud de Notificaciones sin X-Servicio y verifica HTTP 401. |

## Entrega

Crea un repositorio exclusivo con el nombre `DIST-[PARALELO]-B1-AA01-SeguridadDistribuida-[ApellidoNombre]`. Incluye esta solución, el código, los scripts SQL, la colección Postman y el PDF de registro de IA. Entrega el enlace del repositorio y el PDF mediante el formulario institucional indicado por el docente. Completa las verificaciones de laboratorio y registra únicamente resultados observados.

## Referencias

- [Google Identity OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect)
- [Microsoft Learn · Validación JWT](https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication)
- [Microsoft Learn · IHttpClientFactory](https://learn.microsoft.com/aspnet/core/fundamentals/http-requests)
