using MediatR;
using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Application.Queries.ObtenerOrdenPorId;
using MsProduccionAlimentos.Domain.ValueObjects;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Queries;

public sealed class ObtenerOrdenPorIdQueryHandler : IRequestHandler<ObtenerOrdenPorIdQuery, OrdenDto?>
{
    private readonly NurTricenterDbContext _context;

    public ObtenerOrdenPorIdQueryHandler(NurTricenterDbContext context)
    {
        _context = context;
    }

    public async Task<OrdenDto?> Handle(ObtenerOrdenPorIdQuery request, CancellationToken cancellationToken)
    {
        // Se compara el id tipado completo, nunca .Valor.
        var ordenId = OrdenId.De(request.OrdenId);

        var fila = await _context.OrdenesProd
            .AsNoTracking()
            .Where(o => o.Id == ordenId)
            .Select(ProyeccionOrden.Fila)
            .FirstOrDefaultAsync(cancellationToken);

        return fila is null ? null : ProyeccionOrden.ADto(fila);
    }
}
