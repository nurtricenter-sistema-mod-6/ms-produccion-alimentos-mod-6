using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MsProduccionAlimentos.Application.Configuration;

namespace MsProduccionAlimentos.Infrastructure.Persistence;

// S23: fecha de creación y de modificación de todo lo que se crea o se modifica
// (OrdenProduccion, ItemOrden, Paquete, Porcion). Son propiedades sombra datetimeoffset que fija
// la capa de persistencia con el reloj inyectado (S21), en UTC-4 (ZonaNegocio).
internal static class Auditoria
{
    public const string Creacion = "FechaCreacion";
    public const string Modificacion = "FechaModificacion";

    // Relleno de las filas existentes al aplicar la migración: la hora de la base en UTC-4.
    private const string AhoraEnBolivia = "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')";

    public static void Configurar<T>(EntityTypeBuilder<T> builder) where T : class
    {
        builder.Property<DateTimeOffset>(Creacion).HasDefaultValueSql(AhoraEnBolivia).IsRequired();
        builder.Property<DateTimeOffset>(Modificacion).HasDefaultValueSql(AhoraEnBolivia).IsRequired();
    }

    public static void Configurar<TDueno, T>(OwnedNavigationBuilder<TDueno, T> builder)
        where TDueno : class where T : class
    {
        builder.Property<DateTimeOffset>(Creacion).HasDefaultValueSql(AhoraEnBolivia).IsRequired();
        builder.Property<DateTimeOffset>(Modificacion).HasDefaultValueSql(AhoraEnBolivia).IsRequired();
    }

    public static void Aplicar(ChangeTracker changeTracker, TimeProvider reloj)
    {
        var ahora = ZonaNegocio.Ahora(reloj);
        var entradas = changeTracker.Entries().ToList();

        // Un cambio en una entidad o un objeto de valor propio (ItemOrden, Porcion, Etiqueta) es
        // un cambio de su raíz: por ejemplo, MarcarItemPreparado solo modifica el item.
        foreach (var owned in entradas.Where(e => e.Metadata.IsOwned()
                     && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var dueno = BuscarDueno(owned, entradas);
            if (dueno is { State: EntityState.Unchanged })
                dueno.Property(Modificacion).CurrentValue = ahora;
        }

        foreach (var entrada in entradas)
        {
            if (entrada.Metadata.FindProperty(Creacion) is null)
                continue;

            switch (entrada.State)
            {
                case EntityState.Added:
                    entrada.Property(Creacion).CurrentValue = ahora;
                    entrada.Property(Modificacion).CurrentValue = ahora;
                    break;
                case EntityState.Modified:
                    entrada.Property(Creacion).IsModified = false;
                    entrada.Property(Modificacion).CurrentValue = ahora;
                    break;
            }
        }
    }

    // Sube por la cadena de ownership hasta la primera entidad auditada que no es propia.
    private static EntityEntry? BuscarDueno(EntityEntry owned, IReadOnlyList<EntityEntry> entradas)
    {
        var actual = owned;
        while (actual.Metadata.FindOwnership() is { } ownership)
        {
            var clave = ownership.Properties.Select(p => actual.Property(p.Name).CurrentValue).ToArray();
            var dueno = entradas.FirstOrDefault(e => e.Metadata == ownership.PrincipalEntityType
                && ownership.PrincipalKey.Properties.Select(p => e.Property(p.Name).CurrentValue).SequenceEqual(clave));
            if (dueno is null)
                return null;
            if (!dueno.Metadata.IsOwned() && dueno.Metadata.FindProperty(Modificacion) is not null)
                return dueno;
            actual = dueno;
        }

        return null;
    }
}
