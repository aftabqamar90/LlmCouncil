using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using LlmCouncil.Models;
using LlmCouncil.Services;
using LlmCouncil.Models.DTOs.Home;
using System.Collections.Generic;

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
    public async Task<IActionResult> PhaseOne([FromBody] Models.DTOs.Home.QueryRequest request)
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

            string promptTemplate = _configuration["Prompts:EliteCouncil"] ?? "Default Prompt: {0}";
            string formattedPrompt = string.Format(promptTemplate, request.Prompt);

            var result = await _openRouterService.QueryModelAsync(request.Model, formattedPrompt, apiKey);
            return Content(result, "application/json");
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> PhaseTwo([FromBody] ReviewRequest request)
    {
        // 1. Get API Key
        string? apiKey = Request.Cookies["openRouterKey"];
        if (string.IsNullOrEmpty(apiKey))
        {
            apiKey = _configuration["OpenRouter:ApiKey"];
        }

        if (string.IsNullOrEmpty(apiKey) || apiKey == "YOUR_OPENROUTER_API_KEY_HERE")
        {
            return BadRequest(new { error = "API Key not configured." });
        }

        // 2. Anonymize and Construct Prompt
        var aliases = new Dictionary<string, string>(); // ModelName -> Alias (Model A)
        var reverseAliases = new Dictionary<string, string>(); // Alias -> ModelName
        var aliasList = new List<string>();

        char currentAlias = 'A';
        foreach (var model in request.Answers.Keys)
        {
            string alias = $"Model {currentAlias}";
            aliases[model] = alias;
            reverseAliases[alias] = model;
            aliasList.Add($"{alias}: {request.Answers[model]}");
            currentAlias++;
        }

        var answersText = string.Join("\n\n", aliasList);

        string promptTemplate = _configuration["Prompts:PeerReview"] ?? "Review: {0}\n\n{1}";
        string formattedPrompt = string.Format(promptTemplate, request.Question, answersText);

        try
        {
            var llmResponse = await _openRouterService.QueryModelAsync(request.JudgeModel, formattedPrompt, apiKey);

            // 3. Parse Ranking and Calculate Scores
            // Expected format: "[RANKING] Model A > Model C > Model B"
            var scoreResults = new List<string>();
            var maxScore = request.Answers.Count;

            if (llmResponse.Contains("[RANKING]"))
            {
                var rankingPart = llmResponse.Split("[RANKING]")[1].Split('\n')[0].Trim();
                var rankedAliases = rankingPart.Split('>').Select(s => s.Trim()).ToList();

                int currentScore = maxScore;
                foreach (var alias in rankedAliases)
                {
                    // Clean alias just in case (remove punctuation etc if needed)
                    var cleanAlias = alias.Trim();
                    if (reverseAliases.ContainsKey(cleanAlias))
                    {
                        var realModelName = reverseAliases[cleanAlias];
                        var shortName = realModelName.Split('/').Last();
                        scoreResults.Add($"{shortName}: {currentScore}");
                        currentScore--;
                    }
                }
            }
            else
            {
                // Fallback if format is missed: return raw response or 0? 
                // Let's just return raw response for debugging if parsing fails.
                return Content($"Failed to parse ranking. Raw: {llmResponse}");
            }

            // Prepare final output string
            var finalOutput = string.Join("\n", scoreResults);
            // Return JSON with scores and raw review
            var jsonResult = new
            {
                scores = finalOutput,
                review = llmResponse
            };
            return Json(jsonResult);
            // Note: removed previous Content returns
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> PhaseThree([FromBody] SynthesisRequest request)
    {
        // 1. Get API Key
        string? apiKey = Request.Cookies["openRouterKey"];
        if (string.IsNullOrEmpty(apiKey))
        {
            apiKey = _configuration["OpenRouter:ApiKey"];
        }
        if (string.IsNullOrEmpty(apiKey) || apiKey == "YOUR_OPENROUTER_API_KEY_HERE")
        {
            return BadRequest(new { error = "API Key not configured." });
        }

        // 2. Build Phase 1 text
        var phaseOneLines = new List<string>();
        foreach (var kvp in request.PhaseOneAnswers)
        {
            phaseOneLines.Add($"Model: {kvp.Key}\nAnswer: {kvp.Value}");
        }
        var phaseOneText = string.Join("\n\n", phaseOneLines);

        // 3. Build Phase 2 reviews text
        var phaseTwoLines = new List<string>();
        foreach (var kvp in request.PhaseTwoReviews)
        {
            phaseTwoLines.Add($"Model: {kvp.Key}\nReview: {kvp.Value}");
        }
        var phaseTwoText = string.Join("\n\n", phaseTwoLines);

        // 4. Construct synthesis prompt
        var promptTemplate = _configuration["Prompts:ChiefJusticeSynthesis"] ?? "Synthesis: {0} {1} {2}";
        var formattedPrompt = string.Format(promptTemplate, request.Question, phaseOneText, phaseTwoText);

        try
        {
            var result = await _openRouterService.QueryModelAsync(request.ChiefJusticeModel, formattedPrompt, apiKey);
            // Extract content from OpenRouter response JSON
            var content = result;
            // If the response is a JSON with choices, attempt to parse
            try
            {
                var json = System.Text.Json.JsonDocument.Parse(result);
                if (json.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var message = choices[0].GetProperty("message");
                    if (message.TryGetProperty("content", out var cnt))
                    {
                        content = cnt.GetString();
                    }
                }
                throw new Exception();
            }
            catch
            {
                // If parsing fails, keep raw result
            }
            return Content(content, "application/json");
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


