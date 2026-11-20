using MediatR;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Application.Commands.GenerarOrdenDesdePedidos;

public class GenerarOrdenDesdePedidosCommandHandler
    : IRequestHandler<GenerarOrdenDesdePedidosCommand, GenerarOrdenDesdePedidosResult>
{
    private readonly IOrdenRepository _ordenRepository;
    private readonly IPaqueteRepository _paqueteRepository;
    private readonly IUnitOfWork _unitOfWork;

    public GenerarOrdenDesdePedidosCommandHandler(
        IOrdenRepository ordenRepository,
        IPaqueteRepository paqueteRepository,
        IUnitOfWork unitOfWork)
    {
        _ordenRepository = ordenRepository;
        _paqueteRepository = paqueteRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<GenerarOrdenDesdePedidosResult> Handle(
        GenerarOrdenDesdePedidosCommand request,
        CancellationToken cancellationToken)
    {
        if (request.Pedidos is null || request.Pedidos.Count == 0)
            throw ErroresProduccion.PedidosRequeridos();
        if (request.Pedidos.Any(p => p is null))
            throw ErroresProduccion.ElementoNulo("pedidos");
        if (request.Pedidos.Any(p => p.Recetas is null || p.Recetas.Any(r => r is null)))
            throw ErroresProduccion.ElementoNulo("recetas");

        var totalesPorReceta = request.Pedidos
            .SelectMany(p => p.Recetas)
            .GroupBy(r => r.RecetaId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Cantidad));

        var lote = $"LOTE-{request.Fecha:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpper()}";
        var orden = OrdenProduccion.Generar(request.EncargadoCocinaId, lote, request.Fecha);

        foreach (var (recetaId, cantidadTotal) in totalesPorReceta)
            orden.AgregarItem(recetaId, cantidadTotal);

        var paquetes = new List<Paquete>();

        foreach (var pedido in request.Pedidos)
        {
            var etiqueta = Etiqueta.Crear(pedido.NombrePaciente, pedido.DireccionEntrega, pedido.NumeroId);
            var paquete = Paquete.Armar(pedido.PacienteId, orden.Id, etiqueta, request.Fecha);

            foreach (var receta in pedido.Recetas)
                paquete.AgregarPorcion(receta.RecetaId, receta.Cantidad);

            paquetes.Add(paquete);
        }

        await _ordenRepository.Agregar(orden);
        foreach (var paquete in paquetes)
            await _paqueteRepository.Agregar(paquete);

        // Orden y paquetes en una sola transacción (excepción justificada a D3).
        await _unitOfWork.GuardarCambios(cancellationToken);

        return new GenerarOrdenDesdePedidosResult(
            orden.Id.Valor,
            paquetes.Select(p => p.Id.Valor).ToList());
    }
}
