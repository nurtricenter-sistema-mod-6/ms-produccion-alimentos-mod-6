using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Domain.Entities;

public class ItemOrden
{
    public ItemOrdenId Id { get; }
    public Guid RecetaId { get; }
    public int CantidadRequerida { get; }
    public int CantidadPreparada { get; private set; }

    private ItemOrden() { }  // EF Core

    private ItemOrden(ItemOrdenId id, Guid recetaId, int cantidadRequerida)
    {
        Id = id;
        RecetaId = recetaId;
        CantidadRequerida = cantidadRequerida;
        CantidadPreparada = 0;
    }

    public static ItemOrden Crear(Guid recetaId, int cantidadRequerida)
    {
        if (recetaId == Guid.Empty)
            throw ErroresProduccion.IdInvalido("recetaId");
        if (cantidadRequerida <= 0)
            throw ErroresProduccion.CantidadInvalida();

        return new(ItemOrdenId.Crear(), recetaId, cantidadRequerida);
    }

    public void MarcarPreparado(int cantidad)
    {
        if (cantidad <= 0)
            throw ErroresProduccion.CantidadInvalida();
        if (CantidadPreparada + cantidad > CantidadRequerida)
            throw ErroresProduccion.CantidadExcedeRequerida(CantidadRequerida);

        CantidadPreparada += cantidad;
    }

    public bool EstaCompleto() => CantidadPreparada >= CantidadRequerida;

    public override bool Equals(object? obj) => obj is ItemOrden other && Id.Equals(other.Id);
    public override int GetHashCode() => Id.GetHashCode();
}
