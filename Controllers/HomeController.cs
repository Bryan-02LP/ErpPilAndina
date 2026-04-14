using Microsoft.AspNetCore.Mvc;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Controllers
{
    public class HomeController : Controller
    {
        private readonly ErpPilAndinaContext _context;

        public HomeController(ErpPilAndinaContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("UsuarioLogueado")))
                return RedirectToAction("Login", "Seguridad");

            var modulos = _context.ModulosSistema
                .Where(m => m.Estado == true)
                .OrderBy(m => m.Orden)
                .ToList();

            ViewBag.Username = HttpContext.Session.GetString("Username") ?? "Usuario";
            return View(modulos);
        }
    }
}
