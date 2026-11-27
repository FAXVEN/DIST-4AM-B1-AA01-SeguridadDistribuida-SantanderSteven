using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

public class UsuariosDb(DbContextOptions<UsuariosDb> options) : DbContext(options)
{
    public DbSet<Perfil> Perfiles => Set<Perfil>();
}

public class Perfil
{
    [Key, MaxLength(450)] public required string UsuarioId { get; init; }
    [MaxLength(120)] public required string Nombre { get; set; }
    [MaxLength(30)] public string? Telefono { get; set; }
}

public record CrearPerfil([Required, MaxLength(450)] string UsuarioId, [Required, MaxLength(120)] string Nombre);
public record EditarPerfil([Required, MaxLength(120)] string Nombre, [MaxLength(30)] string? Telefono);

[ApiController, Route("api/perfiles")]
public class PerfilesController(UsuariosDb db) : ControllerBase
{
    [Interno, HttpPost("interno")]
    public async Task<IActionResult> Crear(CrearPerfil entrada, CancellationToken ct)
    {
        if (await db.Perfiles.AnyAsync(p => p.UsuarioId == entrada.UsuarioId, ct))
            return NoContent();
        db.Perfiles.Add(new Perfil { UsuarioId = entrada.UsuarioId, Nombre = entrada.Nombre.Trim() });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        { return NoContent(); }
        return StatusCode(201);
    }

    [Authorize, HttpGet("me")]
    public Task<IActionResult> Propio() => Consultar(User.FindFirst("sub")!.Value);

    [Authorize, HttpGet("{id}")]
    public async Task<IActionResult> Consultar(string id)
    {
        if (User.FindFirst("sub")?.Value != id) return Forbid();
        var perfil = await db.Perfiles.FindAsync(id);
        return perfil == null ? NotFound() : Ok(perfil);
    }

    [Authorize, HttpPut("me")]
    public async Task<IActionResult> Actualizar(EditarPerfil entrada)
    {
        var perfil = await db.Perfiles.FindAsync(User.FindFirst("sub")!.Value);
        if (perfil == null) return NotFound();
        perfil.Nombre = entrada.Nombre.Trim();
        perfil.Telefono = entrada.Telefono?.Trim();
        await db.SaveChangesAsync();
        return Ok(perfil);
    }

    [Authorize(Roles = "Administrador"), HttpGet]
    public async Task<IActionResult> Listar() => Ok(await db.Perfiles.AsNoTracking().ToListAsync());
}
