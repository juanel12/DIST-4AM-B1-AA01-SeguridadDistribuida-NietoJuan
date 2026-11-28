using Auth.Api.Data;
using Auth.Api.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Administrador")]
    public class AdminController : ControllerBase
    {
        private readonly AuthDbContext _context;

        public AdminController(AuthDbContext context)
        {
            _context = context;
        }

        [HttpGet("usuarios")]
        public async Task<IActionResult> ListarUsuarios()
        {
            var usuarios = await _context.UsuariosAuth
                .AsNoTracking()
                .Select(u => new
                {
                    u.Id,
                    u.Correo,
                    u.Rol,
                    u.EstadoCuenta,
                    u.IntentosFallidos,
                    u.BloqueadoHasta,
                    u.FechaCreacion
                })
                .ToListAsync();

            return Ok(usuarios);
        }

        [HttpPut("usuarios/{id:int}/rol")]
        public async Task<IActionResult> CambiarRol(int id, [FromBody] CambiarRolDto dto)
        {
            if (dto.Rol != "Cliente" && dto.Rol != "Administrador")
                return BadRequest(new { mensaje = "Rol inválido. Use 'Cliente' o 'Administrador'." });

            var usuario = await _context.UsuariosAuth.FindAsync(id);
            if (usuario == null)
                return NotFound(new { mensaje = "Usuario no encontrado." });

            if (usuario.Rol == "Administrador" && dto.Rol == "Cliente")
            {
                var otrosAdminsActivos = await _context.UsuariosAuth
                    .CountAsync(u => u.Rol == "Administrador" && u.EstadoCuenta == "Activa" && u.Id != id);

                if (otrosAdminsActivos == 0)
                    return BadRequest(new { mensaje = "No se puede quitar el rol al último administrador activo." });
            }

            usuario.Rol = dto.Rol;
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Rol actualizado correctamente.", usuario.Id, usuario.Rol });
        }

        [HttpPut("usuarios/{id:int}/estado")]
        public async Task<IActionResult> CambiarEstado(int id, [FromBody] CambiarEstadoDto dto)
        {
            if (dto.EstadoCuenta != "Activa" && dto.EstadoCuenta != "Deshabilitada")
                return BadRequest(new { mensaje = "Estado inválido. Use 'Activa' o 'Deshabilitada'." });

            var usuario = await _context.UsuariosAuth.FindAsync(id);
            if (usuario == null)
                return NotFound(new { mensaje = "Usuario no encontrado." });

            if (usuario.Rol == "Administrador" && dto.EstadoCuenta == "Deshabilitada")
            {
                var otrosAdminsActivos = await _context.UsuariosAuth
                    .CountAsync(u => u.Rol == "Administrador" && u.EstadoCuenta == "Activa" && u.Id != id);

                if (otrosAdminsActivos == 0)
                    return BadRequest(new { mensaje = "No se puede deshabilitar al último administrador activo." });
            }

            usuario.EstadoCuenta = dto.EstadoCuenta;
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Estado actualizado correctamente.", usuario.Id, usuario.EstadoCuenta });
        }
    }
}