using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Controllers
{
    public class CalidadController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public CalidadController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Calidad"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new CalidadDashViewModel();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand(@"SELECT (SELECT COUNT(*) FROM calidad.InspeccionesCalidad WHERE CAST(dttFecha AS DATE)=CAST(GETDATE() AS DATE)),
              (SELECT COUNT(*) FROM calidad.NoConformidades WHERE strEstado='Abierto'),
              (SELECT COUNT(*) FROM calidad.Muestras WHERE strEstado='Pendiente'),
              (SELECT COUNT(*) FROM calidad.LaboratorioEquipos WHERE bitEstado=1)",conn);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { vm.InspeccionesHoy=r.GetInt32(0); vm.NoConformidadesAbiertas=r.GetInt32(1); vm.MuestrasPendientes=r.GetInt32(2); vm.EquiposActivos=r.GetInt32(3); }
            return View(vm);
        }

        public IActionResult Inspecciones(string? resultado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Resultado=resultado;
            var lista = new List<InspeccionRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            string where = string.IsNullOrEmpty(resultado)?"":"WHERE ic.strResultadoGral=@res";
            using var cmd = new SqlCommand($@"SELECT ic.IdInspeccion,m.strCodigo,ic.dttFecha,
                ic.strResultadoGral,ic.strObservaciones,e.strNombres+' '+e.strApellidos AS strAnalista
                FROM calidad.InspeccionesCalidad ic
                JOIN calidad.Muestras m ON m.IdMuestra=ic.IdMuestra
                LEFT JOIN rrhh.Empleados e ON e.IdEmpleado=ic.IdAnalista
                {where} ORDER BY ic.dttFecha DESC",conn);
            if (!string.IsNullOrEmpty(resultado)) cmd.Parameters.AddWithValue("@res",resultado);
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) lista.Add(new InspeccionRow { Id=rd.GetInt32(0), CodigoMuestra=rd.GetString(1), Fecha=rd.GetDateTime(2), Resultado=rd.GetString(3), Observaciones=rd.IsDBNull(4)?"":rd.GetString(4), Analista=rd.IsDBNull(5)?"":rd.GetString(5) });
            return View(lista);
        }

        [HttpPost]
        public IActionResult RegistrarInspeccion([FromBody] InspeccionDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO calidad.InspeccionesCalidad(IdMuestra,dttFecha,IdAnalista,strResultadoGral,strObservaciones)
                    VALUES(@m,GETDATE(),@a,@res,@obs)",conn);
                cmd.Parameters.AddWithValue("@m",dto.IdMuestra); cmd.Parameters.AddWithValue("@a",dto.IdAnalista);
                cmd.Parameters.AddWithValue("@res",dto.Resultado); cmd.Parameters.AddWithValue("@obs",(object?)dto.Observaciones??DBNull.Value);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult NoConformidades(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<NoConformidadRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            string where = string.IsNullOrEmpty(estado)?"":"WHERE nc.strEstado=@est";
            using var cmd = new SqlCommand($@"SELECT nc.IdNC,nc.strDescripcion,nc.strCausaRaiz,
                nc.strAccionCorrectiva,nc.strResponsable,nc.strEstado,nc.dtFechaCierre
                FROM calidad.NoConformidades nc {where} ORDER BY nc.IdNC DESC",conn);
            if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) lista.Add(new NoConformidadRow { Id=rd.GetInt32(0), Descripcion=rd.GetString(1), CausaRaiz=rd.IsDBNull(2)?"":rd.GetString(2), AccionCorrectiva=rd.IsDBNull(3)?"":rd.GetString(3), Responsable=rd.GetString(4), Estado=rd.GetString(5), FechaCierre=rd.IsDBNull(6)?null:DateOnly.FromDateTime(rd.GetDateTime(6)) });
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarNoConformidad([FromBody] NoConformidadDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO calidad.NoConformidades(IdInspeccion,strDescripcion,strCausaRaiz,strResponsable,strEstado)
                    VALUES(@ins,@desc,@causa,@resp,'Abierto')",conn);
                cmd.Parameters.AddWithValue("@ins",dto.IdInspeccion); cmd.Parameters.AddWithValue("@desc",dto.Descripcion);
                cmd.Parameters.AddWithValue("@causa",(object?)dto.CausaRaiz??DBNull.Value); cmd.Parameters.AddWithValue("@resp",dto.Responsable);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CerrarNoConformidad([FromBody] CerrarNcDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand("UPDATE calidad.NoConformidades SET strEstado='Cerrado',strAccionCorrectiva=@ac,dtFechaCierre=GETDATE() WHERE IdNC=@id",conn);
            cmd.Parameters.AddWithValue("@ac",dto.AccionCorrectiva); cmd.Parameters.AddWithValue("@id",dto.Id);
            cmd.ExecuteNonQuery(); return Json(new { ok=true });
        }

        public IActionResult Indicadores() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new CalidadKpiViewModel();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand(@"SELECT
                (SELECT COUNT(*) FROM calidad.InspeccionesCalidad WHERE strResultadoGral='Aprobado' AND MONTH(dttFecha)=MONTH(GETDATE())),
                (SELECT COUNT(*) FROM calidad.InspeccionesCalidad WHERE strResultadoGral='Rechazado' AND MONTH(dttFecha)=MONTH(GETDATE())),
                (SELECT COUNT(*) FROM calidad.NoConformidades WHERE strEstado='Abierto'),
                (SELECT COUNT(*) FROM calidad.NoConformidades WHERE strEstado='Cerrado' AND MONTH(dtFechaCierre)=MONTH(GETDATE())),
                (SELECT COUNT(*) FROM calidad.LaboratorioEquipos WHERE dtCalibracionProx <= DATEADD(DAY,30,GETDATE()))",conn);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { vm.AprobadosMes=r.GetInt32(0); vm.RechazadosMes=r.GetInt32(1); vm.NCAbiertas=r.GetInt32(2); vm.NCCerradasMes=r.GetInt32(3); vm.EquiposPorCalibrar=r.GetInt32(4); }
            return View(vm);
        }
    }

    public class CalidadDashViewModel { public int InspeccionesHoy,NoConformidadesAbiertas,MuestrasPendientes,EquiposActivos; }
    public class InspeccionRow { public int Id; public string CodigoMuestra="",Resultado="",Observaciones="",Analista=""; public DateTime Fecha; }
    public record InspeccionDto(int IdMuestra,int IdAnalista,string Resultado,string? Observaciones);
    public class NoConformidadRow { public int Id; public string Descripcion="",CausaRaiz="",AccionCorrectiva="",Responsable="",Estado=""; public DateOnly? FechaCierre; }
    public record NoConformidadDto(int IdInspeccion,string Descripcion,string? CausaRaiz,string Responsable);
    public record CerrarNcDto(int Id,string AccionCorrectiva);
    public class CalidadKpiViewModel { public int AprobadosMes,RechazadosMes,NCAbiertas,NCCerradasMes,EquiposPorCalibrar; }
}
