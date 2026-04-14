using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class VentasController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public VentasController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Ventas"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new VentasDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // PedidosVenta: IdPedido, IdCliente, dttFechaPedido, dtFechaEntrega, strEstado, strObservaciones, IdVendedor
                // Clientes: IdCliente, IdTipoCliente, strRazonSocial, strNIT, strRepresentante, strTelefono, strEmail, strDireccion, strTipo, bitEstado, dttFechaReg
                // FacturasVenta: IdFactura, IdPedido, strNumFactura, dttFecha, decMontoTotal, strEstado, strTipoPago, IdUsuario
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM ventas.PedidosVenta WHERE strEstado='Pendiente'),
                  (SELECT COUNT(*) FROM ventas.Clientes WHERE bitEstado=1),
                  (SELECT ISNULL(SUM(decMontoTotal),0) FROM ventas.FacturasVenta WHERE MONTH(dttFecha)=MONTH(GETDATE()) AND YEAR(dttFecha)=YEAR(GETDATE())),
                  (SELECT COUNT(*) FROM ventas.FacturasVenta WHERE CAST(dttFecha AS DATE)=CAST(GETDATE() AS DATE))", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.PedidosPendientes=r.GetInt32(0); vm.ClientesActivos=r.GetInt32(1); vm.VentasMes=r.GetDecimal(2); vm.FacturasHoy=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult Pedidos(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<PedidoRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(estado)?"":"WHERE pv.strEstado=@est";
                using var cmd = new SqlCommand($@"SELECT pv.IdPedido,
                    'PED-'+RIGHT('000'+CAST(pv.IdPedido AS VARCHAR),4),
                    c.strRazonSocial, pv.dttFechaPedido, pv.strEstado
                    FROM ventas.PedidosVenta pv
                    JOIN ventas.Clientes c ON c.IdCliente=pv.IdCliente
                    {where} ORDER BY pv.IdPedido DESC", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new PedidoRow { Id=rd.GetInt32(0), Numero=rd.GetString(1), Cliente=rd.GetString(2), Fecha=rd.GetDateTime(3), Total=0, Estado=rd.GetString(4) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearPedido([FromBody] PedidoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                int idUser = int.Parse(HttpContext.Session.GetString("UserId") ?? "1");
                using var cmd = new SqlCommand(@"INSERT INTO ventas.PedidosVenta(IdCliente,dttFechaPedido,dtFechaEntrega,strEstado,strObservaciones,IdVendedor)
                    VALUES(@cli,GETDATE(),DATEADD(DAY,7,GETDATE()),'Pendiente','',@usr); SELECT SCOPE_IDENTITY();", conn);
                cmd.Parameters.AddWithValue("@cli", dto.IdCliente);
                cmd.Parameters.AddWithValue("@usr", idUser);
                int id = Convert.ToInt32(cmd.ExecuteScalar());
                return Json(new { ok=true, id, numero=$"PED-{id:D4}" });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoPedido([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE ventas.PedidosVenta SET strEstado=@est WHERE IdPedido=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Clientes(string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Buscar=buscar;
            var lista = new List<ClienteRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(buscar)?"":"WHERE strRazonSocial LIKE @bus OR strNIT LIKE @bus";
                using var cmd = new SqlCommand($"SELECT IdCliente,strRazonSocial,ISNULL(strNIT,''),ISNULL(strTelefono,''),ISNULL(strEmail,''),bitEstado FROM ventas.Clientes {where} ORDER BY strRazonSocial", conn);
                if (!string.IsNullOrEmpty(buscar)) cmd.Parameters.AddWithValue("@bus",$"%{buscar}%");
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new ClienteRow { Id=rd.GetInt32(0), Nombre=rd.GetString(1), NIT=rd.GetString(2), Telefono=rd.GetString(3), Email=rd.GetString(4), Estado=rd.GetBoolean(5) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarCliente([FromBody] ClienteDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Clientes: IdTipoCliente, strRazonSocial, strNIT, strRepresentante, strTelefono, strEmail, strDireccion, strTipo, bitEstado, dttFechaReg
                using var cmd = new SqlCommand(@"INSERT INTO ventas.Clientes(IdTipoCliente,strRazonSocial,strNIT,strRepresentante,strTelefono,strEmail,strDireccion,strTipo,bitEstado,dttFechaReg)
                    VALUES(1,@n,@nit,'',@tel,@em,@dir,'Mayorista',1,GETDATE())", conn);
                cmd.Parameters.AddWithValue("@n", dto.Nombre);
                cmd.Parameters.AddWithValue("@nit", (object?)dto.NIT ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@tel", (object?)dto.Telefono ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@em", (object?)dto.Email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@dir", (object?)dto.Direccion ?? DBNull.Value);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EliminarCliente([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE ventas.Clientes SET bitEstado=0 WHERE IdCliente=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Facturas(string? mes) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            ViewBag.Mes = mes ?? DateTime.Now.ToString("yyyy-MM");
            var lista = new List<FacturaRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"SELECT fv.IdFactura, fv.strNumFactura, c.strRazonSocial,
                    fv.dttFecha, fv.decMontoTotal, fv.strEstado
                    FROM ventas.FacturasVenta fv
                    JOIN ventas.PedidosVenta pv ON pv.IdPedido=fv.IdPedido
                    JOIN ventas.Clientes c ON c.IdCliente=pv.IdCliente
                    WHERE FORMAT(fv.dttFecha,'yyyy-MM')=@mes ORDER BY fv.IdFactura DESC", conn);
                cmd.Parameters.AddWithValue("@mes", ViewBag.Mes);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new FacturaRow { Id=rd.GetInt32(0), Numero=rd.GetString(1), Cliente=rd.GetString(2), Fecha=DateOnly.FromDateTime(rd.GetDateTime(3)), Total=rd.GetDecimal(4), Estado=rd.GetString(5) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult EmitirFactura([FromBody] FacturaDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                int idUser = int.Parse(HttpContext.Session.GetString("UserId") ?? "1");
                string num = $"FAC-{DateTime.Now:yyyyMMdd}-{new Random().Next(1000,9999)}";
                using var cmd = new SqlCommand(@"INSERT INTO ventas.FacturasVenta(IdPedido,strNumFactura,dttFecha,decMontoTotal,strEstado,strTipoPago,IdUsuario)
                    VALUES(@ped,@num,GETDATE(),@tot,'Emitida','Contado',@usr)", conn);
                cmd.Parameters.AddWithValue("@ped", dto.IdPedido > 0 ? dto.IdPedido : 1);
                cmd.Parameters.AddWithValue("@num", num);
                cmd.Parameters.AddWithValue("@tot", dto.Total);
                cmd.Parameters.AddWithValue("@usr", idUser);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true, numero=num });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class VentasDashViewModel { public int PedidosPendientes,ClientesActivos,FacturasHoy; public decimal VentasMes; }
    public class PedidoRow { public int Id; public string Numero="",Cliente="",Estado=""; public DateTime Fecha; public decimal Total; }
    public record PedidoDto(int IdCliente, decimal Total);
    public class ClienteRow { public int Id; public string Nombre="",NIT="",Telefono="",Email=""; public bool Estado; }
    public record ClienteDto(string Nombre, string? NIT, string? Telefono, string? Email, string? Direccion);
    public class FacturaRow { public int Id; public string Numero="",Cliente="",Estado=""; public DateOnly Fecha; public decimal Total; }
    public record FacturaDto(int IdCliente, int IdPedido, decimal Total);
}
