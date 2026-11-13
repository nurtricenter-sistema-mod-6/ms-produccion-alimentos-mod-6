using MediatR;
using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Application.Queries.ListarOrdenes;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Queries;

// A2 (S9): las consultas viven en Infrastructure; Application solo declara la query y el DTO.
public sealed class ListarOrdenesQueryHandler : IRequestHandler<ListarOrdenesQuery, List<OrdenDto>>
{
    private readonly NurTricenterDbContext _context;

    public ListarOrdenesQueryHandler(NurTricenterDbContext context)
    {
        _context = context;
    }

    public async Task<List<OrdenDto>> Handle(ListarOrdenesQuery request, CancellationToken cancellationToken)
    {
        var filas = await _context.OrdenesProd
            .AsNoTracking()
            .Select(ProyeccionOrden.Fila)
            .ToListAsync(cancellationToken);

        return filas.Select(ProyeccionOrden.ADto).ToList();
    }
}
