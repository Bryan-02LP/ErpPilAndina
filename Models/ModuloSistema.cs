using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ErpPilAndinaWeb.Models
{
    [Table("ModulosSistema", Schema = "seguridad")]
    public class ModuloSistema
    {
        [Key]
        public int IdModulo { get; set; }

        [Column("strNombre")]
        public string Nombre { get; set; } = string.Empty;

        [Column("strDescripcion")]
        public string Descripcion { get; set; } = string.Empty;

        [Column("strRutaUrl")]
        public string RutaUrl { get; set; } = string.Empty;

        [Column("strIcono")]
        public string Icono { get; set; } = string.Empty;

        [Column("bitEstado")]
        public bool Estado { get; set; } = true;

        [Column("intOrden")]
        public int Orden { get; set; }
    }
}
