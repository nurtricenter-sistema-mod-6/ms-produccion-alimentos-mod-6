using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Infrastructure;

/// <summary>Las clases de esta colección comparten un contenedor de SQL Server y corren en serie.</summary>
[CollectionDefinition(Nombre)]
public sealed class ColeccionApi : ICollectionFixture<OrdenesApiFactory>
{
    public const string Nombre = "api-produccion";
}
