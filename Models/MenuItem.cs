using System.ComponentModel.DataAnnotations;

namespace ErpPilAndinaWeb.Models
{
    public class MenuItem
    {
        [Key]
        public int IdMenu { get; set; }

        public string Nombre { get; set; } = string.Empty;
        public string Ruta { get; set; } = string.Empty;
    }
}