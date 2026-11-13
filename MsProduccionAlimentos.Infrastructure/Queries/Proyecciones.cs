using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.Configuration;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Queries;

// Proyecciones de lectura compartidas por las consultas: la parte traducible a SQL (Fila) y
// la conversión final a DTO en memoria (ADto), que devuelve las fechas en UTC-4 (S23).
internal static class ProyeccionOrden
{
    internal sealed record FilaOrden(
        Guid Id, DateOnly Fecha, string Estado, string LoteProduccion, int TotalItems, int ItemsCompletos,
        DateTimeOffset FechaCreacion, DateTimeOffset FechaModificacion);

    public static readonly Expression<Func<OrdenProduccion, FilaOrden>> Fila = o => new FilaOrden(
        o.Id.Valor,
        o.Fecha,
        o.Estado.ToString(),
        o.LoteProduccion,
        o.Items.Count,
        o.Items.Count(i => i.CantidadPreparada >= i.CantidadRequerida),
        EF.Property<DateTimeOffset>(o, Auditoria.Creacion),
        EF.Property<DateTimeOffset>(o, Auditoria.Modificacion));

    public static OrdenDto ADto(FilaOrden f) =>
        new(f.Id, f.Fecha, f.Estado, f.LoteProduccion, f.TotalItems, f.ItemsCompletos,
            ZonaNegocio.EnZona(f.FechaCreacion), ZonaNegocio.EnZona(f.FechaModificacion));
}

internal static class ProyeccionPaquete
{
    internal sealed record FilaPaquete(
        Guid Id, Guid PacienteId, Guid OrdenId, DateOnly Fecha, string Estado, string? NombrePaciente, string? DireccionEntrega, string? NumeroId, int TotalPorciones,
        DateTimeOffset FechaCreacion, DateTimeOffset FechaModificacion);

    public static readonly Expression<Func<Paquete, FilaPaquete>> Fila = p => new FilaPaquete(
        p.Id.Valor,
        p.PacienteId,
        p.OrdenId.Valor,
        p.Fecha,
        p.Estado.ToString(),
        p.Etiqueta.NombrePaciente,
        p.Etiqueta.DireccionEntrega,
        p.Etiqueta.NumeroId,
        p.Porciones.Count,
        EF.Property<DateTimeOffset>(p, Auditoria.Creacion),
        EF.Property<DateTimeOffset>(p, Auditoria.Modificacion));

    public static PaqueteDto ADto(FilaPaquete f) =>
        new(f.Id, f.PacienteId, f.OrdenId, f.Fecha, f.Estado, f.NombrePaciente,
            f.DireccionEntrega is null, f.NombrePaciente is null || f.NumeroId is null, f.TotalPorciones,
            ZonaNegocio.EnZona(f.FechaCreacion), ZonaNegocio.EnZona(f.FechaModificacion));
}
