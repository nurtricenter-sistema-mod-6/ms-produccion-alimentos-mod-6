using System.Text.Json;
using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// entregas_del_dia.confirmadas (ms-catering, corte D-1, snake_case; también acepta camelCase, M7).
/// S11 (ESTADO-IMPLEMENTACION §5.1): genera la orden de producción del día (Origen CORTE) y un
/// paquete por entrega. Decisiones del plan P5:
/// - D2: una entrega sin plan o sin réplica del día da un paquete PendienteRecetas sin porciones.
///   Las demás aportan sus recetas a la orden (un item por receta con el total de porciones) y
///   al paquete (una porción por receta, con la cantidad del plan).
/// - D3: dirección pendiente o paciente sin nombre/CI en la réplica: el paquete se produce y la
///   etiqueta lo marca como pendiente; logística no lo recibe hasta resolverlo.
/// - D4: orden, paquetes, réplica e inbox se guardan en el mismo SaveChanges del consumidor
///   (excepción justificada a "un agregado por transacción", igual que desde-pedidos).
/// - D5: un solo corte por fecha. Si ya existe la orden de corte de esa fecha, no hace nada.
/// Un evento sin entregas o con fecha ilegible viola el contrato (FormatException ⇒ DLQ).
/// </summary>
public sealed class EntregasDelDiaConfirmadasManejador : IManejadorEventoIntegracion
{
    private readonly IOrdenRepository _ordenes;
    private readonly IPaqueteRepository _paquetes;
    private readonly IReplicaCateringStore _replicaCatering;
    private readonly IReplicaPlanesStore _replicaPlanes;
    private readonly ILogger<EntregasDelDiaConfirmadasManejador> _logger;

    public EntregasDelDiaConfirmadasManejador(
        IOrdenRepository ordenes,
        IPaqueteRepository paquetes,
        IReplicaCateringStore replicaCatering,
        IReplicaPlanesStore replicaPlanes,
        ILogger<EntregasDelDiaConfirmadasManejador> logger)
    {
        _ordenes = ordenes;
        _paquetes = paquetes;
        _replicaCatering = replicaCatering;
        _replicaPlanes = replicaPlanes;
        _logger = logger;
    }

    public string RoutingKey => "entregas_del_dia.confirmadas";

    public async Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var evento = PayloadJson.Leer(payloadJson);
        var fecha = PayloadJson.Fecha(evento, "fecha_entrega", "fechaEntrega");
        var entregas = PayloadJson.Lista(evento, "entregas")
            .Select(LeerEntrega)
            .ToList();
        if (entregas.Count == 0)
            throw new FormatException("El corte no trae entregas: una fecha sin entregas no se publica.");

        if (await _ordenes.ExisteOrdenDeCorteAsync(fecha, cancellationToken))
        {
            _logger.LogInformation("[Integración RabbitMQ] El corte del {Fecha} ya generó su orden; el evento se ignora (D5).", fecha);
            return;
        }

        var orden = OrdenProduccion.CrearDesdeCorte(fecha);
        var porcionesPorReceta = new Dictionary<Guid, int>();
        var paquetes = new List<Paquete>();
        var direccionesDelDia = new HashSet<Guid>();

        foreach (var entrega in entregas)
        {
            var paciente = await _replicaCatering.ObtenerPacienteAsync(entrega.PacienteId, cancellationToken);
            paciente = GuardarContrato(paciente, entrega);
            var direccion = entrega.DireccionPendiente ? null : entrega.Direccion?.Calle;
            var etiqueta = Etiqueta.CrearConPendientes(paciente?.Nombre, direccion, paciente?.NroIdentificacion);

            var dia = entrega.PlanNutricionalId is { } planId
                ? await _replicaPlanes.ObtenerDiaAsync(planId, fecha, entrega.NumeroDia, cancellationToken)
                : null;

            Paquete paquete;
            if (dia is null || dia.Recetas.Count == 0)
            {
                paquete = Paquete.ArmarPendienteRecetas(entrega.PacienteId, orden.Id, etiqueta, fecha);
                _logger.LogWarning("[Integración RabbitMQ] Entrega {EntregaId} del {Fecha} sin recetas del plan; paquete pendiente de recetas (D2).",
                    entrega.EntregaId, fecha);
            }
            else
            {
                paquete = Paquete.Armar(entrega.PacienteId, orden.Id, etiqueta, fecha);
                foreach (var receta in dia.Recetas)
                {
                    paquete.AgregarPorcion(receta.RecetaId, receta.Cantidad);
                    porcionesPorReceta[receta.RecetaId] = porcionesPorReceta.GetValueOrDefault(receta.RecetaId) + 1;
                }
            }

            paquetes.Add(paquete);

            if (direccion is not null && entrega.Direccion is { } d && direccionesDelDia.Add(entrega.PacienteId))
                await GuardarDireccionDelDiaAsync(entrega.PacienteId, fecha, d, cancellationToken);
        }

