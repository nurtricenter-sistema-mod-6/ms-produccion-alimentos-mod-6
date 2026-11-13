using MsProduccionAlimentos.Domain.Errores;

namespace MsProduccionAlimentos.Domain.ValueObjects;

public readonly record struct PorcionId
{
    public Guid Valor { get; }

    private PorcionId(Guid valor) => Valor = valor;

    public static PorcionId Crear() => new(Guid.NewGuid());

    public static PorcionId De(Guid valor)
    {
        if (valor == Guid.Empty)
            throw ErroresProduccion.IdentificadorInvalido(nameof(PorcionId));
        return new(valor);
    }
}
