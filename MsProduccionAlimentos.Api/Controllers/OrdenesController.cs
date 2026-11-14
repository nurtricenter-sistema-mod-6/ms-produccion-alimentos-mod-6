using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MsProduccionAlimentos.Api.Seguridad;
using MsProduccionAlimentos.Application.Commands.CancelarOrden;
using MsProduccionAlimentos.Application.Commands.GenerarOrden;
using MsProduccionAlimentos.Application.Commands.GenerarOrdenDesdePedidos;
using MsProduccionAlimentos.Application.Commands.MarcarItemPreparado;
using MsProduccionAlimentos.Application.Queries.ListarOrdenes;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Application.Queries.ObtenerOrdenPorId;
using MsProduccionAlimentos.Application.Queries.ObtenerPaquetePorId;
using MsProduccionAlimentos.Domain.Errores;

namespace MsProduccionAlimentos.Api.Controllers;

[ApiController]
[Route("api/ordenes")]
// A5 (S27): toda escritura responde 200 con el recurso tal como lo devuelve su GET.
[Authorize(Roles = Roles.AdminCocina)]
public class OrdenesController : ControllerBase
{
    private readonly IMediator _mediator;

    public OrdenesController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var ordenes = await _mediator.Send(new ListarOrdenesQuery());
        return Ok(ordenes);
    }

    [HttpPost]
    public async Task<IActionResult> Generar([FromBody] GenerarOrdenCommand command)
    {
        var id = await _mediator.Send(command);
        return Ok(await OrdenAsync(id));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> ObtenerPorId(Guid id) => Ok(await OrdenAsync(id));

    [HttpPost("{id}/items/{itemId}/preparar")]
    public async Task<IActionResult> MarcarItemPreparado(Guid id, Guid itemId, [FromBody] MarcarItemPreparadoRequest request)
    {
        await _mediator.Send(new MarcarItemPreparadoCommand(id, itemId, request.Cantidad));
        return Ok(await OrdenAsync(id));
    }

    [HttpPost("{id}/cancelar")]
    public async Task<IActionResult> Cancelar(Guid id, [FromBody] CancelarOrdenRequest request)
    {
        await _mediator.Send(new CancelarOrdenCommand(id, request.Motivo));
        return Ok(await OrdenAsync(id));
    }

    [HttpPost("desde-pedidos")]
    public async Task<IActionResult> GenerarDesdePedidos([FromBody] GenerarOrdenDesdePedidosCommand command)
    {
        var result = await _mediator.Send(command);
        var paquetes = new List<PaqueteDto>();
        foreach (var paqueteId in result.PaqueteIds)
            paquetes.Add(await _mediator.Send(new ObtenerPaquetePorIdQuery(paqueteId))
                ?? throw ErroresProduccion.PaqueteNoEncontrado(paqueteId));
        return Ok(new OrdenConPaquetesDto(await OrdenAsync(result.OrdenId), paquetes));
    }

    private async Task<OrdenDto> OrdenAsync(Guid id) =>
        await _mediator.Send(new ObtenerOrdenPorIdQuery(id)) ?? throw ErroresProduccion.OrdenNoEncontrada(id);

}
public record MarcarItemPreparadoRequest(int Cantidad);
public record CancelarOrdenRequest(string Motivo);
