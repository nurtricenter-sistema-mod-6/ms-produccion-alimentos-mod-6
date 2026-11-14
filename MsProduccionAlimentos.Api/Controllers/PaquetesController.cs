using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MsProduccionAlimentos.Api.Seguridad;
using MsProduccionAlimentos.Application.Commands.AgregarPorcion;
using MsProduccionAlimentos.Application.Commands.ArmarPaquete;
using MsProduccionAlimentos.Application.Commands.EntregarALogistica;
using MsProduccionAlimentos.Application.Commands.EnvasarPorcion;
using MsProduccionAlimentos.Application.DTOs;
using MsProduccionAlimentos.Application.Queries.ObtenerPaquetePorId;
using MsProduccionAlimentos.Domain.Errores;

namespace MsProduccionAlimentos.Api.Controllers;

[ApiController]
[Route("api/paquetes")]
// Los roles van por acción: GET /{id} también lo usa el repartidor (D8).
// A5 (S27): toda escritura responde 200 con el paquete tal como lo devuelve su GET.
public class PaquetesController : ControllerBase
{
    private readonly IMediator _mediator;

    public PaquetesController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [Authorize(Roles = Roles.AdminCocina)]
    public async Task<IActionResult> Armar([FromBody] ArmarPaqueteCommand command)
    {
        var id = await _mediator.Send(command);
        return Ok(await PaqueteAsync(id));
    }

    [HttpGet("{id}")]
    [Authorize(Roles = Roles.AdminCocinaRepartidor)]
    public async Task<IActionResult> ObtenerPorId(Guid id) => Ok(await PaqueteAsync(id));

    [HttpPost("{id}/porciones")]
    [Authorize(Roles = Roles.AdminCocina)]
    public async Task<IActionResult> AgregarPorcion(Guid id, [FromBody] AgregarPorcionRequest request)
    {
        await _mediator.Send(new AgregarPorcionCommand(id, request.RecetaId, request.Cantidad));
        return Ok(await PaqueteAsync(id));
    }

    [HttpPost("{id}/porciones/{porcionId}/envasar")]
    [Authorize(Roles = Roles.AdminCocina)]
    public async Task<IActionResult> EnvasarPorcion(Guid id, Guid porcionId)
    {
        await _mediator.Send(new EnvasarPorcionCommand(id, porcionId));
        return Ok(await PaqueteAsync(id));
    }

    [HttpPost("{id}/entregar")]
    [Authorize(Roles = Roles.AdminCocina)]
    public async Task<IActionResult> EntregarALogistica(Guid id)
    {
        await _mediator.Send(new EntregarALogisticaCommand(id));
        return Ok(await PaqueteAsync(id));
    }

    private async Task<PaqueteDto> PaqueteAsync(Guid id) =>
        await _mediator.Send(new ObtenerPaquetePorIdQuery(id)) ?? throw ErroresProduccion.PaqueteNoEncontrado(id);
}

public record AgregarPorcionRequest(Guid RecetaId, decimal Cantidad);
