using Auth.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Data
{
    public class AuthDbContext : DbContext
    {
        public AuthDbContext(DbContextOptions<AuthDbContext> options)
            : base(options)
        {
        }

        public DbSet<UsuarioAuth> UsuariosAuth { get; set; }
        public DbSet<TokenRecuperacion> TokensRecuperacion { get; set; }
    }
}