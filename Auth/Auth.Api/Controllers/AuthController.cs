using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Auth.Api.Data;
using Auth.Api.DTOs;
using Auth.Api.Models;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AuthDbContext _context;
        private readonly IConfiguration _config;
        private readonly IHttpClientFactory _httpClientFactory;

        public AuthController(
            AuthDbContext context,
            IConfiguration config,
            IHttpClientFactory httpClientFactory)
        {
            _context = context;
            _config = config;
            _httpClientFactory = httpClientFactory;
        }

        [HttpGet("google-client-id")]
        public IActionResult ObtenerGoogleClientId()
        {
            return Ok(new { clientId = _config["Google:ClientId"] ?? string.Empty });
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto, CancellationToken ct)
        {
            if (dto.Password != dto.ConfirmarPassword)
                return BadRequest(new { mensaje = "Las contraseñas no coinciden." });

            var correoExiste = await _context.UsuariosAuth.AnyAsync(u => u.Correo == dto.Correo, ct);
            if (correoExiste)
                return Conflict(new { mensaje = "El correo ya está registrado." });

            var usuario = new UsuarioAuth
            {
                Correo = dto.Correo,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                Rol = "Cliente",
                EstadoCuenta = "Pendiente",
                FechaCreacion = DateTime.UtcNow
            };

            _context.UsuariosAuth.Add(usuario);
            await _context.SaveChangesAsync(ct);

            var apiKey = _config["ServiceAuth:ApiKey"] ?? string.Empty;
            var clienteUsuarios = _httpClientFactory.CreateClient("UsuariosApi");
            clienteUsuarios.DefaultRequestHeaders.Remove("X-Service-Key");
            clienteUsuarios.DefaultRequestHeaders.Add("X-Service-Key", apiKey);

            try
            {
                var perfilDto = new
                {
                    UsuarioId = usuario.Id,
                    NombreCompleto = dto.NombreCompleto,
                    Correo = dto.Correo
                };

                using var respPerfil = await clienteUsuarios.PostAsJsonAsync("api/perfiles/interno", perfilDto, ct);
                if (!respPerfil.IsSuccessStatusCode)
                {
                    return StatusCode(503, new
                    {
                        mensaje = "No se pudo crear el perfil en Usuarios.Api. La cuenta quedó en estado Pendiente."
                    });
                }
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                return StatusCode(503, new
                {
                    mensaje = "Tiempo de espera agotado al conectar con Usuarios.Api. La cuenta quedó en estado Pendiente."
                });
            }
            catch (HttpRequestException)
            {
                return StatusCode(503, new
                {
                    mensaje = "Usuarios.Api no está disponible. La cuenta quedó en estado Pendiente."
                });
            }

            usuario.EstadoCuenta = "Activa";
            await _context.SaveChangesAsync(ct);

            bool correoEnviado = await EnviarNotificacionAsync(
                usuario.Id,
                usuario.Correo,
                "Bienvenido al Sistema Comercial",
                $"<p>Hola {dto.NombreCompleto}, tu cuenta ha sido registrada con éxito.</p>",
                "Bienvenida",
                ct);

            return Ok(new
            {
                mensaje = "Usuario registrado correctamente.",
                usuarioId = usuario.Id,
                rol = usuario.Rol,
                correoBienvenidaEnviado = correoEnviado
            });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto, CancellationToken ct)
        {
            var usuario = await _context.UsuariosAuth.FirstOrDefaultAsync(u => u.Correo == dto.Correo, ct);
            if (usuario == null)
                return Unauthorized(new { mensaje = "Credenciales inválidas." });

            if (usuario.EstadoCuenta != "Activa")
                return Unauthorized(new { mensaje = "La cuenta no está activa." });

            if (usuario.BloqueadoHasta != null && usuario.BloqueadoHasta > DateTime.UtcNow)
                return StatusCode(423, new { mensaje = "Cuenta bloqueada temporalmente por intentos fallidos." });

            if (string.IsNullOrEmpty(usuario.PasswordHash) ||
                !BCrypt.Net.BCrypt.Verify(dto.Password, usuario.PasswordHash))
            {
                usuario.IntentosFallidos++;
                if (usuario.IntentosFallidos >= 5)
                {
                    usuario.BloqueadoHasta = DateTime.UtcNow.AddMinutes(5);
                }
                await _context.SaveChangesAsync(ct);
                return Unauthorized(new { mensaje = "Credenciales inválidas." });
            }

            usuario.IntentosFallidos = 0;
            usuario.BloqueadoHasta = null;
            await _context.SaveChangesAsync(ct);

            var token = GenerarJwt(usuario);
            return Ok(new
            {
                token,
                usuario = new { usuario.Id, usuario.Correo, usuario.Rol }
            });
        }

        [HttpPost("google")]
        public async Task<IActionResult> LoginGoogle([FromBody] GoogleLoginDto dto, CancellationToken ct)
        {
            var googleClientId = _config["Google:ClientId"];
            if (string.IsNullOrEmpty(googleClientId))
                return StatusCode(500, new { mensaje = "Google:ClientId no configurado." });

            GoogleJsonWebSignature.Payload payload;
            try
            {
                var settings = new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = new[] { googleClientId }
                };
                payload = await GoogleJsonWebSignature.ValidateAsync(dto.IdToken, settings);
            }
            catch (Exception)
            {
                return Unauthorized(new { mensaje = "Token de Google inválido." });
            }

            if (!payload.EmailVerified)
                return Unauthorized(new { mensaje = "El correo de Google no está verificado." });

            var usuario = await _context.UsuariosAuth
                .FirstOrDefaultAsync(u => u.GoogleSub == payload.Subject, ct);

            if (usuario == null)
            {
                var existeLocal = await _context.UsuariosAuth.AnyAsync(u => u.Correo == payload.Email, ct);
                if (existeLocal)
                {
                    return Conflict(new
                    {
                        mensaje = "Ya existe una cuenta local con ese correo. Inicia sesión con tu contraseña."
                    });
                }

                usuario = new UsuarioAuth
                {
                    Correo = payload.Email,
                    GoogleSub = payload.Subject,
                    Rol = "Cliente",
                    EstadoCuenta = "Pendiente",
                    FechaCreacion = DateTime.UtcNow
                };

                _context.UsuariosAuth.Add(usuario);
                await _context.SaveChangesAsync(ct);

                var apiKey = _config["ServiceAuth:ApiKey"] ?? string.Empty;
                var clienteUsuarios = _httpClientFactory.CreateClient("UsuariosApi");
                clienteUsuarios.DefaultRequestHeaders.Remove("X-Service-Key");
                clienteUsuarios.DefaultRequestHeaders.Add("X-Service-Key", apiKey);

                try
                {
                    var perfilDto = new
                    {
                        UsuarioId = usuario.Id,
                        NombreCompleto = payload.Name ?? payload.Email,
                        Correo = payload.Email
                    };
                    using var resp = await clienteUsuarios.PostAsJsonAsync("api/perfiles/interno", perfilDto, ct);
                    if (!resp.IsSuccessStatusCode)
                        return StatusCode(503, new { mensaje = "No se pudo crear el perfil en Usuarios.Api." });
                }
                catch (Exception)
                {
                    return StatusCode(503, new { mensaje = "Usuarios.Api no disponible al registrar cuenta de Google." });
                }

                usuario.EstadoCuenta = "Activa";
                await _context.SaveChangesAsync(ct);
            }

            if (usuario.EstadoCuenta != "Activa")
                return Unauthorized(new { mensaje = "La cuenta no está activa." });

            var token = GenerarJwt(usuario);
            return Ok(new
            {
                token,
                usuario = new { usuario.Id, usuario.Correo, usuario.Rol }
            });
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] SolicitarRecuperacionDto dto, CancellationToken ct)
        {
            var usuario = await _context.UsuariosAuth
                .FirstOrDefaultAsync(u => u.Correo == dto.Correo && u.EstadoCuenta == "Activa", ct);

            if (usuario != null)
            {
                var tokenPlano = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                var tokenHash = HashSha256(tokenPlano);

                _context.TokensRecuperacion.Add(new TokenRecuperacion
                {
                    UsuarioId = usuario.Id,
                    TokenHash = tokenHash,
                    ExpiraEn = DateTime.UtcNow.AddMinutes(15),
                    Usado = false,
                    FechaCreacion = DateTime.UtcNow
                });
                await _context.SaveChangesAsync(ct);

                var enlace = $"{Request.Scheme}://{Request.Host}/index.html?token={tokenPlano}";
                var cuerpo = $"<p>Haz clic en el siguiente enlace para restablecer tu contraseña (expira en 15 minutos):</p><p><a href='{enlace}'>Restablecer contraseña</a></p>";

                await EnviarNotificacionAsync(
                    usuario.Id,
                    usuario.Correo,
                    "Recuperación de contraseña",
                    cuerpo,
                    "Recuperacion",
                    ct);
            }

            return Ok(new { mensaje = "Si el correo existe, se enviará un enlace de recuperación." });
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] RestablecerPasswordDto dto, CancellationToken ct)
        {
            if (dto.NuevaPassword != dto.ConfirmarPassword)
                return BadRequest(new { mensaje = "Las contraseñas no coinciden." });

            var tokenHash = HashSha256(dto.Token);
            var registro = await _context.TokensRecuperacion
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && !t.Usado && t.ExpiraEn > DateTime.UtcNow, ct);

            if (registro == null)
                return BadRequest(new { mensaje = "Token inválido, vencido o ya utilizado." });

            var usuario = await _context.UsuariosAuth.FindAsync(new object[] { registro.UsuarioId }, ct);
            if (usuario == null)
                return BadRequest(new { mensaje = "Usuario no encontrado." });

            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.NuevaPassword);
            usuario.IntentosFallidos = 0;
            usuario.BloqueadoHasta = null;
            registro.Usado = true;

            await _context.SaveChangesAsync(ct);
            return Ok(new { mensaje = "Contraseña restablecida correctamente." });
        }

        [Authorize]
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] CambiarPasswordDto dto, CancellationToken ct)
        {
            if (dto.NuevaPassword != dto.ConfirmarPassword)
                return BadRequest(new { mensaje = "Las contraseñas nuevas no coinciden." });

            var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(claimId, out var userId))
                return Unauthorized();

            var usuario = await _context.UsuariosAuth.FindAsync(new object[] { userId }, ct);
            if (usuario == null)
                return Unauthorized();

            if (string.IsNullOrEmpty(usuario.PasswordHash) ||
                !BCrypt.Net.BCrypt.Verify(dto.PasswordActual, usuario.PasswordHash))
            {
                return BadRequest(new { mensaje = "La contraseña actual es incorrecta." });
            }

            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.NuevaPassword);
            await _context.SaveChangesAsync(ct);

            return Ok(new { mensaje = "Contraseña actualizada correctamente." });
        }

        private string GenerarJwt(UsuarioAuth usuario)
        {
            var jwtKey = _config["Jwt:Key"]!;
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
                new Claim(ClaimTypes.Email, usuario.Correo),
                new Claim(ClaimTypes.Role, usuario.Rol)
            };

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(60),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private async Task<bool> EnviarNotificacionAsync(
            int usuarioId,
            string destinatario,
            string asunto,
            string cuerpoHtml,
            string tipo,
            CancellationToken ct)
        {
            try
            {
                var apiKey = _config["ServiceAuth:ApiKey"] ?? string.Empty;
                var cliente = _httpClientFactory.CreateClient("NotificacionesApi");
                cliente.DefaultRequestHeaders.Remove("X-Service-Key");
                cliente.DefaultRequestHeaders.Add("X-Service-Key", apiKey);

                var payload = new
                {
                    UsuarioId = usuarioId,
                    Destinatario = destinatario,
                    Asunto = asunto,
                    CuerpoHtml = cuerpoHtml,
                    Tipo = tipo
                };

                using var resp = await cliente.PostAsJsonAsync("api/notificaciones/enviar", payload, ct);
                return resp.IsSuccessStatusCode;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string HashSha256(string input)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes);
        }
    }
}