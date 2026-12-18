using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Extensions;
using UrlShortener.Api.Models;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Controllers;

[ApiController]
public class UrlsController : ControllerBase
{
    private readonly IUrlShortenerService _service;
    private readonly ILogger<UrlsController> _logger;
    private readonly PagingOptions _paging;

    public UrlsController(IUrlShortenerService service, ILogger<UrlsController> logger, IOptions<PagingOptions> paging)
    {
        _service = service;
        _logger = logger;
        _paging = paging.Value;
    }

    // POST /shorten
    [HttpPost("shorten")]
    [ProducesResponseType(typeof(ShortenUrlResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Shorten([FromBody] ShortenUrlRequest request, CancellationToken ct)
    {
        var shortened = await _service.ShortenAsync(request, GetBaseUrl(), ct);

        _logger.LogShortUrlCreated(shortened.Alias);
        return Created($"/{shortened.Alias}", shortened);
    }

    // GET /urls?page=2
    [HttpGet("urls")]
    [ProducesResponseType(typeof(UrlListPage), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int? page, CancellationToken ct)
    {
        var pageRequest = new PageRequest(Math.Max(page ?? 1, 1), _paging.PageSize);

        var urls = await _service.GetAllAsync(GetBaseUrl(), pageRequest, ct);
        _logger.LogListRequested(pageRequest.Page, pageRequest.PageSize, urls.Items.Count);
        return Ok(urls);
    }

    // GET /{alias}  — redirect
    [HttpGet("{alias}")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RedirectToUrl(string alias, CancellationToken ct)
    {
        var fullUrl = await _service.GetFullUrlAsync(alias, ct);
        if (fullUrl is null)
        {
            _logger.LogAliasNotFound(alias, "redirect");
            return NotFound(new ErrorResponse($"No URL found for alias '{alias}'."));
        }

        _logger.LogRedirected(alias);
        return Redirect(fullUrl);
    }

    // DELETE /{alias}
    [HttpDelete("{alias}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string alias, CancellationToken ct)
    {
        var deleted = await _service.DeleteAsync(alias, ct);

        if (!deleted)
        {
            _logger.LogAliasNotFound(alias, "delete");
            return NotFound(new ErrorResponse($"No URL found for alias '{alias}'."));
        }

        _logger.LogAliasDeleted(alias);
        return NoContent();
    }

    private string GetBaseUrl()
    {
        return $"{Request.Scheme}://{Request.Host}";
    }
}
