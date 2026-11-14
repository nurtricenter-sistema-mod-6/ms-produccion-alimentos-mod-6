using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Domain.ValueObjects;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Auditoria;

// S23 (S21): fecha de creación y de modificación, fijadas por la persistencia con el reloj
// inyectado y devueltas en UTC-4 (-04:00).
[Collection(ColeccionApi.Nombre)]
public class FechasAuditoriaIntegrationTests : IAsyncLifetime
{
    private readonly OrdenesApiFactory _factory;
    private readonly HttpClient _client;

    public FechasAuditoriaIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task OrdenCreada_DevuelveFechasDeAuditoriaEnUtcMenos4()
    {
        // Arrange
        var ordenId = await CrearOrdenAsync();

        // Act
        var orden = await ObtenerAsync($"/api/ordenes/{ordenId}");

        // Assert
        Assert.Equal("2026-11-12T10:00:00-04:00", orden.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T10:00:00-04:00", orden.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task OrdenCancelada_ActualizaSoloFechaModificacion()
    {
        // Arrange
        var ordenId = await CrearOrdenAsync();
        _factory.Reloj.Avanzar(TimeSpan.FromHours(2));

        // Act
        var cancelar = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/cancelar", new { motivo = "Sin insumos" });
        cancelar.EnsureSuccessStatusCode();
        var orden = await ObtenerAsync($"/api/ordenes/{ordenId}");

        // Assert
        Assert.Equal("2026-11-12T10:00:00-04:00", orden.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T12:00:00-04:00", orden.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task ItemPreparado_ActualizaFechaModificacionDeLaOrden()
    {
        // Arrange
        var ordenId = await CrearOrdenAsync();
        var itemId = await ObtenerPrimerItemAsync(ordenId);
        _factory.Reloj.Avanzar(TimeSpan.FromMinutes(30));

        // Act
        var preparar = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/items/{itemId}/preparar", new { cantidad = 1 });
        preparar.EnsureSuccessStatusCode();
        var orden = await ObtenerAsync($"/api/ordenes/{ordenId}");

        // Assert
        Assert.Equal("2026-11-12T10:30:00-04:00", orden.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task PorcionAgregada_ActualizaFechaModificacionDelPaquete()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();
        _factory.Reloj.Avanzar(TimeSpan.FromHours(1));

        // Act
        var agregar = await _client.PostAsJsonAsync($"/api/paquetes/{paqueteId}/porciones", new { recetaId = Guid.NewGuid(), cantidad = 1.5m });
        agregar.EnsureSuccessStatusCode();
        var paquete = await ObtenerAsync($"/api/paquetes/{paqueteId}");

        // Assert
        Assert.Equal("2026-11-12T10:00:00-04:00", paquete.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T11:00:00-04:00", paquete.GetProperty("fechaModificacion").GetString());
    }

    private async Task<Guid> CrearOrdenAsync()
    {
        var request = new
        {
            encargadoCocinaId = Guid.NewGuid(),
            loteProduccion = "LOTE-AUD-1",
            fecha = "2026-11-13",
            items = new[] { new { recetaId = Guid.NewGuid(), cantidadRequerida = 2 } },
        };
        var response = await _client.PostAsJsonAsync("/api/ordenes", request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> CrearPaqueteAsync()
    {
        var request = new
        {
            encargadoCocinaId = Guid.NewGuid(),
            fecha = "2026-11-13",
            pedidos = new[]
            {
                new
                {
                    pacienteId = Guid.NewGuid(),
                    nombrePaciente = "Ana García",
                    direccionEntrega = "Calle Secundaria 456",
                    numeroId = "87654321",
                    recetas = new[] { new { recetaId = Guid.NewGuid(), cantidad = 1 } },
                },
            },
        };
        var response = await _client.PostAsJsonAsync("/api/ordenes/desde-pedidos", request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("paquetes")[0].GetProperty("id").GetGuid();
    }

    private async Task<Guid> ObtenerPrimerItemAsync(Guid ordenId)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
        var id = OrdenId.De(ordenId);
        var orden = await context.OrdenesProd.AsNoTracking().FirstAsync(o => o.Id == id);
        return orden.Items[0].Id.Valor;
    }

    private async Task<JsonElement> ObtenerAsync(string ruta)
    {
        var response = await _client.GetAsync(ruta);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
}
