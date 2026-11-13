using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Infrastructure.Messaging;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Integracion;

// S11 (corte D-1), S22 (contrato.anulado) y la réplica de planes, de punta a punta por el
// procesador del consumidor: inbox en la misma transacción (M5), DLQ (M3) e idempotencia (D5).
[Collection(ColeccionApi.Nombre)]
public class CorteIntegrationTests : IAsyncLifetime
{
    private static readonly Guid PacienteConPlan = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid PacienteSinPlan = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid PlanId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid ContratoId = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid RecetaDesayuno = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid RecetaAlmuerzo = Guid.Parse("dddddddd-0000-0000-0000-000000000002");

    private readonly OrdenesApiFactory _factory;

    public CorteIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Corte_ConPlanReplicado_GeneraOrdenCorteConItemsYPorcionesDelPlan()
    {
        // Arrange
        await PrepararReplicasAsync();

        // Act
        var resultado = await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var orden = Assert.Single(await context.OrdenesProd.ToListAsync());
        Assert.Equal(OrigenOrden.Corte, orden.Origen);
        Assert.Equal(new DateOnly(2026, 11, 14), orden.Fecha);
        Assert.Equal(2, orden.Items.Count);
        Assert.All(orden.Items, i => Assert.Equal(1, i.CantidadRequerida));
        var paquete = Assert.Single(await context.Paquetes.Where(p => p.PacienteId == PacienteConPlan).ToListAsync());
        Assert.Equal(EstadoPaquete.EnPreparacion, paquete.Estado);
        Assert.Equal(new[] { 1.50m, 2.00m }, paquete.Porciones.Select(p => p.Cantidad).OrderBy(c => c).ToArray());
        Assert.Equal("Ana García", paquete.Etiqueta.NombrePaciente);
        Assert.Equal("Av. Busch 100", paquete.Etiqueta.DireccionEntrega);
        Assert.True(await context.EventosProcesados.AnyAsync(e => e.MessageId == "corte-1"));
        scope.Dispose();
    }

    [Fact]
    public async Task Corte_EntregaSinPlanYDireccionPendiente_ProducePaquetePendienteSinInventarDatos()
    {
        // Arrange
        await PrepararReplicasAsync();

        // Act
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");

        // Assert
        using var context = Contexto(out var scope);
        var paquete = Assert.Single(await context.Paquetes.Where(p => p.PacienteId == PacienteSinPlan).ToListAsync());
        Assert.Equal(EstadoPaquete.PendienteRecetas, paquete.Estado);
        Assert.Empty(paquete.Porciones);
        Assert.True(paquete.Etiqueta.DireccionPendiente);
        Assert.True(paquete.Etiqueta.DatosPacientePendientes);
        Assert.Null(paquete.Etiqueta.DireccionEntrega);
        scope.Dispose();
    }

    [Fact]
    public async Task Corte_MismoMensajeReentregado_NoDuplicaLaOrden()
    {
        // Arrange
        await PrepararReplicasAsync();
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");

        // Act
        var resultado = await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1", reentregado: true);

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        Assert.Equal(1, await context.OrdenesProd.CountAsync());
        Assert.Equal(2, await context.Paquetes.CountAsync());
        scope.Dispose();
    }

    [Fact]
    public async Task Corte_OtroMensajeDeLaMismaFecha_NoDuplicaLaOrdenYSeConfirma()
    {
        // Arrange
        await PrepararReplicasAsync();
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");

        // Act
        var resultado = await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-2");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        Assert.Equal(1, await context.OrdenesProd.CountAsync());
        Assert.True(await context.EventosProcesados.AnyAsync(e => e.MessageId == "corte-2"));
        scope.Dispose();
    }

