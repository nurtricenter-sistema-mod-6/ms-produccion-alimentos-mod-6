using Microsoft.EntityFrameworkCore;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;

namespace MsProduccionAlimentos.Infrastructure.Persistence;

public sealed class ReplicaPlanesStore : IReplicaPlanesStore
{
    private readonly NurTricenterDbContext _context;

    public ReplicaPlanesStore(NurTricenterDbContext context)
    {
        _context = context;
    }

    public async Task ReemplazarPlanAsync(PlanReplica plan, CancellationToken cancellationToken = default)
    {
        var existente = await _context.PlanesReplica
            .Include(p => p.Dias).ThenInclude(d => d.Recetas)
            .FirstOrDefaultAsync(p => p.PlanId == plan.PlanId, cancellationToken);

        if (existente is null)
        {
            _context.PlanesReplica.Add(plan);
            return;
        }

        // Foto completa: se borran los días y recetas anteriores y se agregan los nuevos (ids nuevos).
        existente.PacienteId = plan.PacienteId;
        _context.RemoveRange(existente.Dias.SelectMany(d => d.Recetas));
        _context.RemoveRange(existente.Dias);
        foreach (var dia in plan.Dias)
        {
            dia.PlanId = existente.PlanId;
            _context.DiasPlanReplica.Add(dia);
        }
    }

    public async Task<DiaPlanReplica?> ObtenerDiaAsync(Guid planId, DateOnly fecha, int numeroDia, CancellationToken cancellationToken = default)
    {
        var dias = _context.DiasPlanReplica.AsNoTracking().Include(d => d.Recetas).Where(d => d.PlanId == planId);

        return await dias.FirstOrDefaultAsync(d => d.Fecha == fecha, cancellationToken)
            ?? await dias.FirstOrDefaultAsync(d => d.Fecha == null && d.NumeroDia == numeroDia, cancellationToken);
    }
}
