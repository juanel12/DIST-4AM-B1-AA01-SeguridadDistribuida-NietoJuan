using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs
{
    public class RegisterDto
    {
        [Required]
        public string NombreCompleto { get; set; } = string.Empty;

        [Required, EmailAddress]
        public string Correo { get; set; } = string.Empty;

        [Required, MinLength(6)]
        public string Password { get; set; } = string.Empty;

        [Required]
        public string ConfirmarPassword { get; set; } = string.Empty;
    }

    public class LoginDto
    {
        [Required, EmailAddress]
        public string Correo { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;
    }

    public class GoogleLoginDto
    {
        [Required]
        public string IdToken { get; set; } = string.Empty;
    }

    public class CambiarPasswordDto
    {
        [Required]
        public string PasswordActual { get; set; } = string.Empty;

        [Required, MinLength(6)]
        public string NuevaPassword { get; set; } = string.Empty;

        [Required]
        public string ConfirmarPassword { get; set; } = string.Empty;
    }

    public class CambiarRolDto
    {
        [Required]
        public string Rol { get; set; } = string.Empty;
    }

    public class CambiarEstadoDto
    {
        [Required]
        public string EstadoCuenta { get; set; } = string.Empty;
    }
}