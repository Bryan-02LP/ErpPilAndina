using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;
using ErpPilAndinaWeb.Services;
using System.Security.Cryptography;
using System.Text;

namespace ErpPilAndinaWeb.Controllers
{
    public class SeguridadController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly EmailService _emailService;
        private readonly IConfiguration _config;

        public SeguridadController(ErpPilAndinaContext context, EmailService emailService, IConfiguration config)
        {
            _context      = context;
            _emailService = emailService;
            _config       = config;
        }

        private bool Autorizado() {
            var m = HttpContext.Session.GetString("ModuloPrincipal") ?? "";
            return m == "Seguridad" || m == "Admin";
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (!string.IsNullOrEmpty(HttpContext.Session.GetString("UsuarioLogueado")))
                return RedirectionPorRol();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Login(string username, string password)
        {
            string passwordHash = HashSha256(password);
            string ip           = ObtenerIP();
            string userAgent    = Request.Headers["User-Agent"].ToString();

            var user = _context.Usuarios.FirstOrDefault(u =>
                u.Username == username && u.PasswordHash == passwordHash && u.Estado == true);

            if (user == null)
            {
                var userFallido = _context.Usuarios.FirstOrDefault(u => u.Username == username);
                RegistrarLog(userFallido?.IdUsuario ?? 0, "LOGIN_FALLIDO", "Seguridad", "FALLIDO", ip, userAgent);
                ViewBag.Error = "Usuario o contraseña incorrectos.";
                return View();
            }

            string codigo = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("Codigo2FA",       codigo);
            HttpContext.Session.SetString("CodigoExp",       DateTime.Now.AddMinutes(5).ToString("o"));
            HttpContext.Session.SetString("UserId",          user.IdUsuario.ToString());
            HttpContext.Session.SetString("Username",        user.Username);
            HttpContext.Session.SetString("NombreCompleto",  user.NombreCompleto);
            HttpContext.Session.SetString("ModuloPrincipal", user.ModuloPrincipal);
            HttpContext.Session.SetString("IP",              ip);
            HttpContext.Session.SetString("UserAgent",       userAgent);

            RegistrarLog(user.IdUsuario, "SOLICITUD_2FA", "Seguridad", "PENDIENTE", ip, userAgent);

            try { await _emailService.EnviarCodigo2FAAsync(user.Email2FA, user.NombreCompleto, codigo); }
            catch (Exception ex) {
                ViewBag.Error = $"No se pudo enviar el código. Error: {ex.Message}";
                return View();
            }

            ViewBag.CorreoDestino = OcultarCorreo(user.Email2FA);
            return View("Verify2FA");
        }

        [HttpPost]
        public IActionResult Verify2FA(string codigo)
        {
            string codigoReal = HttpContext.Session.GetString("Codigo2FA") ?? "";
            string expStr     = HttpContext.Session.GetString("CodigoExp") ?? "";
            int    idUsuario  = int.Parse(HttpContext.Session.GetString("UserId") ?? "0");
            string ip         = HttpContext.Session.GetString("IP") ?? ObtenerIP();
            string userAgent  = HttpContext.Session.GetString("UserAgent") ?? "";

            if (DateTime.TryParse(expStr, out DateTime expiracion) && DateTime.Now > expiracion)
            {
                RegistrarLog(idUsuario, "2FA_FALLIDO", "Seguridad", "EXPIRADO", ip, userAgent);
                ViewBag.Error = "El código ha expirado. Vuelve a iniciar sesión.";
                HttpContext.Session.Clear();
                return View();
            }

            if (codigo != codigoReal)
            {
                RegistrarLog(idUsuario, "2FA_FALLIDO", "Seguridad", "FALLIDO", ip, userAgent);
                ViewBag.Error = "Código incorrecto. Inténtalo de nuevo.";
                return View();
            }

            HttpContext.Session.SetString("UsuarioLogueado", "true");
            RegistrarLog(idUsuario, "LOGIN_EXITOSO", "Seguridad", "EXITOSO", ip, userAgent);
            HttpContext.Session.Remove("Codigo2FA");
            HttpContext.Session.Remove("CodigoExp");
            return RedirectionPorRol();
        }

        public IActionResult Panel()
        {
            if (!Autorizado()) return RedirectToAction("Login");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            string connStr = _config.GetConnectionString("DefaultConnection")!;
            using var conn = new SqlConnection(connStr);
            conn.Open();

            var vm = new SeguridadPanelViewModel();

            using (var cmd = new SqlCommand(@"SELECT
              (SELECT COUNT(*) FROM seguridad.Usuarios WHERE bitEstado=1),
              (SELECT COUNT(*) FROM seguridad.Roles),
              (SELECT COUNT(*) FROM seguridad.LogAccesos WHERE dtFecha=CAST(GETDATE() AS DATE) AND strAccion='LOGIN_EXITOSO'),
              (SELECT COUNT(*) FROM seguridad.AlertasSeguridad WHERE bitAtendida=0)", conn))
            {
                using var r = cmd.ExecuteReader();
                if (r.Read()) {
                    vm.UsuariosActivos   = r.GetInt32(0);
                    vm.TotalRoles        = r.GetInt32(1);
                    vm.LoginsHoy         = r.GetInt32(2);
                    vm.AlertasPendientes = r.GetInt32(3);
                }
            }

            using (var cmd = new SqlCommand(@"SELECT u.IdUsuario, u.strUsername, u.strNombreCompleto,
                       u.strModuloPrinc, u.bitEstado, u.dttUltimoAcceso, u.intIntentosFall
                FROM seguridad.Usuarios u ORDER BY u.strModuloPrinc, u.strUsername", conn))
            {
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    vm.Usuarios.Add(new SeguridadUsuarioRow {
                        IdUsuario = r.GetInt32(0), Username = r.GetString(1),
                        NombreCompleto = r.IsDBNull(2) ? "" : r.GetString(2),
                        Modulo = r.IsDBNull(3) ? "" : r.GetString(3),
                        Estado = r.GetBoolean(4),
                        UltimoAcceso = r.IsDBNull(5) ? null : r.GetDateTime(5),
                        IntentosFallidos = r.GetInt32(6)
                    });
            }

            using (var cmd = new SqlCommand(@"SELECT TOP 20 la.strAccion, u.strUsername, la.dtFecha, la.tmHora,
                       la.strIpOrigen, la.strResultado, la.strModulo
                FROM seguridad.LogAccesos la
                JOIN seguridad.Usuarios u ON u.IdUsuario=la.IdUsuario
                ORDER BY la.IdLog DESC", conn))
            {
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    vm.LogsRecientes.Add(new SeguridadLogRow {
                        Accion = r.GetString(0), Username = r.GetString(1),
                        Fecha  = DateOnly.FromDateTime(r.GetDateTime(2)),
                        Hora   = TimeOnly.FromTimeSpan(r.GetTimeSpan(3)),
                        Ip = r.GetString(4), Resultado = r.GetString(5), Modulo = r.GetString(6)
                    });
            }

            return View(vm);
        }

        [HttpPost]
        public IActionResult BloquearUsuario([FromBody] IdBodyDto dto)
        {
            if (!Autorizado()) return Json(new { ok = false, msg = "Sin permisos" });
            var u = _context.Usuarios.Find(dto.Id);
            if (u == null) return Json(new { ok = false, msg = "No encontrado" });
            u.Estado = false;
            _context.SaveChanges();
            return Json(new { ok = true });
        }

        [HttpPost]
        public IActionResult DesbloquearUsuario([FromBody] IdBodyDto dto)
        {
            if (!Autorizado()) return Json(new { ok = false, msg = "Sin permisos" });
            var u = _context.Usuarios.Find(dto.Id);
            if (u == null) return Json(new { ok = false, msg = "No encontrado" });
            u.Estado = true; u.IntentosFallidos = 0;
            _context.SaveChanges();
            return Json(new { ok = true });
        }

        [HttpPost]
        public IActionResult ResetearIntentos([FromBody] IdBodyDto dto)
        {
            if (!Autorizado()) return Json(new { ok = false });
            var u = _context.Usuarios.Find(dto.Id);
            if (u == null) return Json(new { ok = false });
            u.IntentosFallidos = 0; _context.SaveChanges();
            return Json(new { ok = true });
        }

        public IActionResult Logout()
        {
            int idUsuario = int.Parse(HttpContext.Session.GetString("UserId") ?? "0");
            string ip = ObtenerIP(); string userAgent = Request.Headers["User-Agent"].ToString();
            if (idUsuario > 0) RegistrarLog(idUsuario, "LOGOUT", "Seguridad", "EXITOSO", ip, userAgent);
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }

        private IActionResult RedirectionPorRol()
        {
            string modulo = HttpContext.Session.GetString("ModuloPrincipal") ?? "Admin";
            return modulo switch {
                "Admin" => RedirectToAction("Index", "Admin"),
                "Calidad" => RedirectToAction("Index", "Calidad"),
                "Inventario" => RedirectToAction("Index", "Inventario"),
                "Compras" => RedirectToAction("Index", "Compras"),
                "RRHH" => RedirectToAction("Index", "Rrhh"),
                "Mantenimiento" => RedirectToAction("Index", "Mantenimiento"),
                "Trazabilidad" => RedirectToAction("Index", "Trazabilidad"),
                "Ventas" => RedirectToAction("Index", "Ventas"),
                "Produccion" => RedirectToAction("Index", "Produccion"),
                "Contabilidad" => RedirectToAction("Index", "Contabilidad"),
                "Seguridad" => RedirectToAction("Panel", "Seguridad"),
                _ => RedirectToAction("Index", "Admin")
            };
        }

        private string ObtenerIP() {
            string? ff = Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrEmpty(ff)) return ff.Split(',')[0].Trim();
            return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Desconocida";
        }
        private static string OcultarCorreo(string email) {
            if (string.IsNullOrEmpty(email)) return "tu correo";
            var p = email.Split('@'); if (p.Length != 2) return "tu correo";
            return $"{p[0][0]}***@{p[1]}";
        }
        private static string HashSha256(string input) {
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(input))).ToLower();
        }
        private void RegistrarLog(int idUsuario, string accion, string modulo,
                                   string resultado, string ip = "Sistema", string userAgent = "") {
            try { _context.Database.ExecuteSqlRaw(
                "EXEC seguridad.sp_RegistrarAcceso @p0, @p1, @p2, @p3, @p4, @p5",
                idUsuario, accion, modulo, resultado, ip, userAgent);
            } catch { }
        }
    }

    public class SeguridadPanelViewModel {
        public int UsuariosActivos { get; set; }
        public int TotalRoles { get; set; }
        public int LoginsHoy { get; set; }
        public int AlertasPendientes { get; set; }
        public List<SeguridadUsuarioRow> Usuarios { get; set; } = new();
        public List<SeguridadLogRow> LogsRecientes { get; set; } = new();
    }
    public class SeguridadUsuarioRow {
        public int IdUsuario { get; set; }
        public string Username { get; set; } = "";
        public string NombreCompleto { get; set; } = "";
        public string Modulo { get; set; } = "";
        public bool Estado { get; set; }
        public DateTime? UltimoAcceso { get; set; }
        public int IntentosFallidos { get; set; }
    }
    public class SeguridadLogRow {
        public string Accion { get; set; } = "";
        public string Username { get; set; } = "";
        public DateOnly Fecha { get; set; }
        public TimeOnly Hora { get; set; }
        public string Ip { get; set; } = "";
        public string Resultado { get; set; } = "";
        public string Modulo { get; set; } = "";
    }
}
