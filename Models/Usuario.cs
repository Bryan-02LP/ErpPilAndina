using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ErpPilAndinaWeb.Models
{
    [Table("Usuarios", Schema = "seguridad")]
    public class Usuario
    {
        [Key]
        public int IdUsuario { get; set; }

        [Column("strUsername")]
        public string Username { get; set; } = string.Empty;

        [Column("chrPasswordHash")]
        public string PasswordHash { get; set; } = string.Empty;

        [Column("strEmail")]
        public string Email { get; set; } = string.Empty;

        [Column("strEmail2FA")]
        public string Email2FA { get; set; } = string.Empty;

        [Column("strNombreCompleto")]
        public string NombreCompleto { get; set; } = string.Empty;

        [Column("strModuloPrinc")]
        public string ModuloPrincipal { get; set; } = string.Empty;

        [Column("dttUltimoAcceso")]
        public DateTime? UltimoAcceso { get; set; }

        [Column("bitEstado")]
        public bool Estado { get; set; } = true;

        [Column("intIntentosFall")]
        public int IntentosFallidos { get; set; } = 0;

        [Column("dttFechaReg")]
        public DateTime FechaRegistro { get; set; }
    }
}
