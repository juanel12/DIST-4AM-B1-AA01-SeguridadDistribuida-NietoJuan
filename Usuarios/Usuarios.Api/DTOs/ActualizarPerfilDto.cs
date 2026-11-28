using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.DTOs
{
    public class ActualizarPerfilDto
    {
        [Required]
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Telefono { get; set; }
        public string? Direccion { get; set; }
        public string? Ciudad { get; set; }
    }
}