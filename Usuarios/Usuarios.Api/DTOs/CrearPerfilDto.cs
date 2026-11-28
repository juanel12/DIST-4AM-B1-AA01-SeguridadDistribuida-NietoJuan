using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.DTOs
{
    public class CrearPerfilDto
    {
        [Required]
        public int UsuarioId { get; set; }

        [Required]
        public string NombreCompleto { get; set; } = string.Empty;

        [Required, EmailAddress]
        public string Correo { get; set; } = string.Empty;
    }
}