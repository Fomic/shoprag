using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Infrastructure.Assistant;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/assistant/provider")]
public sealed class AdminAssistantController(AssistantProviderSwitch selection) : ControllerBase
{
    [HttpGet]
    public ActionResult<AssistantProviderResponse> Get() =>
        selection.Enabled ? Ok(Current()) : NotFound();

    [HttpPut]
    public ActionResult<AssistantProviderResponse> Update(AssistantProviderRequest request)
    {
        if (!selection.Enabled) return NotFound();
        if (request.Provider is not (AssistantProviderSwitch.Ollama or AssistantProviderSwitch.Gemini))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Виберіть Ollama або Gemini.");
        if (!selection.TrySelect(request.Provider))
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Налаштуйте ключ Gemini на сервері.");
        return Ok(Current());
    }

    private AssistantProviderResponse Current() => new(selection.Provider, selection.CanUseGemini);
}

public sealed record AssistantProviderRequest([param: Required] string Provider);
public sealed record AssistantProviderResponse(string Provider, bool CanUseGemini);
