using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Integracion;

// M4 / K4 (REGLAS-MINIMAS): el evento de integración se escribe en OutboxMessages en la misma
// transacción que el agregado, y queda pendiente (ProcesadoEn null) hasta que el relay lo publica.
// La fábrica apaga el relay (RabbitMq:Habilitado=false), así que la fila se lee tal como la dejó
// el comando, contra el SQL Server real del contenedor.
[Collection(ColeccionApi.Nombre)]
[Trait("Capa", "Integracion")]
public class OutboxIntegrationTests : IAsyncLifetime
{
    private readonly OrdenesApiFactory _factory;
    private readonly HttpClient _client;

    public OutboxIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CancelarOrden_GuardaLaOrdenCanceladaYUnaFilaPendienteDeOrdenCanceladaEnElOutbox()
    {
        // Arrange
        var ordenId = await CrearOrdenAsync();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/cancelar", new { motivo = "Sin insumos" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
        var orden = (await context.OrdenesProd.AsNoTracking().ToListAsync()).Single(o => o.Id.Valor == ordenId);
        Assert.Equal(EstadoOrden.Cancelada, orden.Estado);

        var fila = Assert.Single(await context.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Equal("orden.cancelada", fila.RoutingKey);
        Assert.Null(fila.ProcesadoEn);
        using var payload = JsonDocument.Parse(fila.Payload);
        Assert.Equal(ordenId, payload.RootElement.GetProperty("ordenId").GetGuid());
        Assert.Equal("Sin insumos", payload.RootElement.GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task CancelarOrden_SinMotivo_Retorna400YNoEscribeEnElOutbox()
    {
        // Arrange
        var ordenId = await CrearOrdenAsync();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/cancelar", new { motivo = " " });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
        Assert.Equal(0, await context.OutboxMessages.CountAsync());
        var orden = (await context.OrdenesProd.AsNoTracking().ToListAsync()).Single(o => o.Id.Valor == ordenId);
        Assert.Equal(EstadoOrden.Pendiente, orden.Estado);
    }

    private async Task<Guid> CrearOrdenAsync()
    {
        var request = new
        {
            encargadoCocinaId = Guid.NewGuid(),
            loteProduccion = "LOTE-OUTBOX",
            fecha = "2026-11-20",
            items = new[] { new { recetaId = Guid.NewGuid(), cantidadRequerida = 2 } },
        };
        var response = await _client.PostAsJsonAsync("/api/ordenes", request);
        response.EnsureSuccessStatusCode();
        using var cuerpo = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return cuerpo.RootElement.GetProperty("id").GetGuid();
    }
}
