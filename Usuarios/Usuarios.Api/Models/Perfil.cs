using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Usuarios.Api.Models
{
    [Table("Perfiles")]
    public class Perfil
    {
        [Key]
        public int Id { get; set; }
        public int UsuarioId { get; set; }


        [Required]
        public string NombreCompleto { get; set; } = string.Empty;


        [Required]
        public string Correo { get; set; } = string.Empty;
        public string? Telefono { get; set; }
        public string? Direccion { get; set; }
        public string? Ciudad { get; set; }
        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
        public DateTime? FechaActualizacion { get; set; }
    }
}