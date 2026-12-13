using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Infrastructure.Correlacion;
using MsProduccionAlimentos.Infrastructure.Messaging;
using MsProduccionAlimentos.Infrastructure.Outbox;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Correlacion;

// H3 (3) y (4): cada fila del outbox guarda el correlation_id del contexto (sin contexto, uno
// nuevo) y el consumidor establece el correlation_id del mensaje mientras corre el manejador,
// así los eventos que emite lo heredan. Contra el SQL Server real del contenedor.
[Collection(ColeccionApi.Nombre)]
[Trait("Capa", "Integracion")]
public sealed class CorrelacionOutboxIntegrationTests : IAsyncLifetime
{
    private const string RoutingKeyDePrueba = "prueba_correlacion.recibida";

    private readonly OrdenesApiFactory _factory;

    public CorrelacionOutboxIntegrationTests(OrdenesApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Escribir_ConIdEnContexto_LaFilaGuardaEseId()
    {
        // Arrange
        using var contexto = ContextoDeCorrelacion.Establecer("id-en-contexto");

        // Act
        await EscribirFilaAsync();

        // Assert
        Assert.Equal("id-en-contexto", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    [Fact]
    public async Task Escribir_SinContexto_LaFilaGuardaUnIdNuevo()
    {
        // Act
        await EscribirFilaAsync();

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    [Fact]
    public async Task CancelarOrden_ConCabecera_LaFilaDeOrdenCanceladaLlevaElIdDeLaPeticion()
    {
        // Arrange
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
        var ordenId = await CrearOrdenAsync(client);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/ordenes/{ordenId}/cancelar")
        {
            Content = JsonContent.Create(new { motivo = "Sin insumos" }),
        };
        request.Headers.Add(ContextoDeCorrelacion.Cabecera, "peticion-cancelar");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Equal("peticion-cancelar", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    [Fact]
    public async Task Consumir_MensajeConCorrelationId_ElEventoEmitidoLoHereda()
    {
        // Arrange
        await using var fabrica = FabricaConManejadorQueEmite();
        var procesador = fabrica.Services.GetRequiredService<ProcesadorEventosIntegracion>();

        // Act
        await procesador.ProcesarAsync(RoutingKeyDePrueba, "{}", "msg-1", false, CancellationToken.None, correlationId: "corr-entrante");

        // Assert
        Assert.Equal("corr-entrante", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    [Fact]
    public async Task Consumir_MensajeSinCorrelationId_ElEventoEmitidoLlevaElMessageId()
    {
        // Arrange
        await using var fabrica = FabricaConManejadorQueEmite();
        var procesador = fabrica.Services.GetRequiredService<ProcesadorEventosIntegracion>();

        // Act
        await procesador.ProcesarAsync(RoutingKeyDePrueba, "{}", "msg-2", false, CancellationToken.None, correlationId: null);

        // Assert
        Assert.Equal("msg-2", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    [Fact]
    public async Task Consumir_MensajeConCorrelationIdInvalido_ElEventoEmitidoLlevaElMessageId()
    {
        // Arrange
        await using var fabrica = FabricaConManejadorQueEmite();
        var procesador = fabrica.Services.GetRequiredService<ProcesadorEventosIntegracion>();

        // Act
        await procesador.ProcesarAsync(RoutingKeyDePrueba, "{}", "msg-3", false, CancellationToken.None, correlationId: "no válido");

        // Assert
        Assert.Equal("msg-3", (await LeerUnicaFilaAsync()).CorrelationId);
    }

    private WebApplicationFactory<Program> FabricaConManejadorQueEmite() =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IManejadorEventoIntegracion, ManejadorQueEmite>()));

    private async Task EscribirFilaAsync()
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>().Enqueuear("prueba.emitida", new EventoDePrueba(1));
        await scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>().SaveChangesAsync();
    }

    private async Task<OutboxMessage> LeerUnicaFilaAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
        return Assert.Single(await db.OutboxMessages.AsNoTracking().ToListAsync());
    }

    private static async Task<Guid> CrearOrdenAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/ordenes", new
        {
            encargadoCocinaId = Guid.NewGuid(),
            loteProduccion = "LOTE-CORRELACION",
            fecha = "2026-11-20",
            items = new[] { new { recetaId = Guid.NewGuid(), cantidadRequerida = 2 } },
        });
        response.EnsureSuccessStatusCode();
        using var cuerpo = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return cuerpo.RootElement.GetProperty("id").GetGuid();
    }

    private sealed record EventoDePrueba(int Valor);

    // Un manejador que emite un evento, como haría cualquiera que escriba en el outbox.
    private sealed class ManejadorQueEmite(IIntegrationEventOutbox outbox) : IManejadorEventoIntegracion
    {
        public string RoutingKey => RoutingKeyDePrueba;

        public Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
        {
            outbox.Enqueuear("prueba.emitida", new EventoDePrueba(2));
            return Task.CompletedTask;
        }
    }
}
