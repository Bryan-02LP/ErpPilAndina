using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;

namespace ErpPilAndinaWeb.Controllers
{
    public class InventarioController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public InventarioController(ErpPilAndinaContext context, IConfiguration config) { _context=context; _config=config; }
        private bool Autorizado() { var m=HttpContext.Session.GetString("ModuloPrincipal")??""; return m=="Inventario"||m=="Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var vm = new InvDashViewModel();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // MateriasPrimas: IdMP, strCodigo, strNombre, strDescripcion, strUnidadMed, decStockMin, decStockMax, bitRequiereFrio, bitEstado
                // AlertasInventario: IdAlerta, IdMP, strTipoAlerta, strDescripcion, dttFecha, bitAtendida, IdUsuario
                // MovimientosInventario: IdMovimiento, IdMP, IdLote, IdAlmacen, strTipo, decCantidad, dttFecha, IdUsuario, strReferencia
                // Almacenes: IdAlmacen, strNombre, ...
                using var cmd = new SqlCommand(@"SELECT
                  (SELECT COUNT(*) FROM inventario.MateriasPrimas WHERE bitEstado=1),
                  (SELECT COUNT(*) FROM inventario.AlertasInventario WHERE bitAtendida=0),
                  (SELECT COUNT(*) FROM inventario.MovimientosInventario WHERE CAST(dttFecha AS DATE)=CAST(GETDATE() AS DATE)),
                  (SELECT COUNT(*) FROM inventario.Almacenes WHERE bitEstado=1)", conn);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { vm.TotalProductos=r.GetInt32(0); vm.AlertasStock=r.GetInt32(1); vm.MovimientosHoy=r.GetInt32(2); vm.TotalAlmacenes=r.GetInt32(3); }
            } catch { }
            return View(vm);
        }

