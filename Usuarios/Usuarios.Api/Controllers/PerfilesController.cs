using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Usuarios.Api.Data;
using Usuarios.Api.DTOs;
using Usuarios.Api.Models;

namespace Usuarios.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PerfilesController : ControllerBase
    {
        private readonly UsuariosDbContext _context;
        private readonly IConfiguration _config;

        public PerfilesController(UsuariosDbContext context, IConfiguration config)
        {
            _context = context;
            _config = config;
        }

        [HttpPost("interno")]
        public async Task<IActionResult> CrearInterno([FromBody] CrearPerfilDto dto)
        {
            var apiKeyEsperada = _config["ServiceAuth:ApiKey"];
            if (!Request.Headers.TryGetValue("X-Service-Key", out var apiKeyRecibida) ||
                string.IsNullOrEmpty(apiKeyEsperada) ||
                apiKeyRecibida != apiKeyEsperada)
            {
                return Unauthorized(new { mensaje = "No autorizado para crear perfiles." });
            }

            var existe = await _context.Perfiles
                .AnyAsync(p => p.UsuarioId == dto.UsuarioId || p.Correo == dto.Correo);

            if (existe)
            {
                return Conflict(new { mensaje = "El perfil ya existe." });
            }

            var perfil = new Perfil
            {
                UsuarioId = dto.UsuarioId,
                NombreCompleto = dto.NombreCompleto,
                Correo = dto.Correo,
                FechaCreacion = DateTime.UtcNow
            };

            _context.Perfiles.Add(perfil);
            await _context.SaveChangesAsync();

            return Ok(perfil);
        }

        [Authorize]
        [HttpGet("mi-perfil")]
        public async Task<IActionResult> ObtenerMiPerfil()
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            if (usuarioId == null) return Unauthorized();

            var perfil = await _context.Perfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId.Value);

            if (perfil == null) return NotFound(new { mensaje = "Perfil no encontrado." });

            return Ok(perfil);
        }

        [Authorize]
        [HttpPut("mi-perfil")]
        public async Task<IActionResult> ActualizarMiPerfil([FromBody] ActualizarPerfilDto dto)
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            if (usuarioId == null) return Unauthorized();

            var perfil = await _context.Perfiles
                .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId.Value);

            if (perfil == null) return NotFound(new { mensaje = "Perfil no encontrado." });

            perfil.NombreCompleto = dto.NombreCompleto;
            perfil.Telefono = dto.Telefono;
            perfil.Direccion = dto.Direccion;
            perfil.Ciudad = dto.Ciudad;
            perfil.FechaActualizacion = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return Ok(perfil);
        }

        [Authorize]
        [HttpGet("{usuarioId:int}")]
        public async Task<IActionResult> ObtenerPorUsuarioId(int usuarioId)
        {
            var miUsuarioId = ObtenerUsuarioIdDelToken();
            if (miUsuarioId == null) return Unauthorized();

            var esAdmin = User.IsInRole("Administrador");
            if (!esAdmin && miUsuarioId.Value != usuarioId)
            {
                return Forbid();
            }

            var perfil = await _context.Perfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);

            if (perfil == null) return NotFound(new { mensaje = "Perfil no encontrado." });

            return Ok(perfil);
        }

        [Authorize(Roles = "Administrador")]
        [HttpGet]
        public async Task<IActionResult> ListarTodos()
        {
            var perfiles = await _context.Perfiles.AsNoTracking().ToListAsync();
            return Ok(perfiles);
        }

        private int? ObtenerUsuarioIdDelToken()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(claim, out var id) ? id : null;
        }
    }
}