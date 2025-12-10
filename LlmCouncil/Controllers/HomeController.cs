using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using LlmCouncil.Models;
using LlmCouncil.Services;

namespace LlmCouncil.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IConfiguration _configuration;
    private readonly IOpenRouterService _openRouterService;

    public HomeController(ILogger<HomeController> logger, IConfiguration configuration, IOpenRouterService openRouterService)
    {
        _logger = logger;
        _configuration = configuration;
        _openRouterService = openRouterService;
    }

    public IActionResult Index()
    {
        var models = _configuration.GetSection("OpenRouter:Models").Get<List<string>>() ?? new List<string>();

        var viewModel = new HomeViewModel
        {
            AvailableModels = models
        };

        return View(viewModel);
    }

    [HttpPost]
    public async Task<IActionResult> PhaseOne([FromBody] QueryRequest request)
    {
        // 1. Try to get key from Cookie
        string? apiKey = Request.Cookies["openRouterKey"];

        // 2. Fallback to AppSettings
        if (string.IsNullOrEmpty(apiKey))
        {
            apiKey = _configuration["OpenRouter:ApiKey"];
        }

        if (string.IsNullOrEmpty(apiKey) || apiKey == "YOUR_OPENROUTER_API_KEY_HERE")
        {
            return BadRequest(new { error = "API Key not configured. Please set it in the UI (Key icon) or appsettings.json." });
        }

        try
        {
            
            string formattedPrompt = $@"You are part of an elite council of the world's sharpest minds.

Answer the user's question in 2–5 ultra-concise, high-density sentences only.
No greeting, no disclaimer, no hedging, no 'it depends', no 'as an AI', no moralising, or meta-commentary.
Write exactly like the final Wikipedia paragraph on the topic would read — factual, dense, authoritative.

Question: {request.Prompt}

Answer:";

            var result = await _openRouterService.QueryModelAsync(request.Model, formattedPrompt, apiKey);
            return Content(result, "application/json");
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
