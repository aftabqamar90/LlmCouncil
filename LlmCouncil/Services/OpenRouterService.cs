using System.Net.Http.Headers;

namespace LlmCouncil.Services;

public class OpenRouterService : IOpenRouterService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public OpenRouterService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<string> QueryModelAsync(string model, string prompt, string apiKey)
    {
        var url = _configuration["OpenRouter:BaseUrl"];
        var requestMessage = new HttpRequestMessage(HttpMethod.Post, url);
        
        requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        // requestMessage.Headers.Add("HTTP-Referer", "https://llmcouncil.local"); // Optional

        var payload = new
        {
            model = model,
            messages = new[]
            {
                new { role = "user", content = prompt }
            }
        };

        requestMessage.Content = JsonContent.Create(payload);

        var response = await _httpClient.SendAsync(requestMessage);
        var responseString = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            // Throwing exception to be caught by controller or global handler, 
            // or we could return a result object. For now, let's throw simpler for this refactor.
            throw new HttpRequestException($"OpenRouter API Error: {response.StatusCode} - {responseString}");
        }

        return responseString;
    }
}
