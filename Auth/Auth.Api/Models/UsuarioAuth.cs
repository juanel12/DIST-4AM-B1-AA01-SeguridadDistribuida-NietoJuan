using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auth.Api.Models
{
    [Table("UsuariosAuth")]
    public class UsuarioAuth
    {
        [Key]
        public int Id { get; set; }



        [Required]
        public string Correo { get; set; } = string.Empty;

        public string? PasswordHash { get; set; }



        [Required]
        public string Rol { get; set; } = "Cliente";


        [Required]
        public string EstadoCuenta { get; set; } = "Activa";

        public int IntentosFallidos { get; set; } = 0;

        public DateTime? BloqueadoHasta { get; set; }

        public string? GoogleSub { get; set; }

        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    }
}