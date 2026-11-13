namespace MsProduccionAlimentos.IntegrationTests.Infrastructure;

/// <summary>Reloj de prueba (S21): fechas fijas y avance explícito.</summary>
public sealed class RelojFijo : TimeProvider
{
    public static readonly DateTimeOffset Inicio = new(2026, 11, 12, 14, 0, 0, TimeSpan.Zero);

    private DateTimeOffset _ahora = Inicio;

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Fijar(DateTimeOffset instante) => _ahora = instante;

    public void Avanzar(TimeSpan intervalo) => _ahora = _ahora.Add(intervalo);
}
