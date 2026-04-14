using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class TrazabilidadController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public TrazabilidadController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Trazabilidad"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new TrazDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // LotesProduccion: IdLoteProd, IdOrden, strCodigoLote, dtFechaProd, dtFechaVenc, decCantTotal, strEstado
                // Despachos: IdDespacho, IdPedido, IdVehiculo, IdRuta, IdConductor, dttFechaSalida, dttFechaLlegada, strEstado
                // VehiculosDistribucion: IdVehiculo, strPlaca, strMarca, strModelo, decCapacidadKg, strTipo, bitEstado
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM trazabilidad.LotesProduccion WHERE strEstado='Activo'),
                  (SELECT COUNT(*) FROM trazabilidad.Despachos WHERE CAST(dttFechaSalida AS DATE)=CAST(GETDATE() AS DATE)),
                  (SELECT COUNT(*) FROM trazabilidad.RetirosProducto WHERE strEstado='Activo'),
                  (SELECT COUNT(*) FROM trazabilidad.VehiculosDistribucion WHERE bitEstado=1)", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.LotesActivos=r.GetInt32(0); vm.DespachosHoy=r.GetInt32(1); vm.RetirosActivos=r.GetInt32(2); vm.VehiculosDisponibles=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult Lotes(string? estado, string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado; ViewBag.Buscar=buscar;
            var lista = new List<LoteRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                var conds = new List<string>();
                if (!string.IsNullOrEmpty(estado)) conds.Add("lp.strEstado=@est");
                if (!string.IsNullOrEmpty(buscar)) conds.Add("(lp.strCodigoLote LIKE @bus OR pr.strNombre LIKE @bus)");
                string where = conds.Count>0 ? "WHERE "+string.Join(" AND ",conds) : "";
                // LotesProduccion: IdLoteProd, IdOrden, strCodigoLote, dtFechaProd, dtFechaVenc, decCantTotal, strEstado
                using var cmd = new SqlCommand($@"SELECT lp.IdLoteProd, lp.strCodigoLote,
                    ISNULL(pr.strNombre,'Orden #'+CAST(lp.IdOrden AS VARCHAR)) AS strProducto,
                    lp.dtFechaProd, lp.dtFechaVenc, lp.decCantTotal, lp.strEstado
                    FROM trazabilidad.LotesProduccion lp
                    LEFT JOIN produccion.OrdenesProduccion op ON op.IdOrden=lp.IdOrden
                    LEFT JOIN produccion.RecetasBom rb ON rb.IdReceta=op.IdReceta
                    LEFT JOIN produccion.Productos pr ON pr.IdProducto=rb.IdProducto
                    {where} ORDER BY lp.dtFechaProd DESC", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                if (!string.IsNullOrEmpty(buscar)) cmd.Parameters.AddWithValue("@bus",$"%{buscar}%");
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new LoteRow { Id=rd.GetInt32(0), Codigo=rd.GetString(1), Producto=rd.GetString(2), FechaProduccion=rd.GetDateTime(3), FechaVenc=DateOnly.FromDateTime(rd.GetDateTime(4)), Cantidad=rd.GetDecimal(5), Estado=rd.GetString(6) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult RegistrarLote([FromBody] LoteDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string cod = $"LOT-{DateTime.Now:yyyyMMdd}-{new Random().Next(1000,9999)}";
                // LotesProduccion: IdLoteProd, IdOrden, strCodigoLote, dtFechaProd, dtFechaVenc, decCantTotal, strEstado
                using var cmd = new SqlCommand(@"INSERT INTO trazabilidad.LotesProduccion(IdOrden,strCodigoLote,dtFechaProd,dtFechaVenc,decCantTotal,strEstado)
                    VALUES(@ord,@cod,GETDATE(),@fv,@cant,'Activo')", conn);
                cmd.Parameters.AddWithValue("@ord", dto.IdOrden > 0 ? dto.IdOrden : 1);
                cmd.Parameters.AddWithValue("@cod", cod);
                cmd.Parameters.AddWithValue("@fv", dto.FechaVencimiento);
                cmd.Parameters.AddWithValue("@cant", dto.Cantidad);
                cmd.ExecuteNonQuery(); return Json(new { ok=true, codigo=cod });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoLote([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE trazabilidad.LotesProduccion SET strEstado=@est WHERE IdLoteProd=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Rastreo(string? codigo) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Codigo=codigo;
            var vm = new RastreoViewModel();
            if (!string.IsNullOrEmpty(codigo)) {
                try {
                    using var conn = new SqlConnection(ConnStr); conn.Open();
                    using var cmd = new SqlCommand(@"SELECT lp.strCodigoLote,
                        ISNULL(pr.strNombre,'Producto PIL'), lp.dtFechaProd,
                        lp.dtFechaVenc, lp.decCantTotal, lp.strEstado,
                        (SELECT COUNT(*) FROM trazabilidad.DetalleDespacho dd WHERE dd.IdLoteProd=lp.IdLoteProd) AS intDespachos
                        FROM trazabilidad.LotesProduccion lp
                        LEFT JOIN produccion.OrdenesProduccion op ON op.IdOrden=lp.IdOrden
                        LEFT JOIN produccion.RecetasBom rb ON rb.IdReceta=op.IdReceta
                        LEFT JOIN produccion.Productos pr ON pr.IdProducto=rb.IdProducto
                        WHERE lp.strCodigoLote=@cod", conn);
                    cmd.Parameters.AddWithValue("@cod", codigo);
                    using var rd = cmd.ExecuteReader();
                    if (rd.Read()) {
                        vm.Encontrado=true; vm.CodigoLote=rd.GetString(0); vm.Producto=rd.GetString(1);
                        vm.FechaProduccion=rd.GetDateTime(2); vm.FechaVenc=DateOnly.FromDateTime(rd.GetDateTime(3));
                        vm.Cantidad=rd.GetDecimal(4); vm.Estado=rd.GetString(5); vm.TotalDespachos=rd.GetInt32(6);
                    }
                } catch { }
            }
            return View(vm);
        }

        public IActionResult Despachos(int pagina=1) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Pagina=pagina;
            int pp=20, offset=(pagina-1)*pp;
            var lista = new List<DespachoRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Despachos: IdDespacho, IdPedido, IdVehiculo, IdRuta, IdConductor, dttFechaSalida, dttFechaLlegada, strEstado
                using var cmd = new SqlCommand($@"SELECT d.IdDespacho,
                    'DSP-'+RIGHT('000'+CAST(d.IdDespacho AS VARCHAR),4),
                    ISNULL(c.strRazonSocial,'') AS strCliente,
                    ISNULL(v.strPlaca,'') AS strVehiculo,
                    d.dttFechaSalida, d.strEstado,
                    ISNULL(r.strDestino,'') AS strDestinatario
                    FROM trazabilidad.Despachos d
                    LEFT JOIN ventas.PedidosVenta pv ON pv.IdPedido=d.IdPedido
                    LEFT JOIN ventas.Clientes c ON c.IdCliente=pv.IdCliente
                    LEFT JOIN trazabilidad.VehiculosDistribucion v ON v.IdVehiculo=d.IdVehiculo
                    LEFT JOIN trazabilidad.RutasDistribucion r ON r.IdRuta=d.IdRuta
                    ORDER BY d.IdDespacho DESC
                    OFFSET {offset} ROWS FETCH NEXT {pp} ROWS ONLY", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new DespachoRow { Id=rd.GetInt32(0), Numero=rd.GetString(1), Cliente=rd.GetString(2), Vehiculo=rd.GetString(3), Fecha=DateOnly.FromDateTime(rd.GetDateTime(4)), Estado=rd.GetString(5), Destinatario=rd.GetString(6) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearDespacho([FromBody] DespachoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Despachos: IdPedido, IdVehiculo, IdRuta, IdConductor, dttFechaSalida, dttFechaLlegada, strEstado
                using var cmd = new SqlCommand(@"INSERT INTO trazabilidad.Despachos(IdPedido,IdVehiculo,IdRuta,IdConductor,dttFechaSalida,dttFechaLlegada,strEstado)
                    VALUES(@ped,@veh,NULL,NULL,GETDATE(),NULL,'Preparado'); SELECT SCOPE_IDENTITY();", conn);
                cmd.Parameters.AddWithValue("@ped", (object?)dto.IdPedido ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@veh", (object?)dto.IdVehiculo ?? DBNull.Value);
                int id = Convert.ToInt32(cmd.ExecuteScalar());
                return Json(new { ok=true, id, numero=$"DSP-{id:D4}" });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult DespacharEnvio([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string extra = dto.Estado=="Entregado" ? ",dttFechaLlegada=GETDATE()" : "";
                using var cmd = new SqlCommand($"UPDATE trazabilidad.Despachos SET strEstado=@est{extra} WHERE IdDespacho=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class TrazDashViewModel { public int LotesActivos,DespachosHoy,RetirosActivos,VehiculosDisponibles; }
    public class LoteRow { public int Id; public string Codigo="",Producto="",Estado=""; public DateTime FechaProduccion; public DateOnly FechaVenc; public decimal Cantidad; }
    public record LoteDto(int IdOrden, DateTime FechaVencimiento, decimal Cantidad);
    public class RastreoViewModel { public bool Encontrado; public string CodigoLote="",Producto="",Estado=""; public DateTime FechaProduccion; public DateOnly FechaVenc; public decimal Cantidad; public int TotalDespachos; }
    public class DespachoRow { public int Id; public string Numero="",Cliente="",Vehiculo="",Estado="",Destinatario=""; public DateOnly Fecha; }
    public record DespachoDto(int? IdPedido, int? IdVehiculo, string? Destinatario);
}
