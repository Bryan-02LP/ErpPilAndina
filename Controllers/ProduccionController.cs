using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class ProduccionController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public ProduccionController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Produccion"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new ProdDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM produccion.OrdenesProduccion WHERE strEstado='En proceso'),
                  (SELECT COUNT(*) FROM produccion.Productos WHERE bitEstado=1),
                  (SELECT COUNT(*) FROM produccion.RecetasBom WHERE bitActiva=1),
                  (SELECT COUNT(*) FROM produccion.OrdenesProduccion WHERE CAST(dttFechaFin AS DATE)=CAST(GETDATE() AS DATE))", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.OrdenesenProceso=r.GetInt32(0); vm.TotalProductos=r.GetInt32(1); vm.TotalRecetas=r.GetInt32(2); vm.FinalizadasHoy=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult OrdenesProd(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<OrdenProdRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(estado)?"":"WHERE op.strEstado=@est";
                // OrdenesProduccion: IdOrden, IdReceta, IdTurno, dttFechaInicio, dttFechaFin, decCantPlanif, decCantReal, strEstado, IdResponsable
                // Joined with RecetasBom -> Productos
                using var cmd = new SqlCommand($@"SELECT op.IdOrden,
                    ISNULL(pr.strNombre,'Receta #'+CAST(op.IdReceta AS VARCHAR)) AS strProducto,
                    op.decCantPlanif, op.dttFechaInicio, op.dttFechaFin, op.strEstado
                    FROM produccion.OrdenesProduccion op
                    LEFT JOIN produccion.RecetasBom rb ON rb.IdReceta=op.IdReceta
                    LEFT JOIN produccion.Productos pr ON pr.IdProducto=rb.IdProducto
                    {where} ORDER BY op.IdOrden DESC", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new OrdenProdRow {
                    Id=rd.GetInt32(0), Producto=rd.IsDBNull(1)?"":rd.GetString(1),
                    CantidadPlan=rd.GetDecimal(2),
                    FechaInicio=DateOnly.FromDateTime(rd.GetDateTime(3)),
                    FechaFin=rd.IsDBNull(4)?null:DateOnly.FromDateTime(rd.GetDateTime(4)),
                    Estado=rd.GetString(5)
                });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearOrden([FromBody] OrdenProdDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Necesitamos IdReceta e IdTurno - usamos defaults 1 si no se proveen
                using var cmd = new SqlCommand(@"INSERT INTO produccion.OrdenesProduccion(IdReceta,IdTurno,dttFechaInicio,dttFechaFin,decCantPlanif,strEstado,IdResponsable)
                    VALUES(@rec,@tur,@fi,@ff,@cant,'Planificada',@resp)", conn);
                cmd.Parameters.AddWithValue("@rec", dto.IdReceta > 0 ? dto.IdReceta : 1);
                cmd.Parameters.AddWithValue("@tur", dto.IdTurno > 0 ? dto.IdTurno : 1);
                cmd.Parameters.AddWithValue("@fi", dto.FechaInicio);
                cmd.Parameters.AddWithValue("@ff", (object?)dto.FechaFin ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@cant", dto.Cantidad);
                cmd.Parameters.AddWithValue("@resp", 1);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoOrden([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE produccion.OrdenesProduccion SET strEstado=@est WHERE IdOrden=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Lineas() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var lista = new List<LineaRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // EtapasProceso: IdEtapa, strNombre, strDescripcion, intDuracionMin, decTempMin, decTempMax, intOrden
                using var cmd = new SqlCommand("SELECT IdEtapa,strNombre,ISNULL(strDescripcion,''),intOrden FROM produccion.EtapasProceso ORDER BY intOrden", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new LineaRow { Id=rd.GetInt32(0), Nombre=rd.GetString(1), Descripcion=rd.GetString(2), Orden=rd.GetInt32(3) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarLinea([FromBody] LineaDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // EtapasProceso: IdEtapa, strNombre, strDescripcion, intDuracionMin, decTempMin, decTempMax, intOrden
                using var cmd = new SqlCommand("INSERT INTO produccion.EtapasProceso(strNombre,strDescripcion,intDuracionMin,decTempMin,decTempMax,intOrden) VALUES(@n,@desc,60,0,100,@ord)", conn);
                cmd.Parameters.AddWithValue("@n", dto.Nombre);
                cmd.Parameters.AddWithValue("@desc", (object?)dto.Descripcion ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ord", dto.Orden);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Turnos() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var lista = new List<TurnoRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // rrhh.Turnos: IdTurno, strNombre, tmHoraEntrada, tmHoraSalida, strTipo, strDiasSemana, bitEstado
                using var cmd = new SqlCommand("SELECT IdTurno,strNombre,tmHoraEntrada,tmHoraSalida,ISNULL(strTipo,'') FROM rrhh.Turnos WHERE bitEstado=1 ORDER BY tmHoraEntrada", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new TurnoRow { Id=rd.GetInt32(0), Nombre=rd.GetString(1), HoraInicio=rd.GetTimeSpan(2), HoraFin=rd.GetTimeSpan(3), Descripcion=rd.GetString(4) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarTurno([FromBody] TurnoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("INSERT INTO rrhh.Turnos(strNombre,tmHoraEntrada,tmHoraSalida,strTipo,strDiasSemana,bitEstado) VALUES(@n,@hi,@hf,@desc,'Lunes-Viernes',1)", conn);
                cmd.Parameters.AddWithValue("@n", dto.Nombre);
                cmd.Parameters.AddWithValue("@hi", dto.HoraInicio);
                cmd.Parameters.AddWithValue("@hf", dto.HoraFin);
                cmd.Parameters.AddWithValue("@desc", (object?)dto.Descripcion ?? "General");
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class ProdDashViewModel { public int OrdenesenProceso,TotalProductos,TotalRecetas,FinalizadasHoy; }
    public class OrdenProdRow { public int Id; public string Producto="",Estado=""; public decimal CantidadPlan; public DateOnly FechaInicio; public DateOnly? FechaFin; public string Numero => $"OP-{Id:D4}"; }
    public record OrdenProdDto(int IdReceta, int IdTurno, decimal Cantidad, DateTime FechaInicio, DateTime? FechaFin);
    public class LineaRow { public int Id,Orden; public string Nombre="",Descripcion=""; }
    public record LineaDto(string Nombre, string? Descripcion, int Orden);
    public class TurnoRow { public int Id; public string Nombre="",Descripcion=""; public TimeSpan HoraInicio,HoraFin; }
    public record TurnoDto(string Nombre, TimeSpan HoraInicio, TimeSpan HoraFin, string? Descripcion);
}
