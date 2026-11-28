using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs
{
    public class SolicitarRecuperacionDto
    {
        [Required, EmailAddress]
        public string Correo { get; set; } = string.Empty;
    }

    public class RestablecerPasswordDto
    {
        [Required]
        public string Token { get; set; } = string.Empty;

        [Required, MinLength(6)]
        public string NuevaPassword { get; set; } = string.Empty;

        [Required]
        public string ConfirmarPassword { get; set; } = string.Empty;
    }
}