using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// plan_nutricional.actualizado (ms-plan-nutricional, snake_case): reemplaza la réplica del plan
/// (plan → días → recetas) con la foto completa del evento. El corte D-1 la usa para resolver las
/// recetas de cada entrega (S11). No reescribe órdenes ya generadas (D2).
/// </summary>
public sealed class PlanNutricionalActualizadoManejador : IManejadorEventoIntegracion
{
    private readonly IReplicaPlanesStore _planes;
    private readonly ILogger<PlanNutricionalActualizadoManejador> _logger;

    public PlanNutricionalActualizadoManejador(IReplicaPlanesStore planes, ILogger<PlanNutricionalActualizadoManejador> logger)
    {
        _planes = planes;
        _logger = logger;
    }

    public string RoutingKey => "plan_nutricional.actualizado";

    public async Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var evento = PayloadJson.Leer(payloadJson);
        var plan = new PlanReplica
        {
            PlanId = PayloadJson.Guid(evento, "plan_id", "planId"),
            PacienteId = PayloadJson.Guid(evento, "paciente_id", "pacienteId"),
        };

        foreach (var diaJson in PayloadJson.Lista(evento, "dias"))
        {
            var dia = new DiaPlanReplica
            {
                Id = Guid.NewGuid(),
                PlanId = plan.PlanId,
                NumeroDia = PayloadJson.Entero(diaJson, "numero_dia", "numeroDia"),
                Fecha = PayloadJson.FechaOpcional(diaJson, "fecha"),
            };

            foreach (var tiempo in PayloadJson.Lista(diaJson, "tiempos_comida", "tiemposComida"))
            {
                var tipo = PayloadJson.Texto(tiempo, "tipo");
                foreach (var receta in PayloadJson.Lista(tiempo, "recetas"))
                {
                    var cantidad = PayloadJson.Decimal(receta, "cantidad")
                        ?? throw new FormatException("Falta el campo 'cantidad' en la receta.");
                    if (cantidad <= 0)
                        throw new FormatException("La cantidad de la receta debe ser mayor a cero.");

                    dia.Recetas.Add(new RecetaDiaPlanReplica
                    {
                        Id = Guid.NewGuid(),
                        DiaId = dia.Id,
                        TipoComida = tipo,
                        RecetaId = PayloadJson.Guid(receta, "receta_id", "recetaId"),
                        Nombre = PayloadJson.Texto(receta, "nombre"),
                        Cantidad = cantidad,
                        Unidad = PayloadJson.TextoOpcional(receta, "unidad"),
                    });
                }
            }

            plan.Dias.Add(dia);
        }

        await _planes.ReemplazarPlanAsync(plan, cancellationToken);

        _logger.LogInformation("[Integración RabbitMQ] Réplica del plan {PlanId} del paciente {PacienteId} actualizada ({Dias} días).",
            plan.PlanId, plan.PacienteId, plan.Dias.Count);
    }
}
