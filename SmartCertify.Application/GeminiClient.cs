using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;

namespace SmartCertify.Application.Services;

public class GeminiClient(HttpClient http, IOptions<GeminiOptions> options, ILogger<GeminiClient> logger)
    : IEmbeddingService, IAiHealthService, IChatLlmService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly GeminiOptions _opt = options.Value;

    // ----- Embeddings (Gemini uses taskType instead of the "search_document:" prefixes) -----
    public Task<float[][]> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct)
        => EmbedAsync(texts, "RETRIEVAL_DOCUMENT", ct);

    public async Task<float[]> EmbedQueryAsync(string text, CancellationToken ct)
        => (await EmbedAsync(new[] { text }, "RETRIEVAL_QUERY", ct))[0];

    private async Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, string taskType, CancellationToken ct)
    {
        var body = new
        {
            requests = texts.Select(t => new
            {
                model = $"models/{_opt.EmbedModel}",
                content = new { parts = new[] { new { text = t } } },
                taskType,
                outputDimensionality = _opt.EmbedDimensions
            })
        };
        using var response = await PostWithRetryAsync($"models/{_opt.EmbedModel}:batchEmbedContents", body, ct);
        await EnsureSuccessAsync(response, ct);

        var result = await response.Content.ReadFromJsonAsync<BatchEmbedResponse>(JsonOptions, ct);
        if (result?.Embeddings is null || result.Embeddings.Count != texts.Count)
            throw new InvalidOperationException("Gemini returned an unexpected number of embeddings.");
        return result.Embeddings.Select(e => e.Values).ToArray();
    }

    // ----- Chat with forced JSON output -----
    public async Task<T> GenerateJsonAsync<T>(string systemPrompt, string userPrompt, JsonObject jsonSchema, CancellationToken ct)
    {
        var generationConfig = new Dictionary<string, object>
        {
            ["temperature"] = _opt.Temperature,
            ["responseMimeType"] = "application/json",
            ["responseJsonSchema"] = jsonSchema      // same schema you pass to Ollama
        };
        // Without this, Gemini 3 "thinks" a lot first - on messy PDF text that can take minutes per call
        if (!string.IsNullOrWhiteSpace(_opt.ThinkingLevel))
            generationConfig["thinkingConfig"] = new { thinkingLevel = _opt.ThinkingLevel };

        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = systemPrompt } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = userPrompt } } } },
            generationConfig
        };
        using var response = await PostWithRetryAsync($"models/{_opt.ChatModel}:generateContent", body, ct, throttle: true);
        await EnsureSuccessAsync(response, ct);

        var result = await response.Content.ReadFromJsonAsync<GenerateResponse>(JsonOptions, ct);
        var candidate = result?.Candidates?.FirstOrDefault();
        // The answer can be split across several parts; skip any "thought" parts
        var json = string.Concat((candidate?.Content?.Parts ?? new()).Where(p => p.Thought != true).Select(p => p.Text));
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException($"Gemini returned no content (finishReason: {candidate?.FinishReason ?? "unknown"}).");
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
               ?? throw new InvalidOperationException("Gemini returned JSON that did not match the schema.");
    }

    // ----- Health check -----
    public async Task<AiHealthDto> CheckAsync(CancellationToken ct)
    {
        var result = new AiHealthDto { BaseUrl = _opt.BaseUrl, ChatModel = _opt.ChatModel, EmbedModel = _opt.EmbedModel };
        try
        {
            result.ChatModelInstalled = await ModelExistsAsync(_opt.ChatModel, ct);
            result.EmbedModelInstalled = await ModelExistsAsync(_opt.EmbedModel, ct);
            result.Reachable = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            result.Error = ex.Message;
        }
        return result;
    }

    private async Task<bool> ModelExistsAsync(string model, CancellationToken ct)
    {
        using var r = await http.GetAsync($"models/{model}", ct);
        if (r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            await EnsureSuccessAsync(r, ct);   // bad or missing API key shows up as Error
        return r.IsSuccessStatusCode;
    }

    // ----- Throttle: stay under the requests-per-minute limit instead of hitting 429 -----
    // static = shared by every GeminiClient instance (a new one is created per job/request)
    private static readonly SemaphoreSlim ThrottleLock = new(1, 1);
    private static DateTime _nextChatSlotUtc = DateTime.MinValue;

    private async Task WaitForChatSlotAsync(CancellationToken ct)
    {
        if (_opt.MaxRequestsPerMinute <= 0) return;   // 0 = no limit (paid tier)
        await ThrottleLock.WaitAsync(ct);
        try
        {
            var wait = _nextChatSlotUtc - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _nextChatSlotUtc = DateTime.UtcNow + TimeSpan.FromSeconds(60.0 / _opt.MaxRequestsPerMinute);
        }
        finally { ThrottleLock.Release(); }
    }

    // Google puts the exact wait in the 429 body: "retryDelay": "37s"
    private static TimeSpan? ParseRetryDelay(string errorBody)
    {
        var match = Regex.Match(errorBody, "\"retryDelay\"\\s*:\\s*\"(\\d+(?:\\.\\d+)?)s\"");
        return match.Success
            ? TimeSpan.FromSeconds(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            : null;
    }

    // 429 = rate limit (common on the free tier), 500/503 = Gemini busy, timeout = one slow answer.
    // Wait and try again instead of failing the whole PDF.
    private async Task<HttpResponseMessage> PostWithRetryAsync(string url, object body, CancellationToken ct, bool throttle = false)
    {
        for (int attempt = 1; ; attempt++)
        {
            if (throttle) await WaitForChatSlotAsync(ct);

            HttpResponseMessage response;
            try
            {
                response = await http.PostAsJsonAsync(url, body, ct);
            }
            // HttpClient.Timeout fired (not the app shutting down): one slow answer - just ask again
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt < _opt.MaxRetries)
            {
                logger.LogWarning("Gemini call {Url} timed out after {Minutes} min (attempt {Attempt}/{Max}), retrying",
                    url, _opt.RequestTimeoutMinutes, attempt, _opt.MaxRetries);
                continue;
            }

            var retryable = response.StatusCode is HttpStatusCode.TooManyRequests
                or HttpStatusCode.ServiceUnavailable or HttpStatusCode.InternalServerError;
            if (!retryable || attempt >= _opt.MaxRetries) return response;

            var delay = response.Headers.RetryAfter?.Delta;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                // Daily quota used up: waiting a few seconds won't help, so stop now with a clear message
                if (error.Contains("PerDay", StringComparison.OrdinalIgnoreCase))
                {
                    response.Dispose();
                    throw new HttpRequestException(
                        "Gemini daily free-tier quota is used up (it resets at midnight Pacific time). " +
                        "Retry tomorrow, enable billing in Google AI Studio, or switch AiProvider to Ollama.",
                        null, HttpStatusCode.TooManyRequests);
                }
                delay ??= ParseRetryDelay(error);
            }
            delay = (delay ?? TimeSpan.FromSeconds(10 * Math.Pow(2, attempt - 1))) + TimeSpan.FromSeconds(1); // +1s safety margin
            logger.LogWarning("Gemini returned {Status} for {Url} (attempt {Attempt}/{Max}), waiting {Delay}s",
                (int)response.StatusCode, url, attempt, _opt.MaxRetries, delay.Value.TotalSeconds);
            response.Dispose();
            await Task.Delay(delay.Value, ct);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var error = await response.Content.ReadAsStringAsync(ct);
        throw new HttpRequestException($"Gemini returned {(int)response.StatusCode}: {error}", null, response.StatusCode);
    }

    private sealed record BatchEmbedResponse(List<EmbeddingValues>? Embeddings);
    private sealed record EmbeddingValues(float[] Values);
    private sealed record GenerateResponse(List<Candidate>? Candidates);
    private sealed record Candidate(Content? Content, string? FinishReason);
    private sealed record Content(List<Part>? Parts);
    private sealed record Part(string? Text, bool? Thought);
}