        public IActionResult Productos(string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Buscar=buscar;
            var lista = new List<ProductoInvRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                string where = string.IsNullOrEmpty(buscar)?"":"WHERE strNombre LIKE @bus OR strCodigo LIKE @bus";
                // StockAlmacen: IdStock, IdMP, IdUbicacion, decCantActual
                using var cmd = new SqlCommand($@"SELECT mp.IdMP, mp.strCodigo, mp.strNombre, mp.strUnidadMed,
                    ISNULL((SELECT SUM(sa.decCantActual) FROM inventario.StockAlmacen sa WHERE sa.IdMP=mp.IdMP),0) AS decStock,
                    mp.decStockMin, mp.decStockMax, mp.bitEstado
                    FROM inventario.MateriasPrimas mp {where} ORDER BY mp.strNombre", conn);
                if (!string.IsNullOrEmpty(buscar)) cmd.Parameters.AddWithValue("@bus",$"%{buscar}%");
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new ProductoInvRow {
                    IdProducto=rd.GetInt32(0), Codigo=rd.GetString(1), Nombre=rd.GetString(2),
                    Unidad=rd.GetString(3), StockActual=rd.GetDecimal(4),
                    StockMinimo=rd.GetDecimal(5), StockMaximo=rd.GetDecimal(6), Estado=rd.GetBoolean(7)
                });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarProducto([FromBody] ProductoInvDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO inventario.MateriasPrimas(strCodigo,strNombre,strDescripcion,strUnidadMed,decStockMin,decStockMax,bitRequiereFrio,bitEstado)
                    VALUES(@cod,@nom,'',@um,@smin,@smax,0,1)", conn);
                cmd.Parameters.AddWithValue("@cod",dto.Codigo); cmd.Parameters.AddWithValue("@nom",dto.Nombre);
                cmd.Parameters.AddWithValue("@um",dto.Unidad); cmd.Parameters.AddWithValue("@smin",dto.StockMinimo);
                cmd.Parameters.AddWithValue("@smax",dto.StockMaximo);
                cmd.ExecuteNonQuery(); return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EliminarProducto([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE inventario.MateriasPrimas SET bitEstado=0 WHERE IdMP=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Movimientos(string? tipo, int pagina=1) {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username"); ViewBag.Tipo=tipo; ViewBag.Pagina=pagina;
            int pp=20, offset=(pagina-1)*pp;
            var lista = new List<MovimientoRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // MovimientosInventario: IdMovimiento, IdMP, IdLote, IdAlmacen, strTipo, decCantidad, dttFecha, IdUsuario, strReferencia
                string where = string.IsNullOrEmpty(tipo)?"":"WHERE mi.strTipo=@tipo";
                using var cmd = new SqlCommand($@"SELECT mi.IdMovimiento, mp.strNombre, mi.strTipo,
                    mi.decCantidad, mp.strUnidadMed, mi.dttFecha,
                    ISNULL(mi.strReferencia,''), ISNULL(a.strNombre,'')
                    FROM inventario.MovimientosInventario mi
                    JOIN inventario.MateriasPrimas mp ON mp.IdMP=mi.IdMP
                    LEFT JOIN inventario.Almacenes a ON a.IdAlmacen=mi.IdAlmacen
                    {where} ORDER BY mi.IdMovimiento DESC
                    OFFSET {offset} ROWS FETCH NEXT {pp} ROWS ONLY", conn);
                if (!string.IsNullOrEmpty(tipo)) cmd.Parameters.AddWithValue("@tipo",tipo);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new MovimientoRow {
                    Id=rd.GetInt32(0), Producto=rd.GetString(1), Tipo=rd.GetString(2),
                    Cantidad=rd.GetDecimal(3), Unidad=rd.GetString(4),
                    Fecha=DateOnly.FromDateTime(rd.GetDateTime(5)),
                    Referencia=rd.GetString(6), Almacen=rd.GetString(7)
                });
            } catch { }
            return View(lista);
        }

        [HttpPost]
        public IActionResult RegistrarMovimiento([FromBody] MovimientoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"INSERT INTO inventario.MovimientosInventario(IdMP,IdLote,IdAlmacen,strTipo,decCantidad,dttFecha,IdUsuario,strReferencia)
                    VALUES(@p,NULL,@alm,@t,@c,GETDATE(),1,@ref)", conn);
                cmd.Parameters.AddWithValue("@p", dto.IdProducto);
                cmd.Parameters.AddWithValue("@alm", (object?)dto.IdAlmacen ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@t", dto.Tipo);
                cmd.Parameters.AddWithValue("@c", dto.Cantidad);
                cmd.Parameters.AddWithValue("@ref", (object?)dto.Referencia ?? DBNull.Value);
                cmd.ExecuteNonQuery();
                // Actualizar stock en StockAlmacen
                if (dto.IdAlmacen.HasValue) {
                    string op = dto.Tipo=="Entrada" ? "+" : "-";
                    using var cmd2 = new SqlCommand($@"IF EXISTS(SELECT 1 FROM inventario.StockAlmacen WHERE IdMP=@p AND IdUbicacion=1)
                        UPDATE inventario.StockAlmacen SET decCantActual=decCantActual{op}@c, dttUltimaActualiz=GETDATE() WHERE IdMP=@p AND IdUbicacion=1
                        ELSE INSERT INTO inventario.StockAlmacen(IdMP,IdUbicacion,decCantActual,dttUltimaActualiz) VALUES(@p,1,@c,GETDATE())", conn);
                    cmd2.Parameters.AddWithValue("@p", dto.IdProducto);
                    cmd2.Parameters.AddWithValue("@c", dto.Cantidad);
                    cmd2.ExecuteNonQuery();
                }
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        public IActionResult Alertas() {
            if (!Autorizado()) return RedirectToAction("Login","Seguridad");
            ViewBag.Username=HttpContext.Session.GetString("Username");
            var lista = new List<AlertaInvRow>();
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // AlertasInventario: IdAlerta, IdMP, strTipoAlerta, strDescripcion, dttFecha, bitAtendida, IdUsuario
                using var cmd = new SqlCommand(@"SELECT mp.strNombre, mp.strCodigo,
                    ISNULL((SELECT SUM(sa.decCantActual) FROM inventario.StockAlmacen sa WHERE sa.IdMP=mp.IdMP),0),
                    mp.decStockMin, ai.strTipoAlerta, ai.dttFecha, ai.bitAtendida
                    FROM inventario.AlertasInventario ai
                    JOIN inventario.MateriasPrimas mp ON mp.IdMP=ai.IdMP
                    ORDER BY ai.bitAtendida, ai.dttFecha DESC", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) lista.Add(new AlertaInvRow {
                    Producto=rd.GetString(0), Codigo=rd.GetString(1),
                    StockActual=rd.GetDecimal(2), StockMinimo=rd.GetDecimal(3),
                    Tipo=rd.GetString(4), Fecha=rd.GetDateTime(5), Atendida=rd.GetBoolean(6)
                });
            } catch { }
            return View(lista);
        }
    }

    public class InvDashViewModel { public int TotalProductos,AlertasStock,MovimientosHoy,TotalAlmacenes; }
    public class ProductoInvRow { public int IdProducto; public string Codigo="",Nombre="",Unidad=""; public decimal StockActual,StockMinimo,StockMaximo; public bool Estado; }
    public record ProductoInvDto(string Codigo, string Nombre, string Unidad, decimal StockActual, decimal StockMinimo, decimal StockMaximo);
    public class MovimientoRow { public int Id; public string Producto="",Tipo="",Unidad="",Referencia="",Almacen=""; public decimal Cantidad; public DateOnly Fecha; }
    public record MovimientoDto(int IdProducto, string Tipo, decimal Cantidad, string Unidad, string? Referencia, int? IdAlmacen);
    public class AlertaInvRow { public string Producto="",Codigo="",Tipo=""; public decimal StockActual,StockMinimo; public DateTime Fecha; public bool Atendida; }
}
