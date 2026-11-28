using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using Notificaciones.Api.Data;
using Notificaciones.Api.DTOs;
using Notificaciones.Api.Models;

namespace Notificaciones.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class NotificacionesController : ControllerBase
    {
        private readonly NotificacionesDbContext _context;
        private readonly IConfiguration _config;

        public NotificacionesController(NotificacionesDbContext context, IConfiguration config)
        {
            _context = context;
            _config = config;
        }

        [HttpPost("enviar")]
        public async Task<IActionResult> Enviar([FromBody] EnviarCorreoDto dto)
        {
            var apiKeyEsperada = _config["ServiceAuth:ApiKey"];
            if (!Request.Headers.TryGetValue("X-Service-Key", out var apiKeyRecibida) ||
                string.IsNullOrEmpty(apiKeyEsperada) ||
                apiKeyRecibida != apiKeyEsperada)
            {
                return Unauthorized(new { mensaje = "No autorizado para consumir el servicio de notificaciones." });
            }

            var registro = new EnvioCorreo
            {
                UsuarioId = dto.UsuarioId,
                Destinatario = dto.Destinatario,
                Asunto = dto.Asunto,
                Tipo = dto.Tipo,
                FechaEnvio = DateTime.UtcNow
            };

            try
            {
                var host = _config["Smtp:Host"]!;
                var port = int.Parse(_config["Smtp:Port"] ?? "587");
                var remitente = _config["Smtp:Remitente"]!;
                var password = _config["Smtp:Password"]!;

                using var cliente = new SmtpClient(host, port)
                {
                    Credentials = new NetworkCredential(remitente, password),
                    EnableSsl = true
                };

                using var mensaje = new MailMessage(remitente, dto.Destinatario, dto.Asunto, dto.CuerpoHtml)
                {
                    IsBodyHtml = true
                };

                await cliente.SendMailAsync(mensaje);
                registro.Estado = "Enviado";
            }
            catch (Exception ex)
            {
                registro.Estado = "Fallido";
                registro.DetalleError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;

                _context.EnviosCorreo.Add(registro);
                await _context.SaveChangesAsync();

                return StatusCode(500, new { mensaje = "Error al enviar el correo." });
            }

            _context.EnviosCorreo.Add(registro);
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Correo enviado correctamente.", id = registro.Id });
        }
    }
}