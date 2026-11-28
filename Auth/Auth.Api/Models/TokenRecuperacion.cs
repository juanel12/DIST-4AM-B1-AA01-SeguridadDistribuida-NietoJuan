using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auth.Api.Models
{
    [Table("TokensRecuperacion")]
    public class TokenRecuperacion
    {
        [Key]
        public int Id { get; set; }
        public int UsuarioId { get; set; }



        [Required]
        public string TokenHash { get; set; } = string.Empty;
        
        public DateTime ExpiraEn { get; set; }
        public bool Usado { get; set; } = false;
        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    }
}