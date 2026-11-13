using MsProduccionAlimentos.Domain.Errores;

namespace MsProduccionAlimentos.Domain.ValueObjects;

public readonly record struct ItemOrdenId
{
    public Guid Valor { get; }

    private ItemOrdenId(Guid valor) => Valor = valor;

    public static ItemOrdenId Crear() => new(Guid.NewGuid());

    public static ItemOrdenId De(Guid valor)
    {
        if (valor == Guid.Empty)
            throw ErroresProduccion.IdentificadorInvalido(nameof(ItemOrdenId));
        return new(valor);
    }
}
