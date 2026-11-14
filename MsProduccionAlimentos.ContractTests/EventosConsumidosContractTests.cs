using Microsoft.Extensions.Logging.Abstractions;
using MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.ValueObjects;
using Xunit;

namespace MsProduccionAlimentos.ContractTests;

// REGLAS-MINIMAS K4: un test de contrato por evento consumido con efecto. Cada payload copia la
// forma que publica el productor (ESTADO-IMPLEMENTACION §5 y §5.1):
// - ms-catering: luis/Repo-ms-catering/src/catering/infrastructure/messaging/eventos_integracion.py (snake_case)
// - ms-plan-nutricional: .../plan_nutricional/infrastructure/messaging/eventos_integracion.py, _actualizado (snake_case)
// - ms-contratos: ServicioContratadoIntegrationEvent y ContratoAnuladoIntegrationEvent (camelCase, enums como texto)
public class EventosConsumidosContractTests
{
    private static readonly Guid PacienteId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ContratoId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid PlanId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid RecetaId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private readonly ReplicaCateringEnMemoria _catering = new();
    private readonly ReplicaPlanesEnMemoria _planes = new();
    private readonly RepositoriosEnMemoria _repos = new();

    [Fact]
    public async Task CalendarioCreado_PayloadDeCatering_GuardaDireccionPorDefecto()
    {
        // Arrange
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteId}}", "contrato_id": "{{ContratoId}}",
              "plan_nutricional_id": null, "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28", "total_dias": 15,
              "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": "Casa azul", "zona": "Norte", "latitud": -17.7612, "longitud": -63.1825 } }
            """;
        var manejador = new CalendarioCreadoManejador(_catering, NullLogger<CalendarioCreadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var paciente = _catering.Pacientes[PacienteId];
        Assert.Equal("Av. Busch 100", paciente.Direccion);
        Assert.Equal(-17.7612m, paciente.Latitud);
    }

    [Fact]
    public async Task CalendarioCreado_PayloadDeCateringConDireccionPendiente_NoGuardaLaDireccion()
    {
        // Arrange
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteId}}", "contrato_id": "{{ContratoId}}",
              "plan_nutricional_id": null, "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28", "total_dias": 15,
              "direccion_entrega": { "direccion": "Por definir", "referencia": null, "zona": null, "latitud": null, "longitud": null },
              "direccion_pendiente": true }
            """;
        var manejador = new CalendarioCreadoManejador(_catering, NullLogger<CalendarioCreadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var paciente = _catering.Pacientes[PacienteId];
        Assert.Null(paciente.Direccion);
    }

    [Fact]
    public async Task CalendarioCreado_ConContratoId_GuardaElContratoEnLaReplica()
    {
        // Arrange
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteId}}", "contrato_id": "{{ContratoId}}",
              "plan_nutricional_id": null, "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28", "total_dias": 15,
              "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": null, "zona": "Norte", "latitud": null, "longitud": null } }
            """;
        var manejador = new CalendarioCreadoManejador(_catering, NullLogger<CalendarioCreadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        Assert.Equal(ContratoId, _catering.Pacientes[PacienteId].ContratoCateringId);
    }

    [Fact]
    public async Task CalendarioCreado_SinContratoId_ConservaElContratoDeLaReplica()
    {
        // Arrange
        _catering.Pacientes[PacienteId] = new PacienteCatering { PacienteId = PacienteId, ContratoCateringId = ContratoId };
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteId}}", "contrato_id": null,
              "plan_nutricional_id": null, "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28", "total_dias": 15,
              "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": null, "zona": "Norte", "latitud": null, "longitud": null } }
            """;
        var manejador = new CalendarioCreadoManejador(_catering, NullLogger<CalendarioCreadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        Assert.Equal(ContratoId, _catering.Pacientes[PacienteId].ContratoCateringId);
    }

    [Fact]
    public async Task ServicioContratado_PayloadDeContratos_GuardaContratoNombreYCi()
    {
        // Arrange
        var payload = $$"""
            { "contratoId": "{{ContratoId}}", "pacienteId": "{{PacienteId}}", "pacienteNombre": "Ana García",
              "nroIdentificacion": "87654321", "tipoServicio": "CATERING", "duracionDias": 15, "fechaInicio": "2026-11-14" }
            """;
        var manejador = new ServicioContratadoManejador(_catering, NullLogger<ServicioContratadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var paciente = _catering.Pacientes[PacienteId];
        Assert.Equal(ContratoId, paciente.ContratoCateringId);
        Assert.Equal("Ana García", paciente.Nombre);
        Assert.Equal("87654321", paciente.NroIdentificacion);
    }

    [Fact]
    public async Task DireccionEntregaCambiada_PayloadDeCatering_GuardaDireccionDelDia()
    {
        // Arrange
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "entrega_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteId}}",
              "fecha_entrega": "2026-11-14", "origen": "PACIENTE", "nombre_direccion_habitual": null,
              "direccion_anterior": { "direccion": "Por definir", "referencia": null, "zona": null, "latitud": null, "longitud": null },
              "direccion_nueva": { "direccion": "Calle Sucre 45", "referencia": null, "zona": "Centro", "latitud": -17.78, "longitud": -63.18 } }
            """;
        var manejador = new DireccionEntregaCambiadaManejador(_catering, _repos, NullLogger<DireccionEntregaCambiadaManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var dia = _catering.Dias[(PacienteId, new DateOnly(2026, 11, 14))];
        Assert.Equal("Calle Sucre 45", dia.Direccion);
    }

    [Fact]
    public async Task PlanNutricionalActualizado_PayloadDelPlan_ReplicaDiasYRecetasConCantidadTexto()
    {
        // Arrange
        var payload = $$"""
            { "plan_id": "{{PlanId}}", "paciente_id": "{{PacienteId}}", "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28",
              "estado": "ACTIVO",
              "dias": [ { "numero_dia": 1, "fecha": "2026-11-14", "tiempos_comida": [
                { "tipo": "DESAYUNO", "recetas": [
                  { "receta_id": "{{RecetaId}}", "nombre": "Avena", "instrucciones": "Cocer 5 min", "cantidad": "1.50", "unidad": "taza" } ] } ] } ] }
            """;
        var manejador = new PlanNutricionalActualizadoManejador(_planes, NullLogger<PlanNutricionalActualizadoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var dia = Assert.Single(_planes.Planes[PlanId].Dias);
        Assert.Equal(new DateOnly(2026, 11, 14), dia.Fecha);
        var receta = Assert.Single(dia.Recetas);
        Assert.Equal(1.50m, receta.Cantidad);
        Assert.Equal("DESAYUNO", receta.TipoComida);
    }

    // T30: la cantidad en texto usa solo el punto decimal (cultura invariante). Un separador de
    // miles no se acepta: "1,50" se leía como 150. Es una violación de contrato (M3 ⇒ DLQ).
    [Theory]
    [InlineData("1,50")]
    [InlineData("1,500.00")]
    public async Task PlanNutricionalActualizado_CantidadConSeparadorDeMiles_IncumpleElContrato(string cantidad)
    {
        // Arrange
        var payload = $$"""
            { "plan_id": "{{PlanId}}", "paciente_id": "{{PacienteId}}", "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28",
              "estado": "ACTIVO",
              "dias": [ { "numero_dia": 1, "fecha": "2026-11-14", "tiempos_comida": [
                { "tipo": "DESAYUNO", "recetas": [
                  { "receta_id": "{{RecetaId}}", "nombre": "Avena", "cantidad": "{{cantidad}}", "unidad": "taza" } ] } ] } ] }
            """;
        var manejador = new PlanNutricionalActualizadoManejador(_planes, NullLogger<PlanNutricionalActualizadoManejador>.Instance);

        // Act
        var ex = await Record.ExceptionAsync(() => manejador.ManejarAsync(payload, CancellationToken.None));

        // Assert
        Assert.IsType<FormatException>(ex);
        Assert.Empty(_planes.Planes);
    }

    [Fact]
    public async Task EntregasDelDiaConfirmadas_PayloadDeCatering_GeneraOrdenDeCorte()
    {
        // Arrange
        var payload = $$"""
            { "fecha_entrega": "2026-11-14", "entregas": [
              { "entrega_id": "{{Guid.NewGuid()}}", "calendario_id": "{{Guid.NewGuid()}}", "contrato_id": "{{ContratoId}}",
                "paciente_id": "{{PacienteId}}", "plan_nutricional_id": null, "numero_dia": 1,
                "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": null, "zona": "Norte", "latitud": -17.76, "longitud": -63.17 },
                "direccion_pendiente": false } ] }
            """;
        var manejador = new EntregasDelDiaConfirmadasManejador(_repos, _repos, _catering, _planes, NullLogger<EntregasDelDiaConfirmadasManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var orden = Assert.Single(_repos.Ordenes);
        Assert.Equal(OrigenOrden.Corte, orden.Origen);
        Assert.Equal(new DateOnly(2026, 11, 14), orden.Fecha);
        Assert.Single(_repos.Paquetes);
    }

    [Fact]
    public async Task EntregasDelDiaConfirmadas_ConContratoId_GuardaElContratoEnLaReplica()
    {
        // Arrange
        var payload = $$"""
            { "fecha_entrega": "2026-11-14", "entregas": [
              { "entrega_id": "{{Guid.NewGuid()}}", "calendario_id": "{{Guid.NewGuid()}}", "contrato_id": "{{ContratoId}}",
                "paciente_id": "{{PacienteId}}", "plan_nutricional_id": null, "numero_dia": 1,
                "direccion_entrega": null, "direccion_pendiente": true } ] }
            """;
        var manejador = new EntregasDelDiaConfirmadasManejador(_repos, _repos, _catering, _planes, NullLogger<EntregasDelDiaConfirmadasManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        Assert.Equal(ContratoId, _catering.Pacientes[PacienteId].ContratoCateringId);
    }

    [Fact]
    public async Task EntregasDelDiaConfirmadas_EnCamelCase_TambienSeAcepta()
    {
        // Arrange
        var payload = $$"""
            { "fechaEntrega": "2026-11-14", "entregas": [
              { "entregaId": "{{Guid.NewGuid()}}", "pacienteId": "{{PacienteId}}", "planNutricionalId": null, "numeroDia": 1,
                "direccionEntrega": null, "direccionPendiente": true } ] }
            """;
        var manejador = new EntregasDelDiaConfirmadasManejador(_repos, _repos, _catering, _planes, NullLogger<EntregasDelDiaConfirmadasManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        var paquete = Assert.Single(_repos.Paquetes);
        Assert.True(paquete.Etiqueta.DireccionPendiente);
    }

    [Fact]
    public async Task ContratoAnulado_PayloadDeContratos_BorraLaReplicaDelContrato()
    {
        // Arrange
        _catering.Pacientes[PacienteId] = new PacienteCatering
        {
            PacienteId = PacienteId, ContratoCateringId = ContratoId, Nombre = "Ana García", NroIdentificacion = "87654321",
        };
        var payload = $$"""
            { "contratoId": "{{ContratoId}}", "pacienteId": "{{PacienteId}}", "tipoServicio": "CATERING",
              "motivoCodigo": "TIMEOUT", "motivo": "El calendario no respondió a tiempo", "fechaAnulacion": "2026-11-12T10:10:00+00:00" }
            """;
        var manejador = new ContratoAnuladoManejador(_catering, NullLogger<ContratoAnuladoManejador>.Instance);

        // Act
        await manejador.ManejarAsync(payload, CancellationToken.None);

        // Assert
        Assert.Null(_catering.Pacientes[PacienteId].ContratoCateringId);
    }

    private sealed class ReplicaCateringEnMemoria : IReplicaCateringStore
    {
        public Dictionary<Guid, PacienteCatering> Pacientes { get; } = new();
        public Dictionary<(Guid, DateOnly), DireccionEntregaDia> Dias { get; } = new();

        public Task<PacienteCatering?> ObtenerPacienteAsync(Guid pacienteId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pacientes.GetValueOrDefault(pacienteId));

        public void AgregarPaciente(PacienteCatering paciente) => Pacientes[paciente.PacienteId] = paciente;

        public Task<DireccionEntregaDia?> ObtenerDireccionDiaAsync(Guid pacienteId, DateOnly fecha, CancellationToken cancellationToken = default) =>
            Task.FromResult(Dias.GetValueOrDefault((pacienteId, fecha)));

        public void AgregarDireccionDia(DireccionEntregaDia direccion) => Dias[(direccion.PacienteId, direccion.Fecha)] = direccion;
    }

    private sealed class ReplicaPlanesEnMemoria : IReplicaPlanesStore
    {
        public Dictionary<Guid, PlanReplica> Planes { get; } = new();

        public Task ReemplazarPlanAsync(PlanReplica plan, CancellationToken cancellationToken = default)
        {
            Planes[plan.PlanId] = plan;
            return Task.CompletedTask;
        }

        public Task<DiaPlanReplica?> ObtenerDiaAsync(Guid planId, DateOnly fecha, int numeroDia, CancellationToken cancellationToken = default) =>
            Task.FromResult(Planes.GetValueOrDefault(planId)?.Dias.FirstOrDefault(d => d.Fecha == fecha));
    }

    private sealed class RepositoriosEnMemoria : IOrdenRepository, IPaqueteRepository
    {
        public List<OrdenProduccion> Ordenes { get; } = new();
        public List<Paquete> Paquetes { get; } = new();

        public Task Agregar(OrdenProduccion orden) { Ordenes.Add(orden); return Task.CompletedTask; }
        public Task<OrdenProduccion?> ObtenerPorId(OrdenId id) => Task.FromResult(Ordenes.FirstOrDefault(o => o.Id == id));
        public Task<List<OrdenProduccion>> ObtenerTodos() => Task.FromResult(Ordenes.ToList());
        public Task<bool> ExisteOrdenDeCorteAsync(DateOnly fecha, CancellationToken cancellationToken = default) =>
            Task.FromResult(Ordenes.Any(o => o.Origen == OrigenOrden.Corte && o.Fecha == fecha));

        public Task Agregar(Paquete paquete) { Paquetes.Add(paquete); return Task.CompletedTask; }
        public Task<Paquete?> ObtenerPorId(PaqueteId id) => Task.FromResult(Paquetes.FirstOrDefault(p => p.Id == id));
        public Task<List<Paquete>> ObtenerPorPacienteYFechaAsync(Guid pacienteId, DateOnly fecha, CancellationToken cancellationToken = default) =>
            Task.FromResult(Paquetes.Where(p => p.PacienteId == pacienteId && p.Fecha == fecha).ToList());
    }
}