    [Fact]
    public async Task IndiceUnico_DosOrdenesDeCorteMismaFecha_LoRechazaConSuNombre()
    {
        // Arrange
        using var context = Contexto(out var scope);
        context.OrdenesProd.Add(MsProduccionAlimentos.Domain.Aggregates.OrdenProduccion.CrearDesdeCorte(new DateOnly(2026, 11, 14)));
        context.OrdenesProd.Add(MsProduccionAlimentos.Domain.Aggregates.OrdenProduccion.CrearDesdeCorte(new DateOnly(2026, 11, 14)));
        context.OrdenesProd.Add(MsProduccionAlimentos.Domain.Aggregates.OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-M", new DateOnly(2026, 11, 14)));

        // Act
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        // Assert
        Assert.Contains(NurTricenterDbContext.IndiceOrdenCortePorFecha, ex.InnerException?.Message);
        scope.Dispose();
    }

    [Fact]
    public async Task IndiceUnico_OrdenManualYDeCorteMismaFecha_Conviven()
    {
        // Arrange
        using var context = Contexto(out var scope);
        context.OrdenesProd.Add(MsProduccionAlimentos.Domain.Aggregates.OrdenProduccion.CrearDesdeCorte(new DateOnly(2026, 11, 14)));
        context.OrdenesProd.Add(MsProduccionAlimentos.Domain.Aggregates.OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-M", new DateOnly(2026, 11, 14)));

        // Act
        var guardadas = await context.SaveChangesAsync();

        // Assert
        Assert.Equal(2, guardadas);
        scope.Dispose();
    }

    [Fact]
    public async Task Corte_SinEntregas_VaALaDlqSinEfecto()
    {
        // Act
        var resultado = await ProcesarAsync("entregas_del_dia.confirmadas", """{ "fecha_entrega": "2026-11-14", "entregas": [] }""", "corte-vacio");

        // Assert
        Assert.Equal(ResultadoProcesamiento.EnviarADlq, resultado);
        using var context = Contexto(out var scope);
        Assert.Equal(0, await context.OrdenesProd.CountAsync());
        Assert.False(await context.EventosProcesados.AnyAsync());
        scope.Dispose();
    }

    [Fact]
    public async Task Corte_FechaIlegible_VaALaDlqSinEfecto()
    {
        // Act
        var resultado = await ProcesarAsync("entregas_del_dia.confirmadas", Corte("14/11/2026"), "corte-fecha");

        // Assert
        Assert.Equal(ResultadoProcesamiento.EnviarADlq, resultado);
        using var context = Contexto(out var scope);
        Assert.Equal(0, await context.OrdenesProd.CountAsync());
        scope.Dispose();
    }

    [Fact]
    public async Task DireccionCambiada_PaqueteConDireccionPendiente_LaResuelve()
    {
        // Arrange
        await PrepararReplicasAsync();
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");
        var cambio = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "entrega_id": "{{Guid.NewGuid()}}", "paciente_id": "{{PacienteSinPlan}}",
              "fecha_entrega": "2026-11-14", "origen": "PACIENTE", "nombre_direccion_habitual": null,
              "direccion_anterior": { "direccion": "Por definir", "referencia": null, "zona": null, "latitud": null, "longitud": null },
              "direccion_nueva": { "direccion": "Calle Sucre 45", "referencia": "Portón verde", "zona": "Centro", "latitud": -17.78, "longitud": -63.18 } }
            """;

        // Act
        var resultado = await ProcesarAsync("direccion_entrega.cambiada", cambio, "cambio-1");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var paquete = await context.Paquetes.SingleAsync(p => p.PacienteId == PacienteSinPlan);
        Assert.False(paquete.Etiqueta.DireccionPendiente);
        Assert.Equal("Calle Sucre 45", paquete.Etiqueta.DireccionEntrega);
        scope.Dispose();
    }

    [Fact]
    public async Task ObtenerPaquete_DelCorteConDireccionPendiente_ExponeLaMarca()
    {
        // Arrange
        await PrepararReplicasAsync();
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");
        Guid paqueteId;
        using (var context = Contexto(out var scope))
        {
            paqueteId = (await context.Paquetes.SingleAsync(p => p.PacienteId == PacienteSinPlan)).Id.Valor;
            scope.Dispose();
        }
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));

        // Act
        var response = await client.GetAsync($"/api/paquetes/{paqueteId}");

        // Assert
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("PendienteRecetas", json.RootElement.GetProperty("estado").GetString());
        Assert.True(json.RootElement.GetProperty("direccionPendiente").GetBoolean());
        Assert.True(json.RootElement.GetProperty("datosPacientePendientes").GetBoolean());
    }

    [Fact]
    public async Task AgregarPorcion_PaquetePendienteRecetasDelCorte_Retorna201YQuedaEnPreparacion()
    {
        // Arrange
        await PrepararReplicasAsync();
        await ProcesarAsync("entregas_del_dia.confirmadas", Corte("2026-11-14"), "corte-1");
        Guid paqueteId;
        using (var context = Contexto(out var scope))
        {
            paqueteId = (await context.Paquetes.SingleAsync(p => p.PacienteId == PacienteSinPlan)).Id.Valor;
            scope.Dispose();
        }
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));

        // Act
        var response = await client.PostAsJsonAsync($"/api/paquetes/{paqueteId}/porciones", new { recetaId = Guid.NewGuid(), cantidad = 1.5m });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var paquete = await client.GetFromJsonAsync<JsonElement>($"/api/paquetes/{paqueteId}");
        Assert.Equal("EnPreparacion", paquete.GetProperty("estado").GetString());
        Assert.Equal(1, paquete.GetProperty("totalPorciones").GetInt32());
    }

    [Fact]
    public async Task CalendarioCreado_ConDireccionPendiente_NoGuardaPorDefinirComoDireccion()
    {
        // Arrange
        var pacienteId = Guid.NewGuid();
        var payload = $$"""
            { "calendario_id": "{{Guid.NewGuid()}}", "paciente_id": "{{pacienteId}}", "contrato_id": "{{Guid.NewGuid()}}",
              "plan_nutricional_id": null, "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28", "total_dias": 15,
              "direccion_entrega": { "direccion": "Por definir", "referencia": null, "zona": null, "latitud": null, "longitud": null },
              "direccion_pendiente": true }
            """;

        // Act
        var resultado = await ProcesarAsync("calendario.creado", payload, "calendario-pendiente-1");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var replica = await context.PacientesCatering.SingleAsync(p => p.PacienteId == pacienteId);
        Assert.Null(replica.Direccion);
        scope.Dispose();
    }

    [Fact]
    public async Task ContratoAnulado_ConReplicaDelContrato_BorraContratoYDatosDelContrato()
    {
        // Arrange
        await PrepararReplicasAsync();

        // Act
        var resultado = await ProcesarAsync("contrato.anulado", ContratoAnulado(ContratoId), "anulado-1");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var replica = await context.PacientesCatering.SingleAsync(p => p.PacienteId == PacienteConPlan);
        Assert.Null(replica.ContratoCateringId);
        Assert.Equal(string.Empty, replica.Nombre);
        Assert.Equal(string.Empty, replica.NroIdentificacion);
        scope.Dispose();
    }

    [Fact]
    public async Task ContratoAnulado_DeOtroContrato_NoCambiaLaReplica()
    {
        // Arrange
        await PrepararReplicasAsync();

        // Act
        var resultado = await ProcesarAsync("contrato.anulado", ContratoAnulado(Guid.NewGuid()), "anulado-2");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var replica = await context.PacientesCatering.SingleAsync(p => p.PacienteId == PacienteConPlan);
        Assert.Equal(ContratoId, replica.ContratoCateringId);
        scope.Dispose();
    }

    [Fact]
    public async Task PlanActualizado_DosVeces_ReemplazaLaFotoCompleta()
    {
        // Arrange
        await ProcesarAsync("plan_nutricional.actualizado", Plan("1.50"), "plan-1");

        // Act
        var resultado = await ProcesarAsync("plan_nutricional.actualizado", Plan("3.25"), "plan-2");

        // Assert
        Assert.Equal(ResultadoProcesamiento.Confirmar, resultado);
        using var context = Contexto(out var scope);
        var plan = await context.PlanesReplica.Include(p => p.Dias).ThenInclude(d => d.Recetas).SingleAsync();
        Assert.Single(plan.Dias);
        Assert.Contains(plan.Dias[0].Recetas, r => r.RecetaId == RecetaDesayuno && r.Cantidad == 3.25m);
        Assert.Equal(2, plan.Dias[0].Recetas.Count);
        scope.Dispose();
    }

    private async Task PrepararReplicasAsync()
    {
        await ProcesarAsync("plan_nutricional.actualizado", Plan("1.50"), "plan-1");
        var contratado = $$"""
            { "contratoId": "{{ContratoId}}", "pacienteId": "{{PacienteConPlan}}", "tipoServicio": "CATERING",
              "pacienteNombre": "Ana García", "nroIdentificacion": "87654321" }
            """;
        await ProcesarAsync("servicio.contratado", contratado, "contratado-1");
    }

    private Task<ResultadoProcesamiento> ProcesarAsync(string routingKey, string json, string messageId, bool reentregado = false) =>
        _factory.Services.GetRequiredService<ProcesadorEventosIntegracion>()
            .ProcesarAsync(routingKey, json, messageId, reentregado, CancellationToken.None);

    private NurTricenterDbContext Contexto(out IServiceScope scope)
    {
        scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
    }

    private static string Plan(string cantidadDesayuno) => $$"""
        { "plan_id": "{{PlanId}}", "paciente_id": "{{PacienteConPlan}}", "fecha_inicio": "2026-11-14", "fecha_fin": "2026-11-28",
          "estado": "ACTIVO",
          "dias": [ { "numero_dia": 1, "fecha": "2026-11-14", "tiempos_comida": [
            { "tipo": "DESAYUNO", "recetas": [ { "receta_id": "{{RecetaDesayuno}}", "nombre": "Avena", "instrucciones": "Cocer", "cantidad": "{{cantidadDesayuno}}", "unidad": "taza" } ] },
            { "tipo": "ALMUERZO", "recetas": [ { "receta_id": "{{RecetaAlmuerzo}}", "nombre": "Pollo", "instrucciones": "Hornear", "cantidad": "2.00", "unidad": "porción" } ] } ] } ] }
        """;

    private static string Corte(string fecha) => $$"""
        { "fecha_entrega": "{{fecha}}", "entregas": [
          { "entrega_id": "{{Guid.NewGuid()}}", "calendario_id": "{{Guid.NewGuid()}}", "contrato_id": "{{ContratoId}}",
            "paciente_id": "{{PacienteConPlan}}", "plan_nutricional_id": "{{PlanId}}", "numero_dia": 1,
            "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": null, "zona": "Norte", "latitud": -17.76, "longitud": -63.17 },
            "direccion_pendiente": false },
          { "entrega_id": "{{Guid.NewGuid()}}", "calendario_id": "{{Guid.NewGuid()}}", "contrato_id": null,
            "paciente_id": "{{PacienteSinPlan}}", "plan_nutricional_id": null, "numero_dia": 1,
            "direccion_entrega": { "direccion": "Por definir", "referencia": "El paciente define la dirección desde su calendario", "zona": null, "latitud": null, "longitud": null },
            "direccion_pendiente": true } ] }
        """;

    private static string ContratoAnulado(Guid contratoId) => $$"""
        { "contratoId": "{{contratoId}}", "pacienteId": "{{PacienteConPlan}}", "tipoServicio": "CATERING",
          "motivoCodigo": "CALENDARIO_RECHAZADO", "motivo": "Calendario rechazado", "fechaAnulacion": "2026-11-12T10:00:00-04:00" }
        """;
}
