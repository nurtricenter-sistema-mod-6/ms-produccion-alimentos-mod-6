using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Domain.Entities;

public class Porcion
{
    public PorcionId Id { get; }
    public Guid RecetaId { get; }
    public decimal Cantidad { get; }
    public bool EstaEnvasada { get; private set; }

    private Porcion() { }  // EF Core

    private Porcion(PorcionId id, Guid recetaId, decimal cantidad)
    {
        Id = id;
        RecetaId = recetaId;
        Cantidad = cantidad;
        EstaEnvasada = false;
    }

    public static Porcion Crear(Guid recetaId, decimal cantidad)
    {
        if (recetaId == Guid.Empty)
            throw ErroresProduccion.IdInvalido("recetaId");
        if (cantidad <= 0)
            throw ErroresProduccion.CantidadInvalida();

        return new(PorcionId.Crear(), recetaId, cantidad);
    }

    public void Envasar()
    {
        if (EstaEnvasada)
            throw ErroresProduccion.PorcionYaEnvasada();

        EstaEnvasada = true;
    }

    public override bool Equals(object? obj) => obj is Porcion other && Id.Equals(other.Id);
    public override int GetHashCode() => Id.GetHashCode();
}
