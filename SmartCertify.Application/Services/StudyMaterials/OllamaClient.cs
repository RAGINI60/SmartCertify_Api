using System;
using System.Net.Http.Json;          // PostAsJsonAsync / GetFromJsonAsync / ReadFromJsonAsync
using System.Text.Json;              // JsonSerializerOptions
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;


namespace SmartCertify.Application.Services;

public class OllamaClient( ILogger<OllamaClient> logger, HttpClient http,IOptions<OllamaOptions> options) : IEmbeddingService,IAiHealthService,IChatLlmService
{
    // Ollama replies in lowercase JSON ("embeddings"); this lets it match our C# property "Embeddings"
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
     private readonly OllamaOptions _opt = options.Value;
    public Task<float[][]> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct)
    =>EmbedAsync(texts.Select(t=>_opt.DocumentPrefix+t).ToList(),ct);

    public async Task<float[]> EmbedQueryAsync(string text, CancellationToken ct)
     => (await EmbedAsync(new[] { _opt.QueryPrefix + text }, ct))[0];

    private async Task<float[][]> EmbedAsync(IReadOnlyList<string> input, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("api/embed", new { model = _opt.EmbedModel, input }, ct);    
        await EnsureSuccessAsync(response, ct);

        var body = await response.Content.ReadFromJsonAsync<EmbedResponse>(JsonOptions, ct);
        if (body?.Embeddings is null || body.Embeddings.Length != input.Count)
            throw new InvalidOperationException("Ollama returned an unexpected number of embeddings.");
        return body.Embeddings;
    }

     private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var error = await response.Content.ReadAsStringAsync(ct);   // e.g. {"error":"model 'x' not found, try pulling it first"}
        throw new HttpRequestException($"Ollama returned {(int)response.StatusCode}: {error}", null, response.StatusCode);
    }

    // ----- Health Check -----
    public async Task<AiHealthDto> CheckAsync(CancellationToken ct)
    {
        var result = new AiHealthDto
         { BaseUrl = _opt.BaseUrl, 
         ChatModel = _opt.ChatModel, 
         EmbedModel = _opt.EmbedModel 
         };

        try
        {
            var tags=await http.GetFromJsonAsync<TagsResponse>("api/tags", JsonOptions, ct);
            var installed= tags?.Models?.Select(m=>m.Name).ToList()??new List<string>();
            // if ollama is running, the models are installed, and the model names match, then we are healthy
            result.Reachable= true;
            result.ChatModelInstalled= Isinstalled(installed,_opt.ChatModel);
            result.EmbedModelInstalled= Isinstalled(installed,_opt.EmbedModel);
        }
        catch( Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
           result.Error=ex.Message; 
        }

        return result;
    }
   
    // Ollama lists "nomic-embed-text" as "nomic-embed-text:latest"
   private static bool Isinstalled(IReadOnlyList<string> installed, string model) =>
        installed.Any(n => n.Equals(model, StringComparison.OrdinalIgnoreCase) ||
                           n.Equals(model + ":latest", StringComparison.OrdinalIgnoreCase));

    
        // ---------- Chat with structured JSON output ----------
    public async Task<T> GenerateJsonAsync<T>(string systemPrompt, string userPrompt, JsonObject jsonSchema, CancellationToken ct)
    {
        const int maxAttempts = 2;   // small models occasionally produce broken JSON; one retry fixes most cases
        for(int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var request=new
            {
                model=_opt.ChatModel,
                stream=false,  // wait for the full answer then deserialize it 
                format=jsonSchema, // constraint the output to this schema only
                options = new
                {
                    temperature=_opt.Temperature,num_ctx=_opt.ContextWindow
                },
                messages = new[]
                {
                    new{role="system",content=systemPrompt},
                    new{role="user",content=userPrompt}
                }
            };

            using var response=await http.PostAsJsonAsync("api/chat",request,ct);
            await EnsureSuccessAsync(response,ct);
            
            // Reponse 
            var body= await response.Content.ReadFromJsonAsync<ChatResponse>(JsonOptions,ct);
            var content=body?.Message?.Content??string.Empty;

            try
            {
                var result=JsonSerializer.Deserialize<T>(content,JsonOptions);
                if(result is not null) return result;
            }

            catch(JsonException ex)
            {
              logger.LogWarning(ex, "Model returned invalid JSON (attempt {Attempt}/{Max})", attempt, maxAttempts);
 
            }
        };
        throw new InvalidOperationException(
            $"The model '{_opt.ChatModel}' did not return valid JSON after {maxAttempts} attempts. Try another ChatModel (e.g. qwen2.5:7b).");
    }

    private sealed record TagsResponse(List<OllamaModel>? Models);
  private sealed record OllamaModel(string Name);

 // we need to convert the recived respnse i.e. json to some readable format so we create a record for that and then we can use it to convert the json to that record
  private sealed record EmbedResponse(float[][]? Embeddings);
  private sealed record ChatResponse(ChatMessage? Message);
   private sealed record ChatMessage(string Role, string Content);

}
