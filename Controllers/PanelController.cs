using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Controllers
{
    public class PanelController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;

        public PanelController(ErpPilAndinaContext context, IConfiguration config)
        {
            _context = context;
            _config  = config;
        }

        public IActionResult Actividad(string? filtroUsuario, string? filtroAccion,
                                        string? filtroFecha, int pagina = 1)
        {
            if (HttpContext.Session.GetString("UsuarioLogueado") != "true")
                return RedirectToAction("Login", "Seguridad");
            if (HttpContext.Session.GetString("ModuloPrincipal") != "Admin")
                return RedirectToAction("Index", "Home");

            var vm = new PanelActividadViewModel();
            string connStr = _config.GetConnectionString("DefaultConnection")!;

            using var conn = new SqlConnection(connStr);
            conn.Open();

            // ── Estadísticas ───────────────────────────────────
            using (var cmd = new SqlCommand(@"
                SELECT
                    (SELECT COUNT(*) FROM seguridad.LogAccesos WHERE dtFecha=CAST(GETDATE() AS DATE)),
                    (SELECT COUNT(*) FROM seguridad.LogAccesos WHERE dtFecha=CAST(GETDATE() AS DATE) AND strAccion='LOGIN_EXITOSO'),
                    (SELECT COUNT(*) FROM seguridad.LogAccesos WHERE dtFecha=CAST(GETDATE() AS DATE) AND strAccion='LOGIN_FALLIDO'),
                    (SELECT COUNT(*) FROM seguridad.AlertasSeguridad WHERE bitAtendida=0),
                    (SELECT COUNT(DISTINCT IdUsuario) FROM seguridad.LogAccesos
                     WHERE dtFecha>=CAST(DATEADD(DAY,-1,GETDATE()) AS DATE) AND strAccion='LOGIN_EXITOSO')", conn))
            {
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    vm.AccesosHoy          = r.GetInt32(0);
                    vm.LoginsExitososHoy   = r.GetInt32(1);
                    vm.IntentosFallidosHoy = r.GetInt32(2);
                    vm.AlertasPendientes   = r.GetInt32(3);
                    vm.UsuariosActivosHoy  = r.GetInt32(4);
                }
            }

            // ── Accesos recientes ──────────────────────────────
            int porPagina = 15;
            int offset    = (pagina - 1) * porPagina;

            string where = "WHERE 1=1";
            if (!string.IsNullOrEmpty(filtroUsuario)) where += " AND strUsername=@usr";
            if (!string.IsNullOrEmpty(filtroAccion))  where += " AND strAccion=@acc";
            if (!string.IsNullOrEmpty(filtroFecha))   where += " AND dtFecha=@fec";

            string sql = $@"
                SELECT IdLog, strUsername, strNombreCompleto, strRol,
                       dtFecha, tmHora, strIpOrigen, strAccion, strModulo,
                       strResultado, strDispositivo, strNavegador, strColorEstado
                FROM seguridad.VPanelActividad
                {where}
                ORDER BY dtFecha DESC, tmHora DESC
                OFFSET {offset} ROWS FETCH NEXT {porPagina} ROWS ONLY";

            using (var cmd = new SqlCommand(sql, conn))
            {
                if (!string.IsNullOrEmpty(filtroUsuario)) cmd.Parameters.AddWithValue("@usr", filtroUsuario);
                if (!string.IsNullOrEmpty(filtroAccion))  cmd.Parameters.AddWithValue("@acc", filtroAccion);
                if (!string.IsNullOrEmpty(filtroFecha) && DateOnly.TryParse(filtroFecha, out var fecha))
                    cmd.Parameters.AddWithValue("@fec", fecha.ToDateTime(TimeOnly.MinValue));

                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    vm.AccesosRecientes.Add(new LogAccesoDetalle
                    {
                        IdLog          = r.GetInt32(0),
                        Username       = r.GetString(1),
                        NombreCompleto = r.IsDBNull(2) ? "" : r.GetString(2),
                        Rol            = r.IsDBNull(3) ? "" : r.GetString(3),
                        Fecha          = DateOnly.FromDateTime(r.GetDateTime(4)),
                        Hora           = TimeOnly.FromTimeSpan(r.GetTimeSpan(5)),
                        IpOrigen       = r.GetString(6),
                        Accion         = r.GetString(7),
                        Modulo         = r.GetString(8),
                        Resultado      = r.GetString(9),
                        Dispositivo    = r.IsDBNull(10) ? "Desconocido" : r.GetString(10),
                        Navegador      = r.IsDBNull(11) ? "Otro"        : r.GetString(11),
                        ColorEstado    = r.IsDBNull(12) ? "secondary"   : r.GetString(12)
                    });
                }
            }

            // ── Alertas ────────────────────────────────────────
            using (var cmd = new SqlCommand(@"
                SELECT a.IdAlerta, ISNULL(u.strUsername,'Sistema'),
                       a.strTipo, a.strDescripcion, a.dttFecha, a.strNivelCrit
                FROM seguridad.AlertasSeguridad a
                LEFT JOIN seguridad.Usuarios u ON u.IdUsuario=a.IdUsuario
                WHERE a.bitAtendida=0 ORDER BY a.dttFecha DESC", conn))
            {
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    vm.Alertas.Add(new AlertaDetalle {
                        IdAlerta=r.GetInt32(0), Username=r.GetString(1),
                        Tipo=r.GetString(2), Descripcion=r.GetString(3),
                        Fecha=r.GetDateTime(4), NivelCriticidad=r.GetString(5)
                    });
            }

            ViewBag.FiltroUsuario = filtroUsuario;
            ViewBag.FiltroAccion  = filtroAccion;
            ViewBag.FiltroFecha   = filtroFecha;
            ViewBag.PaginaActual  = pagina;
            ViewBag.Username      = HttpContext.Session.GetString("Username");
            return View(vm);
        }

        [HttpPost]
        public IActionResult AtenderAlerta(int idAlerta)
        {
            if (HttpContext.Session.GetString("ModuloPrincipal") != "Admin")
                return Json(new { ok = false });
            _context.Database.ExecuteSqlRaw(
                "UPDATE seguridad.AlertasSeguridad SET bitAtendida=1 WHERE IdAlerta=@p0", idAlerta);
            return Json(new { ok = true });
        }
    }
}
