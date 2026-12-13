using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Services;

namespace Server.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class AiController : ControllerBase
    {
        private readonly IAiTranslationService _aiService;

        public AiController(IAiTranslationService aiService)
        {
            _aiService = aiService;
        }

        // POST: api/ai/test
        [HttpPost("test")]
        public async Task<IActionResult> TestConnection([FromBody] AiProviderRequest request, CancellationToken ct)
        {
            if (request == null)
            {
                return BadRequest(new { ok = false, message = "Geçersiz istek." });
            }

            var (ok, message, usedModel) = await _aiService.TestConnectionAsync(request, ct);
            if (!ok)
            {
                return BadRequest(new { ok = false, message, model = usedModel });
            }

            return Ok(new { ok = true, message, model = usedModel });
        }

        // POST: api/ai/translate
        [HttpPost("translate")]
        public async Task<IActionResult> Translate([FromBody] AiTranslateRequest request, CancellationToken ct)
        {
            if (request == null)
            {
                return BadRequest(new { ok = false, message = "Geçersiz çeviri isteği." });
            }

            var (ok, data, error) = await _aiService.TranslateJsonAsync(request, ct);
            if (!ok || data == null)
            {
                return BadRequest(new { ok = false, message = error });
            }

            return Ok(new { ok = true, data });
        }
    }
}
