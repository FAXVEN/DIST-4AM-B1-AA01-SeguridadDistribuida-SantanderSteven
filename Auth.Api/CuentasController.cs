using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

[ApiController, Route("api/cuentas"), Authorize(Roles = "Administrador")]
public class CuentasController(AuthDb db, UserManager<Cuenta> users) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar() => Ok(await users.Users
        .Select(u => new { usuarioId = u.Id, u.Email, u.Activa,
            roles = (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                     where ur.UserId == u.Id select r.Name).ToList() })
        .ToListAsync());

    [HttpPut("{id}/rol")]
    public Task<IActionResult> Rol(string id, RolEntrada entrada) =>
        entrada.Rol is "Cliente" or "Administrador"
            ? Actualizar(id, entrada.Rol, null)
            : Task.FromResult<IActionResult>(BadRequest("Rol inválido."));

    [HttpPut("{id}/estado")]
    public Task<IActionResult> Estado(string id, EstadoEntrada entrada) => Actualizar(id, null, entrada.Activa);

    private async Task<IActionResult> Actualizar(string id, string? rol, bool? activa)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var actor = await users.FindByIdAsync(User.FindFirst("sub")!.Value);
            if (actor is not { Activa: true } || !await users.IsInRoleAsync(actor, "Administrador"))
                return Forbid();
            var cuenta = await users.FindByIdAsync(id);
            if (cuenta == null) return NotFound();
            var roles = await users.GetRolesAsync(cuenta);
            if (cuenta.Activa && roles.Contains("Administrador") && (rol == "Cliente" || activa == false))
            {
                var admins = await users.GetUsersInRoleAsync("Administrador");
                if (!admins.Any(a => a.Id != id && a.Activa))
                    return Conflict("Debe permanecer un administrador activo.");
            }
            if (rol != null && !roles.Contains(rol))
            {
                if (!(await users.RemoveFromRolesAsync(cuenta, roles)).Succeeded ||
                    !(await users.AddToRoleAsync(cuenta, rol)).Succeeded)
                    return Conflict("La cuenta cambió. Intenta nuevamente.");
            }
            if (activa.HasValue)
            {
                cuenta.Activa = activa.Value;
                if (!(await users.UpdateAsync(cuenta)).Succeeded) return Conflict();
            }
            await tx.CommitAsync();
            return NoContent();
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            return Conflict("La cuenta cambió. Intenta nuevamente.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 1205 })
        {
            return Conflict("La cuenta cambió. Intenta nuevamente.");
        }
    }
}
public record RolEntrada(string Rol);
public record EstadoEntrada([System.ComponentModel.DataAnnotations.Required] bool? Activa);
