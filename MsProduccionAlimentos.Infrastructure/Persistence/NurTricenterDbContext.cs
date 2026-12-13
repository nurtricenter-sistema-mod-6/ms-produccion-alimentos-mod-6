using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.ReadModels;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.ValueObjects;
using MsProduccionAlimentos.Infrastructure.Inbox;
using MsProduccionAlimentos.Infrastructure.Outbox;

namespace MsProduccionAlimentos.Infrastructure.Persistence;

public class NurTricenterDbContext : DbContext
{
    private readonly TimeProvider _reloj;

    public NurTricenterDbContext(DbContextOptions<NurTricenterDbContext> options, TimeProvider reloj) : base(options)
    {
        _reloj = reloj;
    }

    // D8: las fechas de auditoría se fijan aquí, nunca en el handler.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Auditoria.Aplicar(ChangeTracker, _reloj);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Auditoria.Aplicar(ChangeTracker, _reloj);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public DbSet<OrdenProduccion> OrdenesProd => Set<OrdenProduccion>();
    public DbSet<Paquete> Paquetes => Set<Paquete>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<EventoProcesado> EventosProcesados => Set<EventoProcesado>();
    public DbSet<PacienteCatering> PacientesCatering => Set<PacienteCatering>();
    public DbSet<DireccionEntregaDia> DireccionesEntregaDia => Set<DireccionEntregaDia>();
    public DbSet<PlanReplica> PlanesReplica => Set<PlanReplica>();
    public DbSet<DiaPlanReplica> DiasPlanReplica => Set<DiaPlanReplica>();

