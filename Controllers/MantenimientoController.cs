using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class MantenimientoController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public MantenimientoController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Mantenimiento"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new MantDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Maquinaria: IdMaquina, IdArea, strCodigo, strNombre, strMarca, strModelo, strNumSerie, dtFechaAdq, intVidaUtilAnios, bitEstado
                // OrdenesMantenimiento: IdOM, IdMaquina, IdPlan, strTipo, dtFechaProg, dtFechaReal, strEstado, decCostoReal, strResponsable
                // FallasReportadas: IdFalla, IdMaquina, dttFecha, strDescripcion, strGravedad, IdOperador, strEstado
                // PlanesMantenimiento: IdPlan, IdMaquina, strTipo, intFrecDias, strDescripcion, decCostoEstim, bitEstado
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM mantenimiento.OrdenesMantenimiento WHERE strEstado IN ('Pendiente','En proceso')),
                  (SELECT COUNT(*) FROM mantenimiento.Maquinaria WHERE bitEstado=1),
                  (SELECT COUNT(*) FROM mantenimiento.FallasReportadas WHERE strEstado='Abierto'),
                  (SELECT COUNT(*) FROM mantenimiento.PlanesMantenimiento WHERE bitEstado=1)", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.OrdenesActivas=r.GetInt32(0); vm.TotalMaquinas=r.GetInt32(1); vm.FallasAbiertas=r.GetInt32(2); vm.MantenimientosProximos=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult OrdenesTrabajo(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<OrdenMantRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // OrdenesMantenimiento: IdOM, IdMaquina, IdPlan, strTipo, dtFechaProg, dtFechaReal, strEstado, decCostoReal, strResponsable
                string where = string.IsNullOrEmpty(estado)?"":"WHERE om.strEstado=@est";
                using var cmd = new SqlCommand($@"SELECT om.IdOM,
                    'OM-'+RIGHT('000'+CAST(om.IdOM AS VARCHAR),4),
                    m.strNombre, om.strTipo, om.dtFechaProg, om.strEstado,
                    ISNULL(om.strResponsable,'Media') AS strPrioridad
                    FROM mantenimiento.OrdenesMantenimiento om
                    JOIN mantenimiento.Maquinaria m ON m.IdMaquina=om.IdMaquina
                    {where} ORDER BY om.dtFechaProg DESC", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new OrdenMantRow { Id=rd.GetInt32(0), Numero=rd.GetString(1), Maquina=rd.GetString(2), TipoMant=rd.GetString(3), FechaSolicitud=rd.GetDateTime(4), Estado=rd.GetString(5), Prioridad="Media" });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearOrden([FromBody] OrdenMantDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // OrdenesMantenimiento: IdOM, IdMaquina, IdPlan, strTipo, dtFechaProg, dtFechaReal, strEstado, decCostoReal, strResponsable
                using var cmd = new SqlCommand(@"INSERT INTO mantenimiento.OrdenesMantenimiento(IdMaquina,IdPlan,strTipo,dtFechaProg,dtFechaReal,strEstado,decCostoReal,strResponsable)
                    VALUES(@maq,NULL,@tipo,GETDATE(),NULL,'Pendiente',0,@resp)", conn);
                cmd.Parameters.AddWithValue("@maq", dto.IdMaquinaria);
                cmd.Parameters.AddWithValue("@tipo", dto.TipoMantenimiento);
                cmd.Parameters.AddWithValue("@resp", dto.Prioridad);
                cmd.ExecuteNonQuery(); return Json(new { ok=true, numero=$"OM-{DateTime.Now:MMdd}" });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoOrden([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string extra = dto.Estado=="Finalizado" ? ",dtFechaReal=GETDATE()" : "";
                using var cmd = new SqlCommand($"UPDATE mantenimiento.OrdenesMantenimiento SET strEstado=@est{extra} WHERE IdOM=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Equipos(string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Buscar=buscar;
            var lista = new List<MaquinariaRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(buscar)?"":"WHERE strNombre LIKE @bus OR strCodigo LIKE @bus";
                // Maquinaria: IdMaquina, IdArea, strCodigo, strNombre, strMarca, strModelo, strNumSerie, dtFechaAdq, intVidaUtilAnios, bitEstado
                using var cmd = new SqlCommand($@"SELECT IdMaquina, strCodigo, strNombre, ISNULL(strMarca,''),
                    ISNULL(strModelo,''), dtFechaAdq, 'Operativo' AS strEstado, bitEstado
                    FROM mantenimiento.Maquinaria {where} ORDER BY strNombre", conn);
                if (!string.IsNullOrEmpty(buscar)) cmd.Parameters.AddWithValue("@bus",$"%{buscar}%");
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new MaquinariaRow { Id=rd.GetInt32(0), Codigo=rd.GetString(1), Nombre=rd.GetString(2), Marca=rd.GetString(3), Modelo=rd.GetString(4), FechaAdq=rd.IsDBNull(5)?null:DateOnly.FromDateTime(rd.GetDateTime(5)), Estado=rd.GetString(6), Activo=rd.GetBoolean(7) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarEquipo([FromBody] MaquinariaDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Maquinaria: IdMaquina, IdArea, strCodigo, strNombre, strMarca, strModelo, strNumSerie, dtFechaAdq, intVidaUtilAnios, bitEstado
                using var cmd = new SqlCommand(@"INSERT INTO mantenimiento.Maquinaria(IdArea,strCodigo,strNombre,strMarca,strModelo,strNumSerie,dtFechaAdq,intVidaUtilAnios,bitEstado)
                    VALUES(1,@cod,@nom,@marca,@mod,'SN-001',@fa,10,1)", conn);
                cmd.Parameters.AddWithValue("@cod", dto.Codigo);
                cmd.Parameters.AddWithValue("@nom", dto.Nombre);
                cmd.Parameters.AddWithValue("@marca", (object?)dto.Marca ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@mod", (object?)dto.Modelo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@fa", (object?)dto.FechaAdq ?? DBNull.Value);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EliminarEquipo([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE mantenimiento.Maquinaria SET bitEstado=0 WHERE IdMaquina=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Preventivo() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var lista = new List<PlanMantRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // PlanesMantenimiento: IdPlan, IdMaquina, strTipo, intFrecDias, strDescripcion, decCostoEstim, bitEstado
                using var cmd = new SqlCommand(@"SELECT pm.IdPlan, m.strNombre,
                    ISNULL(pm.strDescripcion,''), pm.intFrecDias,
                    (SELECT MAX(dtFechaReal) FROM mantenimiento.OrdenesMantenimiento om WHERE om.IdPlan=pm.IdPlan) AS dtUltimo,
                    DATEADD(DAY, pm.intFrecDias,
                        ISNULL((SELECT MAX(dtFechaReal) FROM mantenimiento.OrdenesMantenimiento om WHERE om.IdPlan=pm.IdPlan), GETDATE())
                    ) AS dtProximo,
                    pm.bitEstado
                    FROM mantenimiento.PlanesMantenimiento pm
                    JOIN mantenimiento.Maquinaria m ON m.IdMaquina=pm.IdMaquina
                    ORDER BY dtProximo", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new PlanMantRow { Id=rd.GetInt32(0), Maquina=rd.GetString(1), Descripcion=rd.GetString(2), FrecuenciaDias=rd.GetInt32(3), UltimoMant=rd.IsDBNull(4)?null:DateOnly.FromDateTime(rd.GetDateTime(4)), ProximoMant=DateOnly.FromDateTime(rd.GetDateTime(5)), Activo=rd.GetBoolean(6) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarPlan([FromBody] PlanMantDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // PlanesMantenimiento: IdPlan, IdMaquina, strTipo, intFrecDias, strDescripcion, decCostoEstim, bitEstado
                using var cmd = new SqlCommand(@"INSERT INTO mantenimiento.PlanesMantenimiento(IdMaquina,strTipo,intFrecDias,strDescripcion,decCostoEstim,bitEstado)
                    VALUES(@maq,'Preventivo',@freq,@desc,0,1)", conn);
                cmd.Parameters.AddWithValue("@maq", dto.IdMaquinaria);
                cmd.Parameters.AddWithValue("@freq", dto.FrecuenciaDias);
                cmd.Parameters.AddWithValue("@desc", dto.Descripcion);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EjecutarPlan([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Crear una orden de mantenimiento como registro de ejecución
                using var cmdGet = new SqlCommand("SELECT IdMaquina FROM mantenimiento.PlanesMantenimiento WHERE IdPlan=@id", conn);
                cmdGet.Parameters.AddWithValue("@id", dto.Id);
                var idMaq = cmdGet.ExecuteScalar();
                if (idMaq != null) {
                    using var cmd = new SqlCommand(@"INSERT INTO mantenimiento.OrdenesMantenimiento(IdMaquina,IdPlan,strTipo,dtFechaProg,dtFechaReal,strEstado,decCostoReal,strResponsable)
                        VALUES(@maq,@plan,'Preventivo',GETDATE(),GETDATE(),'Finalizado',0,'Sistema')", conn);
                    cmd.Parameters.AddWithValue("@maq", idMaq);
                    cmd.Parameters.AddWithValue("@plan", dto.Id);
                    cmd.ExecuteNonQuery();
                }
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class MantDashViewModel { public int OrdenesActivas,TotalMaquinas,FallasAbiertas,MantenimientosProximos; }
    public class OrdenMantRow { public int Id; public string Numero="",Maquina="",TipoMant="",Estado="",Prioridad=""; public DateTime FechaSolicitud; }
    public record OrdenMantDto(int IdMaquinaria, string TipoMantenimiento, string? Descripcion, string Prioridad);
    public class MaquinariaRow { public int Id; public string Codigo="",Nombre="",Marca="",Modelo="",Estado=""; public DateOnly? FechaAdq; public bool Activo; }
    public record MaquinariaDto(string Codigo, string Nombre, string? Marca, string? Modelo, DateTime? FechaAdq);
    public class PlanMantRow { public int Id,FrecuenciaDias; public string Maquina="",Descripcion=""; public DateOnly? UltimoMant; public DateOnly ProximoMant; public bool Activo; }
    public record PlanMantDto(int IdMaquinaria, string Descripcion, int FrecuenciaDias, DateTime ProximoMant);
}
