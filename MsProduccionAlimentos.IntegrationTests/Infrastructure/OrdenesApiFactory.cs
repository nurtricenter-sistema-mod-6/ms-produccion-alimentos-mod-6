using Microsoft.Extensions.Logging;
// K4: la integración se prueba contra SQL Server real en un contenedor (Testcontainers),
// el mismo motor de producción, y el esquema se crea con las migraciones (Migrate en Program).
// Cada instancia de la fábrica levanta su propio contenedor.

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Infrastructure.Persistence;
using Testcontainers.MsSql;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Infrastructure;

public class OrdenesApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _contenedor = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    // Tablas con datos de negocio o de integración, de hijas a padres.
    private static readonly string[] Tablas =
    {
        "Porciones", "Paquetes", "OrdenItems", "OrdenesProd", "OutboxMessages", "EventosProcesados",
        "DireccionesEntregaDia", "PacientesCatering", "RecetasDiaPlanReplica", "DiasPlanReplica", "PlanesReplica",
    };

    /// <summary>Reloj inyectado en el servicio (TimeProvider); cada test lo fija si lo necesita.</summary>
    public RelojFijo Reloj { get; } = new();

    public async Task InitializeAsync() => await _contenedor.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // El proveedor EventLog de Windows puede recibir logs de los servicios en segundo plano
        // después de liberar el host y romper la limpieza de la colección: los tests solo usan consola.
        builder.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
        builder.UseSetting("ConnectionStrings:DefaultConnection", _contenedor.GetConnectionString());
        // Sin broker en los tests: no arrancan el relay del Outbox ni el consumidor.
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("Jwt:Secret", TokenDePrueba.Secreto);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Reloj));
    }

    /// <summary>Detiene el contenedor de la base para simular una base inalcanzable.</summary>
    public Task DetenerBaseAsync() => _contenedor.StopAsync();

    public async Task ResetDatabaseAsync()
    {
        Reloj.Fijar(RelojFijo.Inicio);
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
        foreach (var tabla in Tablas)
        {
#pragma warning disable EF1002 // Los nombres de tabla son constantes de este archivo.
            await context.Database.ExecuteSqlRawAsync($"IF OBJECT_ID('{tabla}') IS NOT NULL DELETE FROM [{tabla}]");
#pragma warning restore EF1002
        }
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _contenedor.DisposeAsync();
    }
}
