using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class ContabilidadController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public ContabilidadController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Contabilidad"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new ContDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // AsientosContables: IdAsiento, dttFecha, strNumero, strDescripcion, strEstado, IdUsuario
                // CuentasPorPagar: IdCxP, IdOC, IdProveedor, decMonto, dtFechaVenc, strEstado
                // CuentasPorCobrar: IdCxC, IdFactura, IdCliente, decMonto, dtFechaVenc, strEstado
                // PlanCuentas: IdCuenta, strCodigo, strNombre, strTipo, IdCuentaPadre, intNivel, bitEstado
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM contabilidad.AsientosContables WHERE MONTH(dttFecha)=MONTH(GETDATE()) AND YEAR(dttFecha)=YEAR(GETDATE())),
                  (SELECT ISNULL(SUM(decMonto),0) FROM contabilidad.CuentasPorPagar WHERE strEstado='Pendiente'),
                  (SELECT ISNULL(SUM(decMonto),0) FROM contabilidad.CuentasPorCobrar WHERE strEstado='Pendiente'),
                  (SELECT COUNT(*) FROM contabilidad.PlanCuentas WHERE bitEstado=1)", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.AsientosMes=r.GetInt32(0); vm.TotalPorPagar=r.GetDecimal(1); vm.TotalPorCobrar=r.GetDecimal(2); vm.TotalCuentas=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult Asientos(string? mes) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            ViewBag.Mes = mes ?? DateTime.Now.ToString("yyyy-MM");
            var lista = new List<AsientoRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // AsientosContables: IdAsiento, dttFecha, strNumero, strDescripcion, strEstado, IdUsuario
                // DetalleAsientos: IdDetAsiento, IdAsiento, IdCuenta, strDescripcion, decDebe, decHaber
                using var cmd = new SqlCommand(@"SELECT ac.IdAsiento, ac.strNumero, ac.dttFecha, ac.strDescripcion,
                    ISNULL((SELECT SUM(da.decDebe) FROM contabilidad.DetalleAsientos da WHERE da.IdAsiento=ac.IdAsiento),0),
                    ISNULL((SELECT SUM(da.decHaber) FROM contabilidad.DetalleAsientos da WHERE da.IdAsiento=ac.IdAsiento),0),
                    ac.strEstado
                    FROM contabilidad.AsientosContables ac
                    WHERE FORMAT(ac.dttFecha,'yyyy-MM')=@mes ORDER BY ac.IdAsiento DESC", conn);
                cmd.Parameters.AddWithValue("@mes", ViewBag.Mes);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new AsientoRow { Id=rd.GetInt32(0), Numero=rd.GetString(1), Fecha=DateOnly.FromDateTime(rd.GetDateTime(2)), Descripcion=rd.GetString(3), TotalDebe=rd.GetDecimal(4), TotalHaber=rd.GetDecimal(5), Estado=rd.GetString(6) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearAsiento([FromBody] AsientoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                int idUser = int.Parse(HttpContext.Session.GetString("UserId") ?? "1");
                string num = $"AC-{DateTime.Now:yyyyMMdd}-{new Random().Next(1000,9999)}";
                using var cmd = new SqlCommand(@"INSERT INTO contabilidad.AsientosContables(dttFecha,strNumero,strDescripcion,strEstado,IdUsuario)
                    VALUES(GETDATE(),@num,@desc,'Borrador',@usr); SELECT SCOPE_IDENTITY();", conn);
                cmd.Parameters.AddWithValue("@num", num);
                cmd.Parameters.AddWithValue("@desc", dto.Descripcion);
                cmd.Parameters.AddWithValue("@usr", idUser);
                int id = Convert.ToInt32(cmd.ExecuteScalar());
                return Json(new { ok=true, id, numero=num });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult AprobarAsiento([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE contabilidad.AsientosContables SET strEstado='Aprobado' WHERE IdAsiento=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult AnularAsiento([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE contabilidad.AsientosContables SET strEstado='Anulado' WHERE IdAsiento=@id AND strEstado='Borrador'", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id);
                int rows = cmd.ExecuteNonQuery();
                return Json(new { ok=rows>0, msg=rows==0?"Solo se pueden anular asientos en Borrador":null });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult CuentasPagar(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<CuentaPagarRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // CuentasPorPagar: IdCxP, IdOC, IdProveedor, decMonto, dtFechaVenc, strEstado
                string where = string.IsNullOrEmpty(estado)?"":"WHERE cpp.strEstado=@est";
                using var cmd = new SqlCommand($@"SELECT cpp.IdCxP,
                    'OC-'+RIGHT('000'+CAST(ISNULL(cpp.IdOC,0) AS VARCHAR),4) AS strDesc,
                    ISNULL(p.strRazonSocial,'') AS strProveedor,
                    cpp.decMonto, cpp.dtFechaVenc, cpp.strEstado
                    FROM contabilidad.CuentasPorPagar cpp
                    LEFT JOIN compras.Proveedores p ON p.IdProveedor=cpp.IdProveedor
                    {where} ORDER BY cpp.dtFechaVenc", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new CuentaPagarRow { Id=rd.GetInt32(0), Descripcion=rd.GetString(1), Proveedor=rd.GetString(2), Monto=rd.GetDecimal(3), FechaVenc=DateOnly.FromDateTime(rd.GetDateTime(4)), Estado=rd.GetString(5) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarCuentaPagar([FromBody] CuentaPagarDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO contabilidad.CuentasPorPagar(IdOC,IdProveedor,decMonto,dtFechaVenc,strEstado)
                    VALUES(NULL,@prov,@monto,@fv,'Pendiente')", conn);
                cmd.Parameters.AddWithValue("@prov", (object?)dto.IdProveedor ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@monto", dto.Monto);
                cmd.Parameters.AddWithValue("@fv", dto.FechaVenc);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult PagarCuenta([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE contabilidad.CuentasPorPagar SET strEstado='Pagado' WHERE IdCxP=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult CuentasCobrar(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<CuentaCobrarRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // CuentasPorCobrar: IdCxC, IdFactura, IdCliente, decMonto, dtFechaVenc, strEstado
                string where = string.IsNullOrEmpty(estado)?"":"WHERE cpc.strEstado=@est";
                using var cmd = new SqlCommand($@"SELECT cpc.IdCxC,
                    'FAC-'+RIGHT('000'+CAST(ISNULL(cpc.IdFactura,0) AS VARCHAR),4) AS strDesc,
                    ISNULL(c.strRazonSocial,'') AS strCliente,
                    cpc.decMonto, cpc.dtFechaVenc, cpc.strEstado
                    FROM contabilidad.CuentasPorCobrar cpc
                    LEFT JOIN ventas.Clientes c ON c.IdCliente=cpc.IdCliente
                    {where} ORDER BY cpc.dtFechaVenc", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new CuentaCobrarRow { Id=rd.GetInt32(0), Descripcion=rd.GetString(1), Cliente=rd.GetString(2), Monto=rd.GetDecimal(3), FechaVenc=DateOnly.FromDateTime(rd.GetDateTime(4)), Estado=rd.GetString(5) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarCuentaCobrar([FromBody] CuentaCobrarDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO contabilidad.CuentasPorCobrar(IdFactura,IdCliente,decMonto,dtFechaVenc,strEstado)
                    VALUES(NULL,@cli,@monto,@fv,'Pendiente')", conn);
                cmd.Parameters.AddWithValue("@cli", (object?)dto.IdCliente ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@monto", dto.Monto);
                cmd.Parameters.AddWithValue("@fv", dto.FechaVenc);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CobrarCuenta([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE contabilidad.CuentasPorCobrar SET strEstado='Cobrado' WHERE IdCxC=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class ContDashViewModel { public int AsientosMes,TotalCuentas; public decimal TotalPorPagar,TotalPorCobrar; }
    public class AsientoRow { public int Id; public string Numero="",Descripcion="",Estado=""; public DateOnly Fecha; public decimal TotalDebe,TotalHaber; }
    public record AsientoDto(string Descripcion, decimal TotalDebe, decimal TotalHaber);
    public class CuentaPagarRow { public int Id; public string Descripcion="",Proveedor="",Estado=""; public decimal Monto; public DateOnly FechaVenc; }
    public record CuentaPagarDto(string Descripcion, int? IdProveedor, decimal Monto, DateTime FechaVenc);
    public class CuentaCobrarRow { public int Id; public string Descripcion="",Cliente="",Estado=""; public decimal Monto; public DateOnly FechaVenc; }
    public record CuentaCobrarDto(string Descripcion, int? IdCliente, decimal Monto, DateTime FechaVenc);
}
