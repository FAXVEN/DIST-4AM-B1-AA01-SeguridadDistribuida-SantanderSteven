using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

[ApiController, Route("api/auth")]
public class AuthController(UserManager<Cuenta> users, AuthDb db, Flujos flujos, Jwt jwt,
    IConfiguration config, IAuthenticationSchemeProvider schemes) : ControllerBase
{
    [Interno, HttpPost("interno/estado")]
    public async Task<IActionResult> Estado(EstadoToken entrada, [FromServices] IEstadoCuenta estado, CancellationToken ct) =>
        await estado.Activa(entrada.UsuarioId, entrada.Roles, ct) ? NoContent() : Unauthorized();

    [HttpPost("registro")]
    public async Task<IActionResult> Registrar(Registro entrada)
    {
        if (entrada.Clave != entrada.Confirmacion)
            return BadRequest("Las contraseñas deben coincidir.");
        var email = entrada.Correo.Trim();
        var cuenta = new Cuenta { Email = email, UserName = email };
        var resultado = await Crear(cuenta, entrada.Nombre.Trim(), entrada.Clave, null);
        if (resultado != null) return resultado;

        var correoEnviado = await flujos.Correo(email, "Bienvenida");
        return StatusCode(201, new { usuarioId = cuenta.Id, rol = "Cliente", correoEnviado });
    }

    private async Task<IActionResult?> Crear(Cuenta cuenta, string nombre, string? clave, string? googleSub)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var creado = clave == null ? await users.CreateAsync(cuenta) : await users.CreateAsync(cuenta, clave);
            if (!creado.Succeeded)
                return creado.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")
                    ? Conflict("El correo ya está registrado.")
                    : BadRequest(creado.Errors.Select(e => e.Description));

            Semilla.Verificar(await users.AddToRoleAsync(cuenta, "Cliente"));
            if (googleSub != null)
                Semilla.Verificar(await users.AddLoginAsync(cuenta, new UserLoginInfo("Google", googleSub, "Google")));
            if (!await flujos.Perfil(cuenta.Id, nombre))
                return StatusCode(503, "No se pudo completar el perfil. Intenta de nuevo.");
            cuenta.Activa = true;
            Semilla.Verificar(await users.UpdateAsync(cuenta));
            await tx.CommitAsync();
            return null;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict("La identidad ya existe.");
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(Credenciales entrada)
    {
        var cuenta = await users.FindByEmailAsync(entrada.Correo.Trim());
        if (cuenta == null || !cuenta.Activa || await users.IsLockedOutAsync(cuenta))
            return Unauthorized("Credenciales inválidas o cuenta no disponible.");
        if (!await users.CheckPasswordAsync(cuenta, entrada.Clave))
        {
            await users.AccessFailedAsync(cuenta);
            return Unauthorized("Credenciales inválidas o cuenta no disponible.");
        }
        if (!(await users.ResetAccessFailedCountAsync(cuenta)).Succeeded)
            return Unauthorized("Credenciales inválidas o cuenta no disponible.");
        return Ok(await Sesion(cuenta));
    }

    [HttpGet("google")]
    public async Task<IActionResult> Google()
    {
        if (await schemes.GetSchemeAsync("Google") == null) return StatusCode(503, "Google requiere configuración.");
        var properties = new AuthenticationProperties { RedirectUri = "/api/auth/google/fin" };
        properties.Items["nonce"] = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return Challenge(properties, "Google");
    }

    [HttpGet("google/fin")]
    public async Task<IActionResult> GoogleFin()
    {
        var externo = await HttpContext.AuthenticateAsync("GoogleTemporal");
        await HttpContext.SignOutAsync("GoogleTemporal");
        if (!externo.Succeeded) return Unauthorized("Identidad externa inválida.");
        var sub = externo.Principal.FindFirst("sub")!.Value;
        var email = externo.Principal.FindFirst("email")!.Value;
        var cuenta = await users.FindByLoginAsync("Google", sub);
        if (cuenta == null)
        {
            if (await users.FindByEmailAsync(email) != null)
                return Conflict("Existe una cuenta local. Usa su método de acceso original.");
            cuenta = new Cuenta { Email = email, UserName = email, EmailConfirmed = true };
            var nombre = externo.Principal.FindFirst("name")!.Value;
            var resultado = await Crear(cuenta, nombre[..Math.Min(120, nombre.Length)], null, sub);
            if (resultado != null) return resultado;
            await flujos.Correo(email, "Bienvenida");
        }
        if (!cuenta.Activa || await users.IsLockedOutAsync(cuenta)) return Unauthorized();
        Response.Headers.CacheControl = "no-store";
        return Ok(await Sesion(cuenta));
    }

    [HttpPost("recuperacion")]
    public async Task<IActionResult> Recuperar(Correo entrada)
    {
        var cuenta = await users.FindByEmailAsync(entrada.Email.Trim());
        if (cuenta is { Activa: true, PasswordHash: not null })
        {
            var token = await users.GeneratePasswordResetTokenAsync(cuenta);
            var enlace = config["PublicUrl"]!.TrimEnd('/') + "/api/auth/restablecer#"
                + QueryString.Create(new Dictionary<string, string?>
                {
                    ["id"] = cuenta.Id,
                    ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))
                }).Value![1..];
            await flujos.Correo(cuenta.Email!, "Recuperacion", enlace);
        }
        return Accepted(new { mensaje = "Si la cuenta es elegible, se solicitará el envío de un enlace." });
    }

    [HttpGet("restablecer")]
    public ContentResult Formulario()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Content("""
        <!doctype html><html lang="es"><meta charset="utf-8"><title>Restablecer contraseña</title>
        <h1>Restablecer contraseña</h1>
        <form id="form"><label>Nueva contraseña <input id="clave" type="password" autocomplete="new-password" required minlength="12"></label>
        <button>Restablecer</button></form><p id="estado" role="status"></p>
        <script>
        const params = new URLSearchParams(location.hash.slice(1));
        history.replaceState(null, "", location.pathname);
        document.getElementById("form").addEventListener("submit", async event => {
          event.preventDefault();
          const clave = document.getElementById("clave");
          const estado = document.getElementById("estado");
          try {
            const response = await fetch(location.pathname, {
              method: "POST",
              headers: {"Content-Type": "application/json"},
              body: JSON.stringify({usuarioId: params.get("id"), token: params.get("token"), clave: clave.value})
            });
            estado.textContent = response.ok ? "Contraseña actualizada." : "Enlace inválido o contraseña fuera de los requisitos.";
          } catch {
            estado.textContent = "No se pudo conectar. Intenta nuevamente.";
          }
          clave.value = "";
        });
        </script></html>
        """, "text/html; charset=utf-8");
    }

    [HttpPost("restablecer")]
    public async Task<IActionResult> Restablecer(Reinicio entrada)
    {
        var cuenta = await users.FindByIdAsync(entrada.UsuarioId);
        if (cuenta is not { Activa: true, PasswordHash: not null }) return BadRequest("Enlace inválido.");
        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(entrada.Token)); }
        catch (FormatException) { return BadRequest("Enlace inválido."); }
        var resultado = await users.ResetPasswordAsync(cuenta, token, entrada.Clave);
        return resultado.Succeeded ? NoContent() : BadRequest(resultado.Errors.Select(e => e.Description));
    }

    [Authorize, HttpPut("clave")]
    public async Task<IActionResult> Cambiar(CambioClave entrada)
    {
        var cuenta = await users.FindByIdAsync(User.FindFirst("sub")!.Value);
        if (cuenta == null) return Unauthorized();
        var resultado = await users.ChangePasswordAsync(cuenta, entrada.Actual, entrada.Nueva);
        return resultado.Succeeded ? NoContent() : BadRequest(resultado.Errors.Select(e => e.Description));
    }

    private async Task<object> Sesion(Cuenta cuenta)
    {
        var roles = await users.GetRolesAsync(cuenta);
        return new { usuarioId = cuenta.Id, roles, accessToken = jwt.Emitir(cuenta.Id, roles), expiresIn = 900 };
    }
}

public record Registro([Required, MaxLength(120)] string Nombre,
    [Required, EmailAddress, MaxLength(254)] string Correo,
    [Required, StringLength(128, MinimumLength = 12)] string Clave,
    [Required, MaxLength(128)] string Confirmacion);
public record Credenciales([Required, EmailAddress, MaxLength(254)] string Correo, [Required, MaxLength(128)] string Clave);
public record Correo([Required, EmailAddress, MaxLength(254)] string Email);
public record Reinicio([Required, MaxLength(450)] string UsuarioId, [Required, MaxLength(4096)] string Token,
    [Required, StringLength(128, MinimumLength = 12)] string Clave);
public record CambioClave([Required, MaxLength(128)] string Actual, [Required, StringLength(128, MinimumLength = 12)] string Nueva);
public record EstadoToken([Required] string UsuarioId, [Required] string[] Roles);
