using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Polly;
using Polly.Retry;
using Polly.Fallback;
using Polly.Wrap;

namespace LlmCouncil.Services;

public class OpenRouterService : IOpenRouterService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly IAsyncPolicy<HttpResponseMessage> _policy;

    public OpenRouterService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;

        var retryPolicy = Policy<HttpResponseMessage>
            .Handle<HttpRequestException>()
            .OrResult(r => !r.IsSuccessStatusCode)
            .WaitAndRetryAsync(3, attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)));

        var fallbackPolicy = Policy<HttpResponseMessage>
            .Handle<Exception>()
            .FallbackAsync(new HttpResponseMessage
            {
                StatusCode = System.Net.HttpStatusCode.ServiceUnavailable,
                Content = new StringContent("{\"error\": \"OpenRouter unavailable\"}")
            });

        _policy = Policy.WrapAsync(fallbackPolicy, retryPolicy);
    }

    public async Task<string?> QueryModelAsync(string model, string prompt, string apiKey)
    {
        var response = await _policy.ExecuteAsync(async () =>
        {
            var url = _configuration["OpenRouter:BaseUrl"];
            var requestMessage = new HttpRequestMessage(HttpMethod.Post, url);
            requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            var payload = new
            {
                model = model,
                messages = new[]
                {
                    new { role = "user", content = prompt }
                }
            };

            requestMessage.Content = JsonContent.Create(payload);

            var httpResponse = await _httpClient.SendAsync(requestMessage);

            if (!httpResponse.IsSuccessStatusCode)
            {
                var errorContent = await httpResponse.Content.ReadAsStringAsync();
                throw new HttpRequestException($"OpenRouter API Error: {httpResponse.StatusCode} - {errorContent}");
            }

            return httpResponse;
        });

        var responseString = await response.Content.ReadAsStringAsync();

        var json = JsonDocument.Parse(responseString);
        if (json.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            var message = choices[0].GetProperty("message");
            if (message.TryGetProperty("content", out var content))
            {
                var contentString = content.GetString();
                if (string.IsNullOrWhiteSpace(contentString))
                {
                    throw new HttpRequestException("OpenRouter API returned empty response");
                }
                return contentString;
            }
        }

        throw new HttpRequestException("OpenRouter API response missing expected structure");
    }
}