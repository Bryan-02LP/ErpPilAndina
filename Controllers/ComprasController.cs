using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class ComprasController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public ComprasController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Compras"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new ComprasDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // OrdenesCompra: IdOC, IdProveedor, dttFechaEmision, dtFechaEntrega, strEstado, strObservaciones, IdUsuario
                // Proveedores: IdProveedor, strRazonSocial, strNIT, strRepresentante, strTelefono, strEmail, strDireccion, strTipo, bitEstado
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM compras.OrdenesCompra WHERE strEstado='Pendiente'),
                  (SELECT COUNT(*) FROM compras.Proveedores WHERE bitEstado=1),
                  (SELECT COUNT(*) FROM compras.RecepcionesMercancia WHERE CAST(dttFecha AS DATE)=CAST(GETDATE() AS DATE)),
                  0", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.OrdenesPendientes=r.GetInt32(0); vm.ProveedoresActivos=r.GetInt32(1); vm.RecepcionesHoy=r.GetInt32(2); vm.MontoTotal=r.GetDecimal(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult Ordenes(string? estado) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Estado=estado;
            var lista = new List<OrdenCompraRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(estado)?"":"WHERE oc.strEstado=@est";
                using var cmd = new SqlCommand($@"SELECT oc.IdOC,
                    'OC-'+RIGHT('000'+CAST(oc.IdOC AS VARCHAR),4) AS strNumero,
                    p.strRazonSocial, oc.dttFechaEmision, oc.strEstado
                    FROM compras.OrdenesCompra oc
                    JOIN compras.Proveedores p ON p.IdProveedor=oc.IdProveedor
                    {where} ORDER BY oc.IdOC DESC", conn);
                if (!string.IsNullOrEmpty(estado)) cmd.Parameters.AddWithValue("@est",estado);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new OrdenCompraRow {
                    Id=rd.GetInt32(0), Numero=rd.GetString(1),
                    Proveedor=rd.GetString(2), Fecha=rd.GetDateTime(3),
                    Total=0, Estado=rd.GetString(4)
                });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult CrearOrden([FromBody] OrdenCompraDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                int idUser = int.Parse(HttpContext.Session.GetString("UserId") ?? "1");
                using var cmd = new SqlCommand(@"INSERT INTO compras.OrdenesCompra(IdProveedor,dttFechaEmision,dtFechaEntrega,strEstado,strObservaciones,IdUsuario)
                    VALUES(@prov,GETDATE(),DATEADD(DAY,15,GETDATE()),'Pendiente',@obs,@usr); SELECT SCOPE_IDENTITY();", conn);
                cmd.Parameters.AddWithValue("@prov", dto.IdProveedor);
                cmd.Parameters.AddWithValue("@obs", (object?)dto.Observaciones ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@usr", idUser);
                int id = Convert.ToInt32(cmd.ExecuteScalar());
                return Json(new { ok=true, id, numero=$"OC-{id:D4}" });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoOrden([FromBody] EstadoOrdenDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE compras.OrdenesCompra SET strEstado=@est WHERE IdOC=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado); cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Proveedores(string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Buscar=buscar;
            var lista = new List<ProveedorRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(buscar)?"":"WHERE strRazonSocial LIKE @bus OR strNIT LIKE @bus";
                using var cmd = new SqlCommand($"SELECT IdProveedor,strRazonSocial,ISNULL(strNIT,''),ISNULL(strTelefono,''),ISNULL(strEmail,''),bitEstado FROM compras.Proveedores {where} ORDER BY strRazonSocial", conn);
                if (!string.IsNullOrEmpty(buscar)) cmd.Parameters.AddWithValue("@bus",$"%{buscar}%");
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new ProveedorRow { Id=rd.GetInt32(0), Nombre=rd.GetString(1), NIT=rd.GetString(2), Telefono=rd.GetString(3), Email=rd.GetString(4), Estado=rd.GetBoolean(5) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarProveedor([FromBody] ProveedorDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Proveedores: strRazonSocial, strNIT, strRepresentante, strTelefono, strEmail, strDireccion, strTipo, bitEstado, dttFechaRegistro
                using var cmd = new SqlCommand(@"INSERT INTO compras.Proveedores(strRazonSocial,strNIT,strRepresentante,strTelefono,strEmail,strDireccion,strTipo,bitEstado,dttFechaRegistro)
                    VALUES(@n,@nit,'',@tel,@em,@dir,'Nacional',1,GETDATE())", conn);
                cmd.Parameters.AddWithValue("@n", dto.Nombre);
                cmd.Parameters.AddWithValue("@nit", (object?)dto.NIT ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@tel", (object?)dto.Telefono ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@em", (object?)dto.Email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@dir", (object?)dto.Direccion ?? DBNull.Value);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EliminarProveedor([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE compras.Proveedores SET bitEstado=0 WHERE IdProveedor=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Recepciones() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var lista = new List<RecepcionRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // RecepcionesMercancia: IdRecepcion, IdOC, IdAlmacen, dttFecha, IdResponsable, strObservaciones
                using var cmd = new SqlCommand(@"SELECT rm.IdRecepcion,
                    'OC-'+RIGHT('000'+CAST(oc.IdOC AS VARCHAR),4),
                    p.strRazonSocial, rm.dttFecha, ISNULL(rm.strObservaciones,'')
                    FROM compras.RecepcionesMercancia rm
                    JOIN compras.OrdenesCompra oc ON oc.IdOC=rm.IdOC
                    JOIN compras.Proveedores p ON p.IdProveedor=oc.IdProveedor
                    ORDER BY rm.IdRecepcion DESC", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new RecepcionRow { Id=rd.GetInt32(0), NumOC=rd.GetString(1), Proveedor=rd.GetString(2), Fecha=DateOnly.FromDateTime(rd.GetDateTime(3)), Estado="Recibido", Observaciones=rd.GetString(4) });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult RegistrarRecepcion([FromBody] RecepcionDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                int idUser = int.Parse(HttpContext.Session.GetString("UserId") ?? "1");
                using var cmd = new SqlCommand(@"INSERT INTO compras.RecepcionesMercancia(IdOC,IdAlmacen,dttFecha,IdResponsable,strObservaciones)
                    VALUES(@oc,1,GETDATE(),@usr,@obs);
                    UPDATE compras.OrdenesCompra SET strEstado='Recibido' WHERE IdOC=@oc", conn);
                cmd.Parameters.AddWithValue("@oc", dto.IdOc);
                cmd.Parameters.AddWithValue("@usr", idUser);
                cmd.Parameters.AddWithValue("@obs", (object?)dto.Observaciones ?? DBNull.Value);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    public class ComprasDashViewModel { public int OrdenesPendientes,ProveedoresActivos,RecepcionesHoy; public decimal MontoTotal; }
    public class OrdenCompraRow { public int Id; public string Numero="",Proveedor="",Estado=""; public DateTime Fecha; public decimal Total; }
    public record OrdenCompraDto(int IdProveedor, decimal Total, string? Observaciones);
    public class ProveedorRow { public int Id; public string Nombre="",NIT="",Telefono="",Email=""; public bool Estado; }
    public record ProveedorDto(string Nombre, string? NIT, string? Telefono, string? Email, string? Direccion);
    public class RecepcionRow { public int Id; public string NumOC="",Proveedor="",Estado="",Observaciones=""; public DateOnly Fecha; }
    public record RecepcionDto(int IdOc, string? Observaciones);
}
