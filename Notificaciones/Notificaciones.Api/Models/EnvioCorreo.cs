using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notificaciones.Api.Models
{
    [Table("EnviosCorreo")]
    public class EnvioCorreo
    {
        [Key]
        public int Id { get; set; }
        public int? UsuarioId { get; set; }


        [Required]
        public string Destinatario { get; set; } = string.Empty;
        

        [Required]
        public string Asunto { get; set; } = string.Empty;
        

        [Required]
        public string Tipo { get; set; } = string.Empty;
        

        [Required]
        public string Estado { get; set; } = string.Empty;
        public string? DetalleError { get; set; }
        public DateTime FechaEnvio { get; set; } = DateTime.UtcNow;
    }
}