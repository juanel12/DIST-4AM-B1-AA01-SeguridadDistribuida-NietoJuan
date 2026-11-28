using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.DTOs
{
    public class EnviarCorreoDto
    {
        public int? UsuarioId { get; set; }

        [Required, EmailAddress]
        public string Destinatario { get; set; } = string.Empty;

       
        
        [Required]
        public string Asunto { get; set; } = string.Empty;

        
        [Required]
        public string CuerpoHtml { get; set; } = string.Empty;


        [Required]
        public string Tipo { get; set; } = string.Empty;
    }
}