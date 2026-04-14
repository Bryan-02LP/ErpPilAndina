using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ErpPilAndinaWeb.Data;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Controllers
{
    public class RrhhController : Controller
    {
        private readonly ErpPilAndinaContext _context;
        private readonly IConfiguration _config;
        public RrhhController(ErpPilAndinaContext context, IConfiguration config) { _context = context; _config = config; }

        private bool Autorizado() { var m = HttpContext.Session.GetString("ModuloPrincipal") ?? ""; return m == "RRHH" || m == "Admin"; }
        private string ConnStr => _config.GetConnectionString("DefaultConnection")!;

        // ─── DASHBOARD ────────────────────────────────────────────────────────
        public IActionResult Index() {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            using var conn = new SqlConnection(ConnStr); conn.Open();
            var vm = new RrhhDashViewModel();

            // Queries individuales con try/catch para que una tabla faltante
            // no rompa todo el dashboard — muestra 0 en el KPI afectado.
            try {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM rrhh.Empleados WHERE bitEstado=1", conn);
                vm.TotalEmpleados = (int)cmd.ExecuteScalar()!;
            } catch { }

            try {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM rrhh.Asistencias WHERE dtFecha=CAST(GETDATE() AS DATE)", conn);
                vm.AsistenciasHoy = (int)cmd.ExecuteScalar()!;
            } catch { }

            try {
                // Nomina puede tener strEstado o no — primero verificamos columna
                var colCheck = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns
                    WHERE object_id=OBJECT_ID('rrhh.Nomina') AND name='strEstado'", conn);
                bool tieneEstado = (int)colCheck.ExecuteScalar()! > 0;
                string qNom = tieneEstado
                    ? "SELECT COUNT(*) FROM rrhh.Nomina WHERE strEstado='Pendiente'"
                    : "SELECT COUNT(*) FROM rrhh.Nomina";
                using var cmd = new SqlCommand(qNom, conn);
                vm.NominasPendientes = (int)cmd.ExecuteScalar()!;
            } catch { }

            try {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM rrhh.Vacaciones WHERE strEstado='Pendiente'", conn);
                vm.VacacionesPendientes = (int)cmd.ExecuteScalar()!;
            } catch { }

            try {
                // Permisos puede no existir aún — lo comprobamos primero
                var exists = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.tables
                    WHERE schema_id=SCHEMA_ID('rrhh') AND name='Permisos'", conn);
                if ((int)exists.ExecuteScalar()! > 0) {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM rrhh.Permisos WHERE strEstado='Pendiente'", conn);
                    vm.PermisosPendientes = (int)cmd.ExecuteScalar()!;
                }
            } catch { }

            try {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM rrhh.Departamentos WHERE bitEstado=1", conn);
                vm.TotalDepartamentos = (int)cmd.ExecuteScalar()!;
            } catch { }

            try {
                // Detectar nombre de columnas de período (pueden ser intAnio/intMes o intPeriodoAnio/intPeriodoMes)
                var colAnio = new SqlCommand(@"
                    SELECT CASE
                      WHEN EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('rrhh.Nomina') AND name='intPeriodoAnio')
                      THEN 'intPeriodoAnio' ELSE 'intAnio' END", conn);
                var colMes = new SqlCommand(@"
                    SELECT CASE
                      WHEN EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('rrhh.Nomina') AND name='intPeriodoMes')
                      THEN 'intPeriodoMes' ELSE 'intMes' END", conn);
                string cAnio = (string)colAnio.ExecuteScalar()!;
                string cMes  = (string)colMes.ExecuteScalar()!;
                using var cmd = new SqlCommand($@"
                    SELECT ISNULL(SUM(dn.decSalarioBase),0)
                    FROM rrhh.DetalleNomina dn
                    JOIN rrhh.Nomina n ON n.IdNomina=dn.IdNomina
                    WHERE n.{cAnio}=YEAR(GETDATE()) AND n.{cMes}=MONTH(GETDATE())", conn);
                vm.MasaNominalMes = (decimal)cmd.ExecuteScalar()!;
            } catch { }

            // Últimos 5 permisos — solo si la tabla existe
            vm.UltimosPermisos = new List<PermisoRow>();
            try {
                var exists = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.tables
                    WHERE schema_id=SCHEMA_ID('rrhh') AND name='Permisos'", conn);
                if ((int)exists.ExecuteScalar()! > 0) {
                    using var cmd2 = new SqlCommand(@"
                        SELECT TOP 5 p.IdPermiso, e.strNombres+' '+e.strApellidos,
                          p.strTipo, p.dtFechaInicio, p.dtFechaFin, p.intDias, p.strEstado
                        FROM rrhh.Permisos p
                        JOIN rrhh.Empleados e ON e.IdEmpleado=p.IdEmpleado
                        ORDER BY p.IdPermiso DESC", conn);
                    using var rd = cmd2.ExecuteReader();
                    while (rd.Read()) vm.UltimosPermisos.Add(new PermisoRow {
                        IdPermiso=rd.GetInt32(0), Empleado=rd.GetString(1),
                        Tipo=rd.GetString(2), FechaInicio=DateOnly.FromDateTime(rd.GetDateTime(3)),
                        FechaFin=DateOnly.FromDateTime(rd.GetDateTime(4)),
                        Dias=rd.GetInt32(5), Estado=rd.GetString(6)
                    });
                }
            } catch { }

            return View(vm);
        }

        // ─── EMPLEADOS ────────────────────────────────────────────────────────
        public IActionResult Empleados(string? buscar) {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            ViewBag.Buscar = buscar;
            var lista = new List<EmpleadoRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();

            // Cargar cargos y departamentos para el modal
            var cargos = new List<(int Id, string Nombre, decimal SalMin)>();
            using (var cmd = new SqlCommand("SELECT IdCargo, strNombre, decSalarioMin FROM rrhh.Cargos WHERE bitEstado=1 ORDER BY strNombre", conn)) {
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) cargos.Add((rd.GetInt32(0), rd.GetString(1), rd.GetDecimal(2)));
            }
            ViewBag.Cargos = cargos;

            var deptos = new List<(int Id, string Nombre)>();
            using (var cmd = new SqlCommand("SELECT IdDepartamento, strNombre FROM rrhh.Departamentos WHERE bitEstado=1 ORDER BY strNombre", conn)) {
                using var rd = cmd.ExecuteReader();
                while (rd.Read()) deptos.Add((rd.GetInt32(0), rd.GetString(1)));
            }
            ViewBag.Departamentos = deptos;

            string where = string.IsNullOrEmpty(buscar) ? "" : "WHERE e.strNombres+' '+e.strApellidos LIKE @bus OR e.strCI LIKE @bus";
            using var cmd2 = new SqlCommand($@"
                SELECT e.IdEmpleado, e.strNombres, e.strApellidos, e.strCI,
                  c.strNombre AS strCargo, d.strNombre AS strDepto,
                  e.dttFechaRegistro, CASE e.bitEstado WHEN 1 THEN 'Activo' ELSE 'Inactivo' END,
                  e.strTelefono, e.strEmail,
                  ISNULL((SELECT SUM(p.intDias) FROM rrhh.Permisos p
                          WHERE p.IdEmpleado=e.IdEmpleado AND p.strEstado='Aprobado'
                            AND YEAR(p.dtFechaInicio)=YEAR(GETDATE())),0) AS diasPermisoAnio
                FROM rrhh.Empleados e
                LEFT JOIN rrhh.Cargos c ON c.IdCargo=e.IdCargo
                LEFT JOIN rrhh.Departamentos d ON d.IdDepartamento=e.IdDepartamento
                {where} ORDER BY e.strApellidos", conn);
            if (!string.IsNullOrEmpty(buscar)) cmd2.Parameters.AddWithValue("@bus", $"%{buscar}%");
            using var rd2 = cmd2.ExecuteReader();
            while (rd2.Read()) lista.Add(new EmpleadoRow {
                IdEmpleado=rd2.GetInt32(0), Nombres=rd2.GetString(1), Apellidos=rd2.GetString(2),
                CI=rd2.GetString(3), Cargo=rd2.IsDBNull(4)?"":rd2.GetString(4),
                Departamento=rd2.IsDBNull(5)?"":rd2.GetString(5),
                FechaIngreso=DateOnly.FromDateTime(rd2.GetDateTime(6)),
                Estado=rd2.GetString(7),
                Telefono=rd2.IsDBNull(8)?"":rd2.GetString(8),
                Email=rd2.IsDBNull(9)?"":rd2.GetString(9),
                DiasPermisoAnio=rd2.GetInt32(10)
            });
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarEmpleado([FromBody] EmpleadoDto dto) {
            if (!Autorizado()) return Json(new { ok=false, msg="Sin permisos" });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"
                    INSERT INTO rrhh.Empleados
                      (strCI,strNombres,strApellidos,strGenero,dtFechaNac,strDireccion,strTelefono,strEmail,IdCargo,IdDepartamento,bitEstado,dttFechaRegistro)
                    VALUES(@ci,@n,@a,@g,@fn,@dir,@tel,@em,@c,@d,1,GETDATE())", conn);
                cmd.Parameters.AddWithValue("@ci", dto.CI);
                cmd.Parameters.AddWithValue("@n", dto.Nombres);
                cmd.Parameters.AddWithValue("@a", dto.Apellidos);
                cmd.Parameters.AddWithValue("@g", dto.Genero);
                cmd.Parameters.AddWithValue("@fn", dto.FechaNac);
                cmd.Parameters.AddWithValue("@dir", string.IsNullOrEmpty(dto.Direccion) ? "Sin dirección" : dto.Direccion);
                cmd.Parameters.AddWithValue("@tel", string.IsNullOrEmpty(dto.Telefono) ? (object)DBNull.Value : dto.Telefono);
                cmd.Parameters.AddWithValue("@em", string.IsNullOrEmpty(dto.Email) ? (object)DBNull.Value : dto.Email);
                cmd.Parameters.AddWithValue("@c", dto.IdCargo);
                cmd.Parameters.AddWithValue("@d", dto.IdDepartamento);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult EliminarEmpleado([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand("UPDATE rrhh.Empleados SET bitEstado=0 WHERE IdEmpleado=@id", conn);
            cmd.Parameters.AddWithValue("@id", dto.Id); cmd.ExecuteNonQuery();
            return Json(new { ok=true });
        }

        [HttpPost]
        public IActionResult EditarEmpleado([FromBody] EmpleadoEditDto dto) {
            if (!Autorizado()) return Json(new { ok=false, msg="Sin permisos" });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"
                    UPDATE rrhh.Empleados SET
                      strNombres=@n, strApellidos=@a, strCI=@ci, strGenero=@g,
                      strTelefono=@tel, strEmail=@em, IdCargo=@c, IdDepartamento=@d
                    WHERE IdEmpleado=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.IdEmpleado);
                cmd.Parameters.AddWithValue("@n", dto.Nombres);
                cmd.Parameters.AddWithValue("@a", dto.Apellidos);
                cmd.Parameters.AddWithValue("@ci", dto.CI);
                cmd.Parameters.AddWithValue("@g", dto.Genero);
                cmd.Parameters.AddWithValue("@tel", string.IsNullOrEmpty(dto.Telefono) ? (object)DBNull.Value : dto.Telefono);
                cmd.Parameters.AddWithValue("@em", string.IsNullOrEmpty(dto.Email) ? (object)DBNull.Value : dto.Email);
                cmd.Parameters.AddWithValue("@c", dto.IdCargo);
                cmd.Parameters.AddWithValue("@d", dto.IdDepartamento);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        // ─── ASISTENCIA ───────────────────────────────────────────────────────
        public IActionResult Asistencia(string? fecha) {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            ViewBag.Fecha = fecha ?? DateTime.Now.ToString("yyyy-MM-dd");
            var lista = new List<AsistenciaRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();

            // Detectar nombre real de la columna de estado en rrhh.Asistencias
            var colEstado = new SqlCommand(@"
                SELECT CASE
                  WHEN EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('rrhh.Asistencias') AND name='strEstado')
                  THEN 'strEstado'
                  WHEN EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('rrhh.Asistencias') AND name='strTipoAsistencia')
                  THEN 'strTipoAsistencia'
                  ELSE 'strEstado' END", conn);
            string colE = (string)colEstado.ExecuteScalar()!;

            // Detectar si existe decHorasExtra
            var colHex = new SqlCommand(@"
                SELECT COUNT(*) FROM sys.columns
                WHERE object_id=OBJECT_ID('rrhh.Asistencias') AND name='decHorasExtra'", conn);
            bool tieneHex = (int)colHex.ExecuteScalar()! > 0;

            string hexSelect = tieneHex ? "a.decHorasExtra" : "0";

            using var cmd = new SqlCommand($@"
                SELECT e.IdEmpleado, e.strNombres+' '+e.strApellidos,
                  a.{colE}, a.tmHoraEntrada, a.tmHoraSalida, {hexSelect},
                  a.IdAsistencia
                FROM rrhh.Empleados e
                LEFT JOIN rrhh.Asistencias a ON a.IdEmpleado=e.IdEmpleado AND a.dtFecha=@f
                WHERE e.bitEstado=1 ORDER BY e.strApellidos", conn);
            cmd.Parameters.AddWithValue("@f", DateTime.Parse(ViewBag.Fecha));
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) lista.Add(new AsistenciaRow {
                IdEmpleado=rd.GetInt32(0), NombreCompleto=rd.GetString(1),
                Tipo=rd.IsDBNull(2)?"Sin registro":rd.GetString(2),
                HoraEntrada=rd.IsDBNull(3)?null:rd.GetTimeSpan(3),
                HoraSalida=rd.IsDBNull(4)?null:rd.GetTimeSpan(4),
                HorasExtra=rd.IsDBNull(5)?0m:rd.GetDecimal(5),
                IdAsistencia=rd.IsDBNull(6)?0:rd.GetInt32(6)
            });
            return View(lista);
        }

        [HttpPost]
        public IActionResult RegistrarAsistencia([FromBody] AsistenciaDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();

                // Detectar nombre de columna de estado y si existe decHorasExtra
                var colEstado = new SqlCommand(@"
                    SELECT CASE
                      WHEN EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('rrhh.Asistencias') AND name='strEstado')
                      THEN 'strEstado' ELSE 'strTipoAsistencia' END", conn);
                string colE = (string)colEstado.ExecuteScalar()!;

                var colHex = new SqlCommand(@"
                    SELECT COUNT(*) FROM sys.columns
                    WHERE object_id=OBJECT_ID('rrhh.Asistencias') AND name='decHorasExtra'", conn);
                bool tieneHex = (int)colHex.ExecuteScalar()! > 0;

                string sql;
                if (tieneHex) {
                    sql = $@"MERGE rrhh.Asistencias AS t
                        USING (SELECT @emp AS IdEmpleado, @f AS dtFecha) AS s
                          ON t.IdEmpleado=s.IdEmpleado AND t.dtFecha=s.dtFecha
                        WHEN MATCHED THEN
                          UPDATE SET {colE}=@tipo, tmHoraEntrada=@he, tmHoraSalida=@hs, decHorasExtra=@hex
                        WHEN NOT MATCHED THEN
                          INSERT(IdEmpleado,dtFecha,{colE},tmHoraEntrada,tmHoraSalida,decHorasExtra)
                          VALUES(@emp,@f,@tipo,@he,@hs,@hex);";
                } else {
                    sql = $@"MERGE rrhh.Asistencias AS t
                        USING (SELECT @emp AS IdEmpleado, @f AS dtFecha) AS s
                          ON t.IdEmpleado=s.IdEmpleado AND t.dtFecha=s.dtFecha
                        WHEN MATCHED THEN
                          UPDATE SET {colE}=@tipo, tmHoraEntrada=@he, tmHoraSalida=@hs
                        WHEN NOT MATCHED THEN
                          INSERT(IdEmpleado,dtFecha,{colE},tmHoraEntrada,tmHoraSalida)
                          VALUES(@emp,@f,@tipo,@he,@hs);";
                }
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@emp", dto.IdEmpleado);
                cmd.Parameters.AddWithValue("@f", dto.Fecha);
                cmd.Parameters.AddWithValue("@tipo", dto.Tipo);
                cmd.Parameters.AddWithValue("@he", (object?)dto.HoraEntrada ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@hs", (object?)dto.HoraSalida ?? DBNull.Value);
                if (tieneHex) cmd.Parameters.AddWithValue("@hex", dto.HorasExtra);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        // ─── PERMISOS ─────────────────────────────────────────────────────────
        public IActionResult Permisos(string? estado, int? anio) {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            ViewBag.EstadoFiltro = estado ?? "Todos";
            ViewBag.Anio = anio ?? DateTime.Now.Year;
            var lista = new List<PermisoRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            string where = "WHERE YEAR(p.dtFechaInicio)=@anio";
            if (!string.IsNullOrEmpty(estado) && estado != "Todos") where += " AND p.strEstado=@est";
            using var cmd = new SqlCommand($@"
                SELECT p.IdPermiso, e.strNombres+' '+e.strApellidos,
                  d.strNombre AS strDepto, p.strTipo, p.dtFechaInicio, p.dtFechaFin,
                  p.intDias, p.strMotivo, p.strEstado, p.dttSolicitud
                FROM rrhh.Permisos p
                JOIN rrhh.Empleados e ON e.IdEmpleado=p.IdEmpleado
                LEFT JOIN rrhh.Departamentos d ON d.IdDepartamento=e.IdDepartamento
                {where} ORDER BY p.IdPermiso DESC", conn);
            cmd.Parameters.AddWithValue("@anio", ViewBag.Anio);
            if (!string.IsNullOrEmpty(estado) && estado != "Todos")
                cmd.Parameters.AddWithValue("@est", estado);
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) lista.Add(new PermisoRow {
                IdPermiso=rd.GetInt32(0), Empleado=rd.GetString(1),
                Departamento=rd.IsDBNull(2)?"":rd.GetString(2),
                Tipo=rd.GetString(3),
                FechaInicio=DateOnly.FromDateTime(rd.GetDateTime(4)),
                FechaFin=DateOnly.FromDateTime(rd.GetDateTime(5)),
                Dias=rd.GetInt32(6),
                Motivo=rd.IsDBNull(7)?"":rd.GetString(7),
                Estado=rd.GetString(8),
                FechaSolicitud=rd.GetDateTime(9)
            });
            // Empleados para el modal
            var emps = new List<(int Id, string Nombre)>();
            using (var cmd2 = new SqlCommand("SELECT IdEmpleado, strNombres+' '+strApellidos FROM rrhh.Empleados WHERE bitEstado=1 ORDER BY strApellidos", conn)) {
                using var rd2 = cmd2.ExecuteReader();
                while (rd2.Read()) emps.Add((rd2.GetInt32(0), rd2.GetString(1)));
            }
            ViewBag.Empleados = emps;
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarPermiso([FromBody] PermisoDto dto) {
            if (!Autorizado()) return Json(new { ok=false, msg="Sin permisos" });
            try {
                var fi = DateTime.Parse(dto.FechaInicio);
                var ff = DateTime.Parse(dto.FechaFin);
                int dias = (int)(ff - fi).TotalDays + 1;
                if (dias <= 0) return Json(new { ok=false, msg="La fecha fin debe ser mayor o igual a la fecha inicio" });
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"
                    INSERT INTO rrhh.Permisos(IdEmpleado,strTipo,dtFechaInicio,dtFechaFin,intDias,strMotivo,strEstado,dttSolicitud)
                    VALUES(@emp,@tipo,@fi,@ff,@dias,@mot,'Pendiente',GETDATE())", conn);
                cmd.Parameters.AddWithValue("@emp", dto.IdEmpleado);
                cmd.Parameters.AddWithValue("@tipo", dto.Tipo);
                cmd.Parameters.AddWithValue("@fi", fi);
                cmd.Parameters.AddWithValue("@ff", ff);
                cmd.Parameters.AddWithValue("@dias", dias);
                cmd.Parameters.AddWithValue("@mot", string.IsNullOrEmpty(dto.Motivo) ? (object)DBNull.Value : dto.Motivo);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true, dias });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult CambiarEstadoPermiso([FromBody] PermisoEstadoDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE rrhh.Permisos SET strEstado=@est WHERE IdPermiso=@id", conn);
                cmd.Parameters.AddWithValue("@est", dto.Estado);
                cmd.Parameters.AddWithValue("@id", dto.IdPermiso);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        // ─── PLANILLA ─────────────────────────────────────────────────────────
        public IActionResult Planilla(int? anio, int? mes) {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            ViewBag.Anio = anio ?? DateTime.Now.Year;
            ViewBag.Mes  = mes  ?? DateTime.Now.Month;
            var lista = new List<PlanillaRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand(@"
                SELECT n.IdNomina, e.strNombres+' '+e.strApellidos,
                  dn.decSalarioBase, dn.decBonos, dn.decDescuentos, dn.decAFP, dn.decRcIVA,
                  dn.decSalarioBase+dn.decBonos-dn.decDescuentos-dn.decAFP-dn.decRcIVA AS decNeto,
                  n.strEstado, e.IdEmpleado,
                  ISNULL((SELECT SUM(p.intDias) FROM rrhh.Permisos p
                          WHERE p.IdEmpleado=e.IdEmpleado AND p.strEstado='Aprobado'
                            AND MONTH(p.dtFechaInicio)=@m AND YEAR(p.dtFechaInicio)=@a),0) AS diasPermisoMes,
                  ISNULL((SELECT SUM(p.intDias) FROM rrhh.Permisos p
                          WHERE p.IdEmpleado=e.IdEmpleado AND p.strEstado='Aprobado'
                            AND YEAR(p.dtFechaInicio)=@a),0) AS diasPermisoAnio,
                  ISNULL((SELECT v.dtFechaFin FROM rrhh.Vacaciones v
                          WHERE v.IdEmpleado=e.IdEmpleado AND v.strEstado='Aprobado'
                            AND v.dtFechaFin >= GETDATE() ORDER BY v.dtFechaFin OFFSET 0 ROWS FETCH NEXT 1 ROW ONLY),NULL) AS proxVacacion
                FROM rrhh.Nomina n
                JOIN rrhh.DetalleNomina dn ON dn.IdNomina=n.IdNomina
                JOIN rrhh.Empleados e ON e.IdEmpleado=dn.IdEmpleado
                WHERE n.intPeriodoAnio=@a AND n.intPeriodoMes=@m", conn);
            cmd.Parameters.AddWithValue("@a", ViewBag.Anio);
            cmd.Parameters.AddWithValue("@m", ViewBag.Mes);
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) {
                var diasPerm = rd.GetInt32(10);
                var salBase  = rd.GetDecimal(2);
                // Descuento proporcional por permisos sin goce de sueldo (sólo tipo "Sin Goce")
                // ya calculado en DetalleNomina, pero mostramos info adicional
                lista.Add(new PlanillaRow {
                    IdNomina=rd.GetInt32(0), Empleado=rd.GetString(1),
                    SalarioBase=salBase, Bonos=rd.GetDecimal(3),
                    Descuentos=rd.GetDecimal(4), AFP=rd.GetDecimal(5), RcIVA=rd.GetDecimal(6),
                    Neto=rd.GetDecimal(7), Estado=rd.GetString(8),
                    DiasPermisoMes=diasPerm, DiasPermisoAnio=rd.GetInt32(11),
                    ProximaVacacion=rd.IsDBNull(12)?null:DateOnly.FromDateTime(rd.GetDateTime(12))
                });
            }
            return View(lista);
        }

        [HttpPost]
        public IActionResult GenerarNomina([FromBody] NominaDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                // Verificar si ya existe
                int existeId = 0;
                using (var chk = new SqlCommand("SELECT ISNULL((SELECT IdNomina FROM rrhh.Nomina WHERE intPeriodoAnio=@a AND intPeriodoMes=@m),0)", conn)) {
                    chk.Parameters.AddWithValue("@a", dto.Anio);
                    chk.Parameters.AddWithValue("@m", dto.Mes);
                    existeId = (int)chk.ExecuteScalar()!;
                }
                if (existeId > 0) return Json(new { ok=false, msg=$"Ya existe la nómina del mes {dto.Mes}/{dto.Anio}" });

                // Crear cabecera
                int idNomina;
                using (var ins = new SqlCommand(@"
                    INSERT INTO rrhh.Nomina(intPeriodoMes,intPeriodoAnio,dtFechaPago,strEstado)
                    VALUES(@m,@a,EOMONTH(DATEFROMPARTS(@a,@m,1)),'Pendiente');
                    SELECT SCOPE_IDENTITY()", conn)) {
                    ins.Parameters.AddWithValue("@a", dto.Anio);
                    ins.Parameters.AddWithValue("@m", dto.Mes);
                    idNomina = Convert.ToInt32(ins.ExecuteScalar());
                }

                // Obtener empleados activos con salario del contrato vigente
                var empleados = new List<(int Id, decimal Salario)>();
                using (var emp = new SqlCommand(@"
                    SELECT e.IdEmpleado,
                      ISNULL((SELECT TOP 1 c.decSalario FROM rrhh.Contratos c
                               WHERE c.IdEmpleado=e.IdEmpleado AND c.bitEstado=1
                               ORDER BY c.dtFechaInicio DESC), 3500) AS decSalario
                    FROM rrhh.Empleados e WHERE e.bitEstado=1", conn)) {
                    using var rd = emp.ExecuteReader();
                    while (rd.Read()) empleados.Add((rd.GetInt32(0), rd.GetDecimal(1)));
                }

                int diasHabiles = 22; // días laborables estándar Bolivia
                foreach (var (idEmp, salario) in empleados) {
                    // Calcular permisos sin goce para descuento proporcional
                    decimal diasPermisoSinGoce = 0;
                    using (var perm = new SqlCommand(@"
                        SELECT ISNULL(SUM(p.intDias),0) FROM rrhh.Permisos p
                        WHERE p.IdEmpleado=@emp AND p.strEstado='Aprobado'
                          AND p.strTipo='Sin Goce de Sueldo'
                          AND MONTH(p.dtFechaInicio)=@m AND YEAR(p.dtFechaInicio)=@a", conn)) {
                        perm.Parameters.AddWithValue("@emp", idEmp);
                        perm.Parameters.AddWithValue("@m", dto.Mes);
                        perm.Parameters.AddWithValue("@a", dto.Anio);
                        diasPermisoSinGoce = Convert.ToDecimal(perm.ExecuteScalar());
                    }
                    decimal descPermiso = (salario / diasHabiles) * diasPermisoSinGoce;
                    decimal afp       = salario * 0.10m;  // 10% AFP Bolivia
                    decimal rciva     = salario * 0.13m;  // 13% RC-IVA (simplificado)
                    decimal bonos     = salario * 0.08m;  // bonos varios
                    decimal descuentos = descPermiso;
                    using var det = new SqlCommand(@"
                        INSERT INTO rrhh.DetalleNomina(IdNomina,IdEmpleado,decSalarioBase,decBonos,decDescuentos,decAFP,decRcIVA)
                        VALUES(@nom,@emp,@sal,@bon,@desc,@afp,@rc)", conn);
                    det.Parameters.AddWithValue("@nom",  idNomina);
                    det.Parameters.AddWithValue("@emp",  idEmp);
                    det.Parameters.AddWithValue("@sal",  salario);
                    det.Parameters.AddWithValue("@bon",  bonos);
                    det.Parameters.AddWithValue("@desc", descuentos);
                    det.Parameters.AddWithValue("@afp",  afp);
                    det.Parameters.AddWithValue("@rc",   rciva);
                    det.ExecuteNonQuery();
                }
                return Json(new { ok=true, idNomina, total=empleados.Count });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        [HttpPost]
        public IActionResult AprobarNomina([FromBody] IdBodyDto dto) {
            if (!Autorizado()) return Json(new { ok=false });
            try {
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand("UPDATE rrhh.Nomina SET strEstado='Pagado' WHERE IdNomina=@id", conn);
                cmd.Parameters.AddWithValue("@id", dto.Id);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }

        // ─── VACACIONES ───────────────────────────────────────────────────────
        public IActionResult Vacaciones(int? anio) {
            if (!Autorizado()) return RedirectToAction("Login", "Seguridad");
            ViewBag.Username = HttpContext.Session.GetString("Username");
            ViewBag.Anio = anio ?? DateTime.Now.Year;
            var lista = new List<VacacionRow>();
            using var conn = new SqlConnection(ConnStr); conn.Open();
            using var cmd = new SqlCommand(@"
                SELECT v.IdVacacion, e.strNombres+' '+e.strApellidos,
                  v.dtFechaInicio, v.dtFechaFin, v.intDias, v.strEstado,
                  DATEDIFF(YEAR, e.dttFechaRegistro, GETDATE()) AS aniosServicio,
                  ISNULL((SELECT SUM(p.intDias) FROM rrhh.Permisos p
                          WHERE p.IdEmpleado=e.IdEmpleado AND p.strEstado='Aprobado'
                            AND YEAR(p.dtFechaInicio)=YEAR(GETDATE())),0) AS diasPermiso
                FROM rrhh.Vacaciones v
                JOIN rrhh.Empleados e ON e.IdEmpleado=v.IdEmpleado
                WHERE YEAR(v.dtFechaInicio)=@a ORDER BY v.IdVacacion DESC", conn);
            cmd.Parameters.AddWithValue("@a", ViewBag.Anio);
            using var rd = cmd.ExecuteReader();
            while (rd.Read()) {
                var anios = rd.GetInt32(6);
                var diasPermiso = rd.GetInt32(7);
                // Vacaciones legales Bolivia: 15 días (1-4 años), 20 días (5-9), 25 días (10-14), 30 días (15+)
                int diasLegal = anios switch { < 1 => 0, < 5 => 15, < 10 => 20, < 15 => 25, _ => 30 };
                // Permisos aprobados reducen saldo de vacaciones
                int saldo = Math.Max(0, diasLegal - diasPermiso);
                lista.Add(new VacacionRow {
                    IdVacacion=rd.GetInt32(0), Empleado=rd.GetString(1),
                    FechaInicio=DateOnly.FromDateTime(rd.GetDateTime(2)),
                    FechaFin=DateOnly.FromDateTime(rd.GetDateTime(3)),
                    Dias=rd.GetInt32(4), Estado=rd.GetString(5),
                    AniosServicio=anios, DiasLegal=diasLegal,
                    DiasPermiso=diasPermiso, SaldoVacacion=saldo
                });
            }
            var emps = new List<(int Id, string Nombre)>();
            using (var cmd2 = new SqlCommand("SELECT IdEmpleado, strNombres+' '+strApellidos FROM rrhh.Empleados WHERE bitEstado=1 ORDER BY strApellidos", conn)) {
                using var rd2 = cmd2.ExecuteReader();
                while (rd2.Read()) emps.Add((rd2.GetInt32(0), rd2.GetString(1)));
            }
            ViewBag.Empleados = emps;
            return View(lista);
        }

        [HttpPost]
        public IActionResult AgregarVacacion([FromBody] VacacionDto dto) {
            if (!Autorizado()) return Json(new { ok=false, msg="Sin permisos" });
            try {
                var fi = DateTime.Parse(dto.FechaInicio);
                var ff = DateTime.Parse(dto.FechaFin);
                int dias = (int)(ff - fi).TotalDays + 1;
                if (dias <= 0) return Json(new { ok=false, msg="Fechas inválidas" });
                using var conn = new SqlConnection(ConnStr); conn.Open();
                using var cmd = new SqlCommand(@"
                    INSERT INTO rrhh.Vacaciones(IdEmpleado,dtFechaInicio,dtFechaFin,intDias,strEstado)
                    VALUES(@emp,@fi,@ff,@dias,'Pendiente')", conn);
                cmd.Parameters.AddWithValue("@emp", dto.IdEmpleado);
                cmd.Parameters.AddWithValue("@fi", fi);
                cmd.Parameters.AddWithValue("@ff", ff);
                cmd.Parameters.AddWithValue("@dias", dias);
                cmd.ExecuteNonQuery();
                return Json(new { ok=true, dias });
            } catch(Exception ex) { return Json(new { ok=false, msg=ex.Message }); }
        }
    }

    // ─── MODELS / DTOs ────────────────────────────────────────────────────────
    public class RrhhDashViewModel {
        public int TotalEmpleados, AsistenciasHoy, NominasPendientes, VacacionesPendientes,
                   PermisosPendientes, TotalDepartamentos;
        public decimal MasaNominalMes;
        public List<PermisoRow> UltimosPermisos = new();
    }
    public class EmpleadoRow {
        public int IdEmpleado, DiasPermisoAnio;
        public string Nombres="",Apellidos="",CI="",Cargo="",Departamento="",Estado="",Telefono="",Email="";
        public DateOnly FechaIngreso;
    }
    public record EmpleadoDto(string CI, string Nombres, string Apellidos, string Genero,
        DateTime FechaNac, string? Direccion, string? Telefono, string? Email,
        int IdCargo, int IdDepartamento);
    public record EmpleadoEditDto(int IdEmpleado, string Nombres, string Apellidos, string CI,
        string Genero, string? Telefono, string? Email, int IdCargo, int IdDepartamento);

    public class AsistenciaRow {
        public int IdEmpleado, IdAsistencia;
        public string NombreCompleto="",Tipo="";
        public TimeSpan? HoraEntrada,HoraSalida;
        public decimal HorasExtra;
    }
    public record AsistenciaDto(int IdEmpleado, DateTime Fecha, string Tipo,
        TimeSpan? HoraEntrada, TimeSpan? HoraSalida, decimal HorasExtra=0);

    public class PermisoRow {
        public int IdPermiso, Dias;
        public string Empleado="",Departamento="",Tipo="",Motivo="",Estado="";
        public DateOnly FechaInicio, FechaFin;
        public DateTime FechaSolicitud;
    }
    public record PermisoDto(int IdEmpleado, string Tipo, string FechaInicio,
        string FechaFin, string? Motivo);
    public record PermisoEstadoDto(int IdPermiso, string Estado);

    public class PlanillaRow {
        public int IdNomina, DiasPermisoMes, DiasPermisoAnio;
        public string Empleado="",Estado="";
        public decimal SalarioBase,Bonos,Descuentos,AFP,RcIVA,Neto;
        public DateOnly? ProximaVacacion;
    }
    public record NominaDto(int Anio, int Mes);

    public class VacacionRow {
        public int IdVacacion, Dias, AniosServicio, DiasLegal, DiasPermiso, SaldoVacacion;
        public string Empleado="",Estado="";
        public DateOnly FechaInicio, FechaFin;
    }
    public record VacacionDto(int IdEmpleado, string FechaInicio, string FechaFin);
}
