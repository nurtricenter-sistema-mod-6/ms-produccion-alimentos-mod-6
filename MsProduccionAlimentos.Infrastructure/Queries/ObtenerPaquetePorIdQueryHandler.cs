using MediatR;
using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Application.Queries.ObtenerPaquetePorId;
using MsProduccionAlimentos.Domain.ValueObjects;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Queries;

public sealed class ObtenerPaquetePorIdQueryHandler : IRequestHandler<ObtenerPaquetePorIdQuery, PaqueteDto?>
{
    private readonly NurTricenterDbContext _context;

    public ObtenerPaquetePorIdQueryHandler(NurTricenterDbContext context)
    {
        _context = context;
    }

    public async Task<PaqueteDto?> Handle(ObtenerPaquetePorIdQuery request, CancellationToken cancellationToken)
    {
        // Se compara el id tipado completo, nunca .Valor.
        var paqueteId = PaqueteId.De(request.PaqueteId);

        var fila = await _context.Paquetes
            .AsNoTracking()
            .Where(p => p.Id == paqueteId)
            .Select(ProyeccionPaquete.Fila)
            .FirstOrDefaultAsync(cancellationToken);

        return fila is null ? null : ProyeccionPaquete.ADto(fila);
    }
}
