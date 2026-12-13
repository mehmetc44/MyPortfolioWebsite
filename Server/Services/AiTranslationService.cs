using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Services
{
    public class AiProviderRequest
    {
        public string Provider { get; set; } = "";
        public string ApiKey { get; set; } = "";
        public string? Model { get; set; }
    }

    public class AiTranslateRequest : AiProviderRequest
    {
        public string Context { get; set; } = "cv";
        public string TargetLang { get; set; } = "en";
        public JsonElement Payload { get; set; }
    }

    public interface IAiTranslationService
    {
        Task<(bool Ok, string Message, string UsedModel)> TestConnectionAsync(AiProviderRequest req, CancellationToken ct = default);
        Task<(bool Ok, JsonElement? Data, string Error)> TranslateJsonAsync(AiTranslateRequest req, CancellationToken ct = default);
    }

    public class AiTranslationService : IAiTranslationService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        private static readonly Dictionary<string, (string Endpoint, string DefaultModel, bool IsOpenRouter)> Providers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["deepseek"] = ("https://api.deepseek.com/v1/chat/completions", "deepseek-chat", false),
            ["openrouter"] = ("https://openrouter.ai/api/v1/chat/completions", "google/gemini-2.5-flash", true),
            ["nvidia"] = ("https://integrate.api.nvidia.com/v1/chat/completions", "meta/llama-3.3-70b-instruct", false)
        };

        public AiTranslationService(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
        }

        public async Task<(bool Ok, string Message, string UsedModel)> TestConnectionAsync(AiProviderRequest req, CancellationToken ct = default)
        {
            var apiKey = (req.ApiKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (false, "API key boş olamaz.", "");
            }

            if (!Providers.TryGetValue((req.Provider ?? "").Trim(), out var info))
            {
                return (false, "Desteklenmeyen AI sağlayıcı. (deepseek, openrouter, nvidia)", "");
            }

            var model = string.IsNullOrWhiteSpace(req.Model) ? info.DefaultModel : req.Model.Trim();

            var body = new
            {
                model,
                messages = new[]
                {
                    new { role = "user", content = "Reply with OK" }
                },
                max_tokens = 8,
                temperature = 0
            };

            var (ok, _, errorMsg) = await SendChatCompletionAsync(info, apiKey, body, TimeSpan.FromSeconds(25), ct);
            if (!ok)
            {
                return (false, errorMsg, model);
            }

            return (true, "Bağlantı başarılı.", model);
        }

        public async Task<(bool Ok, JsonElement? Data, string Error)> TranslateJsonAsync(AiTranslateRequest req, CancellationToken ct = default)
        {
            var apiKey = (req.ApiKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (false, null, "API key boş olamaz.");
            }

            if (!Providers.TryGetValue((req.Provider ?? "").Trim(), out var info))
            {
                return (false, null, "Desteklenmeyen AI sağlayıcı.");
            }

            var model = string.IsNullOrWhiteSpace(req.Model) ? info.DefaultModel : req.Model.Trim();
            var targetLang = (req.TargetLang ?? "en").Trim().ToLowerInvariant() == "de" ? "German" : "English";
            var context = string.IsNullOrWhiteSpace(req.Context) ? "cv" : req.Context.Trim().ToLowerInvariant();

            var systemPrompt =
                $"You are an expert technical translator and career writer. Translate the Turkish JSON content into natural, professional {targetLang} suitable for a software engineer's {context}.\n" +
                "Rules:\n" +
                "1. Return ONLY a single valid JSON object matching the exact schema, key names, array lengths, numbers, and booleans of the input.\n" +
                "2. Do NOT wrap the output in markdown code fences or add any explanation.\n" +
                "3. Preserve technical product/library/framework names, acronyms, and proper brand names (e.g., ASP.NET Core, Angular, PostgreSQL, Redis, Hangfire, Docker, LangGraph, RAG, MCP, MÜDEK, Erciyes).\n" +
                $"4. Translate month abbreviations and date ranges naturally into {targetLang} (e.g., 'Günümüz' -> 'Present' in English / 'Heute' in German).\n" +
                "5. Keep empty strings as empty strings and URLs untouched.";

            var payloadJson = req.Payload.GetRawText();

            var body = new
            {
                model,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = payloadJson }
                },
                temperature = 0.2
            };

            var (ok, rawContent, errorMsg) = await SendChatCompletionAsync(info, apiKey, body, TimeSpan.FromSeconds(90), ct);
            if (!ok)
            {
                return (false, null, errorMsg);
            }

            try
            {
                var cleanedJson = ExtractJsonObject(rawContent);
                using var doc = JsonDocument.Parse(cleanedJson);
                return (true, doc.RootElement.Clone(), "");
            }
            catch
            {
                return (false, null, "Model geçerli bir JSON yanıtı döndürmedi. Farklı bir model seçip tekrar deneyin.");
            }
        }

        private async Task<(bool Ok, string Content, string Error)> SendChatCompletionAsync(
            (string Endpoint, string DefaultModel, bool IsOpenRouter) info,
            string apiKey,
            object payload,
            TimeSpan timeout,
            CancellationToken ct)
        {
            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = timeout;

                using var request = new HttpRequestMessage(HttpMethod.Post, info.Endpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

                if (info.IsOpenRouter)
                {
                    request.Headers.TryAddWithoutValidation("HTTP-Referer", "https://mehmetcakmak.online");
                    request.Headers.TryAddWithoutValidation("X-Title", "Portfolio Admin");
                }

                var json = JsonSerializer.Serialize(payload);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                using var response = await client.SendAsync(request, ct);
                var respText = await response.Content.ReadAsStringAsync(ct);

                if (!response.IsSuccessStatusCode)
                {
                    return (false, "", MapHttpError(response.StatusCode, respText));
                }

                using var doc = JsonDocument.Parse(respText);
                if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                    choices.ValueKind == JsonValueKind.Array &&
                    choices.GetArrayLength() > 0)
                {
                    var first = choices[0];
                    if (first.TryGetProperty("message", out var msg) &&
                        msg.TryGetProperty("content", out var contentProp))
                    {
                        var text = contentProp.GetString() ?? "";
                        return (true, text, "");
                    }
                }

                return (false, "", "Sağlayıcıdan beklenen yanıt formatı alınamadı.");
            }
            catch (TaskCanceledException)
            {
                return (false, "", "AI sağlayıcı isteği zaman aşımına uğradı.");
            }
            catch (HttpRequestException)
            {
                return (false, "", "AI sağlayıcısına ağ üzerinden ulaşılamadı.");
            }
            catch (Exception)
            {
                return (false, "", "AI isteği sırasında beklenmeyen bir hata oluştu.");
            }
        }

        private static string MapHttpError(HttpStatusCode statusCode, string responseBody)
        {
            if (statusCode == HttpStatusCode.Unauthorized || statusCode == HttpStatusCode.Forbidden)
                return "API anahtarı geçersiz veya yetkisiz.";

            if (statusCode == HttpStatusCode.NotFound)
                return "Seçili model veya uç nokta bulunamadı.";

            if ((int)statusCode == 429)
                return "Kota veya istek limiti (rate limit) aşıldı.";

            if (statusCode == HttpStatusCode.PaymentRequired)
                return "Sağlayıcı hesabınızda bakiye/kredi yetersiz.";

            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("error", out var err))
                {
                    if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msgProp))
                    {
                        var msg = msgProp.GetString();
                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            return msg.Length > 180 ? msg[..180] : msg;
                        }
                    }
                    else if (err.ValueKind == JsonValueKind.String)
                    {
                        var msg = err.GetString();
                        if (!string.IsNullOrWhiteSpace(msg))
                            return msg.Length > 180 ? msg[..180] : msg;
                    }
                }
            }
            catch
            {
                // Ignore non-JSON error payloads
            }

            return $"Sağlayıcı hata döndürdü (HTTP {(int)statusCode}).";
        }

        private static string ExtractJsonObject(string raw)
        {
            var text = (raw ?? "").Trim();
            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                var firstNewLine = text.IndexOf('\n');
                if (firstNewLine >= 0)
                {
                    text = text[(firstNewLine + 1)..];
                }
                if (text.EndsWith("```", StringComparison.Ordinal))
                {
                    text = text[..^3];
                }
                text = text.Trim();
            }

            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return text[start..(end + 1)];
            }

            return text;
        }
    }
}
