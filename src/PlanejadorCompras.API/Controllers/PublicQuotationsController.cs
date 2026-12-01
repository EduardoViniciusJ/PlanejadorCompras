using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlanejadorCompras.API.Configuration;
using PlanejadorCompras.Application.Features.QuotationRequests.Contracts;
using PlanejadorCompras.Application.UseCases.QuotationRequest;

namespace PlanejadorCompras.API.Controllers;

/// <summary>
/// Endpoints a supplier reaches through the public link, without signing in. The token is the
/// only credential and gives access to a single supplier quotation. It travels in a header,
/// never in the path: request paths end up in server and proxy logs.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/public/quotation")]
public sealed class PublicQuotationsController(
    GetPublicSupplierQuotationUseCase getUseCase,
    SubmitPublicSupplierQuotationUseCase submitUseCase)
    : ControllerBase
{
    public const string TokenHeader = "X-Quotation-Token";

    private const int MaximumResponseBodyBytes = 256 * 1024;

    [HttpGet]
    [EnableRateLimiting(ApiRateLimitingConfiguration.PublicQuotationReadPolicy)]
    [ProducesResponseType(typeof(PublicSupplierQuotationResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Get(
        [FromHeader(Name = TokenHeader)] string? token,
        CancellationToken cancellationToken) =>
        Ok(await getUseCase.ExecuteAsync(token, cancellationToken));

    [HttpPost("response")]
    [EnableRateLimiting(ApiRateLimitingConfiguration.PublicQuotationWritePolicy)]
    [RequestSizeLimit(MaximumResponseBodyBytes)]
    [ProducesResponseType(typeof(PublicSupplierQuotationResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Respond(
        [FromHeader(Name = TokenHeader)] string? token,
        [FromBody] SubmitSupplierQuotationRequestDto request,
        CancellationToken cancellationToken) =>
        Ok(await submitUseCase.ExecuteAsync(token, request, cancellationToken));
}