    /// <summary>Una sola orden de corte por fecha. El consumidor reconoce este nombre.</summary>
    public const string IndiceOrdenCortePorFecha = "UX_OrdenesProd_Fecha_Corte";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigurarOrdenProduccion(modelBuilder);
        ConfigurarPaquete(modelBuilder);
        ConfigurarOutboxMessage(modelBuilder);
        ConfigurarIntegracion(modelBuilder);
    }

    private static void ConfigurarOrdenProduccion(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrdenProduccion>(entity =>
        {
            entity.ToTable("OrdenesProd");

            entity.HasKey(o => o.Id);
            entity.Property(o => o.Id)
                .HasConversion(id => id.Valor, guid => OrdenId.De(guid));

            // Null en la orden del corte D-1 (D6: nunca Guid.Empty).
            entity.Property(o => o.EncargadoCocinaId);

            entity.Property(o => o.Origen)
                .HasConversion(o => o == OrigenOrden.Corte ? "CORTE" : "MANUAL", s => s == "CORTE" ? OrigenOrden.Corte : OrigenOrden.Manual)
                .HasMaxLength(10)
                .HasDefaultValue(OrigenOrden.Manual)
                .HasSentinel(OrigenOrden.Manual)
                .IsRequired();

            entity.HasIndex(o => o.Fecha)
                .IsUnique()
                .HasFilter("[Origen] = 'CORTE'")
                .HasDatabaseName(IndiceOrdenCortePorFecha);

            entity.Property(o => o.LoteProduccion)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(o => o.Estado)
                .HasConversion<string>()
                .HasMaxLength(30)
                .IsRequired();

            entity.Property(o => o.Fecha)
                .IsRequired();

            Auditoria.Configurar(entity);

            entity.OwnsMany(o => o.Items, item =>
            {
                item.ToTable("OrdenItems");

                item.HasKey(i => i.Id);
                item.Property(i => i.Id)
                    .HasConversion(id => id.Valor, guid => ItemOrdenId.De(guid));

                item.Property(i => i.RecetaId).IsRequired();
                item.Property(i => i.CantidadRequerida).IsRequired();
                item.Property(i => i.CantidadPreparada).IsRequired();
                Auditoria.Configurar(item);

                item.WithOwner().HasForeignKey("OrdenProduccionId");
            });

            entity.Navigation(o => o.Items)
                .HasField("_items")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }

    private static void ConfigurarPaquete(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Paquete>(entity =>
        {
            entity.ToTable("Paquetes");

            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id)
                .HasConversion(id => id.Valor, guid => PaqueteId.De(guid));

            entity.Property(p => p.PacienteId).IsRequired();

            entity.Property(p => p.OrdenId)
                .HasConversion(id => id.Valor, guid => OrdenId.De(guid))
                .IsRequired();

            entity.Property(p => p.Fecha).IsRequired();
            Auditoria.Configurar(entity);

            entity.Property(p => p.Estado)
                .HasConversion<string>()
                .HasMaxLength(30)
                .IsRequired();

            entity.OwnsOne(p => p.Etiqueta, etiqueta =>
            {
                etiqueta.Property(e => e.NombrePaciente)
                    .HasColumnName("Etiqueta_NombrePaciente")
                    .HasMaxLength(200);
                etiqueta.Property(e => e.DireccionEntrega)
                    .HasColumnName("Etiqueta_DireccionEntrega")
                    .HasMaxLength(300);
                etiqueta.Property(e => e.NumeroId)
                    .HasColumnName("Etiqueta_NumeroId")
                    .HasMaxLength(50);
                // null = dato pendiente; las banderas se derivan, no se guardan.
                etiqueta.Ignore(e => e.DireccionPendiente);
                etiqueta.Ignore(e => e.DatosPacientePendientes);
            });

            // La etiqueta siempre existe aunque todos sus datos estén pendientes.
            entity.Navigation(p => p.Etiqueta).IsRequired();

            entity.OwnsMany(p => p.Porciones, porcion =>
            {
                porcion.ToTable("Porciones");

                porcion.HasKey(p => p.Id);
                porcion.Property(p => p.Id)
                    .HasConversion(id => id.Valor, guid => PorcionId.De(guid));

                porcion.Property(p => p.RecetaId).IsRequired();
                porcion.Property(p => p.Cantidad).HasPrecision(10, 2).IsRequired();
                porcion.Property(p => p.EstaEnvasada).IsRequired();
                Auditoria.Configurar(porcion);

                porcion.WithOwner().HasForeignKey("PaqueteId");
            });

            entity.Navigation(p => p.Porciones)
                .HasField("_porciones")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }

    private static void ConfigurarOutboxMessage(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");

            entity.HasKey(m => m.Id);
            entity.Property(m => m.Tipo).IsRequired().HasMaxLength(200);
            entity.Property(m => m.RoutingKey).IsRequired().HasMaxLength(200);
            entity.Property(m => m.Payload).IsRequired();
            entity.Property(m => m.OcurridoEn).IsRequired();
            entity.Property(m => m.Intentos).HasDefaultValue(0).IsRequired();
            entity.Property(m => m.UltimoError).HasMaxLength(500);
            entity.Property(m => m.CorrelationId).HasMaxLength(64);
            // Pendientes = ProcesadoEn y FallidoEn nulos, en orden de OcurridoEn (ProcesadorOutbox).
            entity.HasIndex(m => new { m.ProcesadoEn, m.FallidoEn, m.OcurridoEn });
        });
    }

    // Inbox del consumidor RabbitMQ y réplica local de datos de catering (read model).
    private static void ConfigurarIntegracion(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EventoProcesado>(entity =>
        {
            entity.ToTable("EventosProcesados");
            entity.HasKey(e => e.MessageId);
            entity.Property(e => e.MessageId).HasMaxLength(100);
            entity.Property(e => e.RoutingKey).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Payload).IsRequired();
            entity.Property(e => e.RecibidoEn).IsRequired();
        });

        modelBuilder.Entity<PacienteCatering>(entity =>
        {
            entity.ToTable("PacientesCatering");
            entity.HasKey(p => p.PacienteId);
            entity.Property(p => p.Nombre).HasMaxLength(200);
            entity.Property(p => p.NroIdentificacion).HasMaxLength(30);
            entity.Property(p => p.Direccion).HasMaxLength(300);
            entity.Property(p => p.Referencia).HasMaxLength(300);
            entity.Property(p => p.Zona).HasMaxLength(100);
            entity.Property(p => p.Latitud).HasPrecision(9, 6);
            entity.Property(p => p.Longitud).HasPrecision(9, 6);
        });

        modelBuilder.Entity<PlanReplica>(entity =>
        {
            entity.ToTable("PlanesReplica");
            entity.HasKey(p => p.PlanId);
            entity.Property(p => p.PlanId).ValueGeneratedNever();
            entity.HasIndex(p => p.PacienteId);
            entity.HasMany(p => p.Dias).WithOne().HasForeignKey(d => d.PlanId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DiaPlanReplica>(entity =>
        {
            entity.ToTable("DiasPlanReplica");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).ValueGeneratedNever();
            entity.HasIndex(d => new { d.PlanId, d.Fecha });
            entity.HasMany(d => d.Recetas).WithOne().HasForeignKey(r => r.DiaId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RecetaDiaPlanReplica>(entity =>
        {
            entity.ToTable("RecetasDiaPlanReplica");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).ValueGeneratedNever();
            entity.Property(r => r.TipoComida).IsRequired().HasMaxLength(50);
            entity.Property(r => r.Nombre).IsRequired().HasMaxLength(200);
            entity.Property(r => r.Cantidad).HasPrecision(10, 2);
            entity.Property(r => r.Unidad).HasMaxLength(30);
        });

        modelBuilder.Entity<DireccionEntregaDia>(entity =>
        {
            entity.ToTable("DireccionesEntregaDia");
            entity.HasKey(d => new { d.PacienteId, d.Fecha });
            entity.Property(d => d.Direccion).IsRequired().HasMaxLength(300);
            entity.Property(d => d.Referencia).HasMaxLength(300);
            entity.Property(d => d.Zona).HasMaxLength(100);
            entity.Property(d => d.Latitud).HasPrecision(9, 6);
            entity.Property(d => d.Longitud).HasPrecision(9, 6);
        });
    }
}
