namespace LlmCouncil.Services;

public interface IOpenRouterService
{
    Task<string> QueryModelAsync(string model, string prompt, string apiKey);
}
