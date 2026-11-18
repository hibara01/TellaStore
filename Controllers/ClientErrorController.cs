using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace TellaStore.Controllers;

[ApiController]
[Route("api/client-error")]
[EnableRateLimiting("client-error")] // F-057 + P1 FIX: سياسة مخصّصة لا تشارك حصة "login"
public class ClientErrorController : ControllerBase
{
    private readonly ILogger<ClientErrorController> _logger;

    public ClientErrorController(ILogger<ClientErrorController> logger)
    {
        _logger = logger;
    }

    [HttpPost]
    [IgnoreAntiforgeryToken]
    public IActionResult Post([FromBody] ClientErrorDto dto)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Message))
            return Ok();

        _logger.LogWarning(
            "CLIENT ERROR: {Message} | {Url} | {File}:{Line}:{Col} | {UserAgent}",
            dto.Message, dto.Url, dto.Filename, dto.LineNo, dto.ColNo, dto.UserAgent);

        return Ok();
    }
}

public class ClientErrorDto
{
    public string Message { get; set; } = string.Empty;
    public string? Filename { get; set; }
    public int LineNo { get; set; }
    public int ColNo { get; set; }
    public string? Url { get; set; }
    public string? UserAgent { get; set; }
}
