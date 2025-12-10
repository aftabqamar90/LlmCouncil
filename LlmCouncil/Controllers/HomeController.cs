using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using LlmCouncil.Models;

namespace LlmCouncil.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IConfiguration _configuration;

    public HomeController(ILogger<HomeController> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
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
    public async Task<IActionResult> QueryModel([FromBody] QueryRequest request)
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

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
        // client.DefaultRequestHeaders.Add("HTTP-Referer", "https://llmcouncil.local"); // Optional for OpenRouter ranking

        var payload = new
        {
            model = request.Model,
            messages = new[]
            {
                new { role = "user", content = request.Prompt }
            }
        };

        var response = await client.PostAsJsonAsync("https://openrouter.ai/api/v1/chat/completions", payload);
        var responseString = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            return StatusCode((int)response.StatusCode, responseString);
        }

        return Content(responseString, "application/json");
    }

    public class QueryRequest
    {
        public string Model { get; set; }
        public string Prompt { get; set; }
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