        foreach (var (recetaId, cantidad) in porcionesPorReceta)
            orden.AgregarItem(recetaId, cantidad);

        await _ordenes.Agregar(orden);
        foreach (var paquete in paquetes)
            await _paquetes.Agregar(paquete);

        _logger.LogInformation("[Integración RabbitMQ] Corte del {Fecha}: orden {OrdenId} con {Paquetes} paquetes ({Pendientes} pendientes de recetas).",
            fecha, orden.Id.Valor, paquetes.Count, paquetes.Count(p => p.Porciones.Count == 0));
    }

    // El corte trae el contrato de cada entrega de la saga (null en calendarios creados por REST):
    // queda en la réplica para que paquetes.listos lleve el contrato real y nunca Guid.Empty (D6).
    private PacienteCatering? GuardarContrato(PacienteCatering? paciente, EntregaCorte entrega)
    {
        if (entrega.ContratoId is not { } contratoId)
            return paciente;

        if (paciente is null)
        {
            paciente = new PacienteCatering { PacienteId = entrega.PacienteId };
            _replicaCatering.AgregarPaciente(paciente);
        }

        paciente.ContratoCateringId = contratoId;
        return paciente;
    }

    // La dirección vigente del día (con coordenadas) queda en la réplica para armar paquetes.listos.
    private async Task GuardarDireccionDelDiaAsync(Guid pacienteId, DateOnly fecha, DireccionCorte d, CancellationToken cancellationToken)
    {
        var dia = await _replicaCatering.ObtenerDireccionDiaAsync(pacienteId, fecha, cancellationToken);
        if (dia is null)
        {
            dia = new DireccionEntregaDia { PacienteId = pacienteId, Fecha = fecha };
            _replicaCatering.AgregarDireccionDia(dia);
        }

        dia.Direccion = d.Calle;
        dia.Referencia = d.Referencia;
        dia.Zona = d.Zona;
        dia.Latitud = d.Latitud;
        dia.Longitud = d.Longitud;
    }

    private static EntregaCorte LeerEntrega(JsonElement e)
    {
        var direccionJson = PayloadJson.Opcional(e, "direccion_entrega", "direccionEntrega");
        DireccionCorte? direccion = null;
        if (direccionJson is { } d && PayloadJson.TextoOpcional(d, "direccion") is { } calle && !string.IsNullOrWhiteSpace(calle))
        {
            direccion = new DireccionCorte(
                calle,
                PayloadJson.TextoOpcional(d, "referencia"),
                PayloadJson.TextoOpcional(d, "zona"),
                PayloadJson.Decimal(d, "latitud"),
                PayloadJson.Decimal(d, "longitud"));
        }

        return new EntregaCorte(
            PayloadJson.GuidOpcional(e, "entrega_id", "entregaId"),
            PayloadJson.Guid(e, "paciente_id", "pacienteId"),
            PayloadJson.GuidOpcional(e, "contrato_id", "contratoId"),
            PayloadJson.GuidOpcional(e, "plan_nutricional_id", "planNutricionalId"),
            PayloadJson.Entero(e, "numero_dia", "numeroDia"),
            direccion,
            PayloadJson.Booleano(e, porDefecto: false, "direccion_pendiente", "direccionPendiente") || direccion is null);
    }

    private sealed record EntregaCorte(
        Guid? EntregaId, Guid PacienteId, Guid? ContratoId, Guid? PlanNutricionalId, int NumeroDia, DireccionCorte? Direccion, bool DireccionPendiente);

    private sealed record DireccionCorte(string Calle, string? Referencia, string? Zona, decimal? Latitud, decimal? Longitud);
}
