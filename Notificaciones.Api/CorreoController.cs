using System.ComponentModel.DataAnnotations;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MimeKit;

public class CorreoDb(DbContextOptions<CorreoDb> options) : DbContext(options)
{
    public DbSet<EnvioCorreo> EnviosCorreo => Set<EnvioCorreo>();
}

public class EnvioCorreo
{
    public int Id { get; set; }
    [MaxLength(254)] public required string Destinatario { get; init; }
    [MaxLength(30)] public required string Tipo { get; init; }
    [MaxLength(20)] public string Estado { get; set; } = "Pendiente";
    public DateTime FechaUtc { get; init; } = DateTime.UtcNow;
}

public record EntradaCorreo([Required, EmailAddress, MaxLength(254)] string Destinatario,
    [Required] string Tipo, [MaxLength(4096)] string? Enlace);

[ApiController, Route("api/correos"), Interno]
public class CorreoController(CorreoDb db, IConfiguration config, ILogger<CorreoController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Enviar(EntradaCorreo entrada)
    {
        if (entrada.Tipo is not ("Bienvenida" or "Recuperacion") ||
            (entrada.Tipo == "Recuperacion" &&
            (!Uri.TryCreate(entrada.Enlace, UriKind.Absolute, out var uri) || uri.Scheme != "https")))
            return BadRequest();

        var envio = new EnvioCorreo { Tipo = entrada.Tipo, Destinatario = entrada.Destinatario };
        db.EnviosCorreo.Add(envio);
        await db.SaveChangesAsync();
        try
        {
            using var smtp = new SmtpClient();
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var mensaje = new MimeMessage();
            mensaje.From.Add(MailboxAddress.Parse(config["Smtp:Remitente"]!));
            mensaje.To.Add(MailboxAddress.Parse(entrada.Destinatario));
            mensaje.Subject = entrada.Tipo == "Bienvenida" ? "Bienvenido a AA01" : "Restablece tu contraseña";
            mensaje.Body = new TextPart("plain") { Text = entrada.Tipo == "Bienvenida"
                ? "Tu cuenta está lista." : $"Abre el enlace para restablecer tu contraseña:\n{entrada.Enlace}" };
            await smtp.ConnectAsync(config["Smtp:Servidor"] ?? throw new InvalidOperationException("Falta servidor SMTP."),
                config.GetValue("Smtp:Puerto", 587),
                SecureSocketOptions.StartTls, limite.Token);
            await smtp.AuthenticateAsync(
                config["Smtp:Usuario"] ?? throw new InvalidOperationException("Falta usuario SMTP."),
                config["Smtp:Clave"] ?? throw new InvalidOperationException("Falta clave SMTP."), limite.Token);
            await smtp.SendAsync(mensaje, limite.Token);
            envio.Estado = "AceptadoSMTP";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            envio.Estado = "Fallido";
            logger.LogWarning("Fallo de correo {Id}: {TipoError}", envio.Id, ex.GetType().Name);
        }
        await db.SaveChangesAsync();
        return envio.Estado == "Fallido" ? StatusCode(503) : Ok(new { envio.Id, envio.Estado });
    }
}
