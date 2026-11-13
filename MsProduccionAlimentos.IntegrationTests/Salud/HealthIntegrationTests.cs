using System.Net;
using System.Text.Json;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Salud;

// S8 (REGLAS-MINIMAS H2): /health comprueba la base y el broker; un /health estático engaña a Consul.
// Cada test usa su propia fábrica (y su propio contenedor) porque uno de ellos detiene la base.
public class HealthIntegrationTests
{
    [Fact]
    public async Task Health_BaseDisponibleYBrokerDeshabilitado_Retorna200SinToken()
    {
        // Arrange
        await using var factory = new OrdenesApiFactory();
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("Healthy", json.RootElement.GetProperty("comprobaciones").GetProperty("base_de_datos").GetString());
        Assert.Equal("Healthy", json.RootElement.GetProperty("comprobaciones").GetProperty("rabbitmq").GetString());
    }

    [Fact]
    public async Task Health_BaseInalcanzable_Retorna503()
    {
        // Arrange
        await using var factory = new OrdenesApiFactory();
        await factory.InitializeAsync();
        var client = factory.CreateClient();
        await factory.DetenerBaseAsync();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("comprobaciones").GetProperty("base_de_datos").GetString());
    }
}
