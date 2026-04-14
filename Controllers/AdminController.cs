using Microsoft.AspNetCore.Mvc;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Controllers
{
    public class AdminController : Controller
    {
        private readonly ErpPilAndinaContext _context;

        public AdminController(ErpPilAndinaContext context) { _context = context; }

        private bool EsAdmin() => HttpContext.Session.GetString("ModuloPrincipal") == "Admin";

        // GET /Admin
        public IActionResult Index()
        {
            if (!EsAdmin()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username        = HttpContext.Session.GetString("Username");
            ViewBag.TotalUsuarios   = _context.Usuarios.Count();
            ViewBag.UsuariosActivos = _context.Usuarios.Count(u => u.Estado);
            return View();
        }

        // GET /Admin/Usuarios
        public IActionResult Usuarios()
        {
            if (!EsAdmin()) return RedirectToAction("Login", "Seguridad");
            var lista = _context.Usuarios.OrderBy(u => u.IdUsuario).ToList();
            ViewBag.Username = HttpContext.Session.GetString("Username");
            return View(lista);
        }

        // POST /Admin/ActualizarCorreo  (JSON body)
        [HttpPost]
        public IActionResult ActualizarCorreo([FromBody] ActualizarCorreoDto dto)
        {
            if (!EsAdmin()) return Json(new { ok = false, msg = "Sin permisos" });
            var u = _context.Usuarios.Find(dto.IdUsuario);
            if (u == null) return Json(new { ok = false, msg = "Usuario no encontrado" });
            if (!string.IsNullOrWhiteSpace(dto.Email))    u.Email    = dto.Email.Trim();
            if (!string.IsNullOrWhiteSpace(dto.Email2FA)) u.Email2FA = dto.Email2FA.Trim();
            _context.SaveChanges();
            return Json(new { ok = true, msg = "Correos actualizados" });
        }

        // POST /Admin/ToggleEstado  (JSON body)
        [HttpPost]
        public IActionResult ToggleEstado([FromBody] IdDto dto)
        {
            if (!EsAdmin()) return Json(new { ok = false });
            var u = _context.Usuarios.Find(dto.IdUsuario);
            if (u == null) return Json(new { ok = false });
            u.Estado = !u.Estado;
            _context.SaveChanges();
            return Json(new { ok = true, estado = u.Estado });
        }

        // POST /Admin/ResetearIntentos  (JSON body)
        [HttpPost]
        public IActionResult ResetearIntentos([FromBody] IdDto dto)
        {
            if (!EsAdmin()) return Json(new { ok = false });
            var u = _context.Usuarios.Find(dto.IdUsuario);
            if (u == null) return Json(new { ok = false });
            u.IntentosFallidos = 0;
            _context.SaveChanges();
            return Json(new { ok = true });
        }
    }

    // DTOs locales
    public record ActualizarCorreoDto(int IdUsuario, string Email, string Email2FA);
    public record IdDto(int IdUsuario);
}
