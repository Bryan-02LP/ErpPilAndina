using Microsoft.EntityFrameworkCore;
using ErpPilAndinaWeb.Models;

namespace ErpPilAndinaWeb.Data
{
    public class ErpPilAndinaContext : DbContext
    {
        public ErpPilAndinaContext(DbContextOptions<ErpPilAndinaContext> options)
            : base(options) { }

        // Tablas existentes
        public DbSet<Usuario>        Usuarios        { get; set; }
        public DbSet<MenuItem>       Menus           { get; set; }
        public DbSet<ModuloSistema>  ModulosSistema  { get; set; }

        // Tablas nuevas de auditoría
        public DbSet<LogAcceso>       LogAccesos       { get; set; }
        public DbSet<AlertaSeguridad> AlertasSeguridad { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Usuario>()
                .ToTable("Usuarios", schema: "seguridad");

            modelBuilder.Entity<MenuItem>()
                .ToTable("Menus", schema: "seguridad");

            modelBuilder.Entity<ModuloSistema>()
                .ToTable("ModulosSistema", schema: "seguridad");

            modelBuilder.Entity<LogAcceso>()
                .ToTable("LogAccesos", schema: "seguridad");

            modelBuilder.Entity<AlertaSeguridad>()
                .ToTable("AlertasSeguridad", schema: "seguridad");
        }
    }
}
