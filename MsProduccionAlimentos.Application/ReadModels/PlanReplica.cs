namespace MsProduccionAlimentos.Application.ReadModels;

/// <summary>
/// Réplica local (read model) del plan nutricional, armada solo con plan_nutricional.actualizado
/// (ms-plan-nutricional, event-carried state transfer): plan → días → recetas. Cada evento
/// reemplaza la foto completa. El corte D-1 (S11) resuelve con ella las recetas de cada entrega.
/// </summary>
public class PlanReplica
{
    public Guid PlanId { get; set; }
    public Guid PacienteId { get; set; }
    public List<DiaPlanReplica> Dias { get; set; } = new();
}

public class DiaPlanReplica
{
    public Guid Id { get; set; }
    public Guid PlanId { get; set; }
    public int NumeroDia { get; set; }
    public DateOnly? Fecha { get; set; }
    public List<RecetaDiaPlanReplica> Recetas { get; set; } = new();
}

public class RecetaDiaPlanReplica
{
    public Guid Id { get; set; }
    public Guid DiaId { get; set; }
    public string TipoComida { get; set; } = string.Empty;
    public Guid RecetaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public string? Unidad { get; set; }
}
