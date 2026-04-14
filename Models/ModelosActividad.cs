using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ErpPilAndinaWeb.Models
{
    [Table("LogAccesos", Schema = "seguridad")]
    public class LogAcceso
    {
        [Key]
        public int IdLog { get; set; }

        public int IdUsuario { get; set; }

        [Column("dtFecha")]
        public DateOnly Fecha { get; set; }

        [Column("tmHora")]
        public TimeOnly Hora { get; set; }

        [Column("strIpOrigen")]
        public string IpOrigen { get; set; } = string.Empty;

        [Column("strAccion")]
        public string Accion { get; set; } = string.Empty;

        [Column("strModulo")]
        public string Modulo { get; set; } = string.Empty;

        [Column("strResultado")]
        public string Resultado { get; set; } = string.Empty;

        [Column("strUserAgent")]
        public string? UserAgent { get; set; }
    }

    [Table("AlertasSeguridad", Schema = "seguridad")]
    public class AlertaSeguridad
    {
        [Key]
        public int IdAlerta { get; set; }

        public int? IdUsuario { get; set; }

        [Column("strTipo")]
        public string Tipo { get; set; } = string.Empty;

        [Column("strDescripcion")]
        public string Descripcion { get; set; } = string.Empty;

        [Column("dttFecha")]
        public DateTime Fecha { get; set; }

        [Column("bitAtendida")]
        public bool Atendida { get; set; }

        [Column("strNivelCrit")]
        public string NivelCriticidad { get; set; } = string.Empty;
    }

    public class PanelActividadViewModel
    {
        public int AccesosHoy           { get; set; }
        public int LoginsExitososHoy    { get; set; }
        public int IntentosFallidosHoy  { get; set; }
        public int AlertasPendientes    { get; set; }
        public int UsuariosActivosHoy   { get; set; }
        public List<LogAccesoDetalle> AccesosRecientes { get; set; } = new();
        public List<AlertaDetalle>    Alertas          { get; set; } = new();
    }

    public class LogAccesoDetalle
    {
        public int      IdLog          { get; set; }
        public string   Username       { get; set; } = string.Empty;
        public string   NombreCompleto { get; set; } = string.Empty;
        public string   Rol            { get; set; } = string.Empty;
        public DateOnly Fecha          { get; set; }
        public TimeOnly Hora           { get; set; }
        public string   IpOrigen       { get; set; } = string.Empty;
        public string   Accion         { get; set; } = string.Empty;
        public string   Modulo         { get; set; } = string.Empty;
        public string   Resultado      { get; set; } = string.Empty;
        public string   Dispositivo    { get; set; } = string.Empty;
        public string   Navegador      { get; set; } = string.Empty;
        public string   ColorEstado    { get; set; } = string.Empty;
    }

    public class AlertaDetalle
    {
        public int      IdAlerta        { get; set; }
        public string   Username        { get; set; } = string.Empty;
        public string   Tipo            { get; set; } = string.Empty;
        public string   Descripcion     { get; set; } = string.Empty;
        public DateTime Fecha           { get; set; }
        public string   NivelCriticidad { get; set; } = string.Empty;
    }
}
