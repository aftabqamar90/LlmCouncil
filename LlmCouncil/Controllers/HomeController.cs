using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using LlmCouncil.Models;
using LlmCouncil.Services;
using LlmCouncil.Models.DTOs.Home;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Diagnostics.Metrics;
using System.Reflection;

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
        var aliases = new Dictionary<string, string>();
        var reverseAliases = new Dictionary<string, string>();
        var aliasList = new List<string>();
        var exampleRankingParts = new List<string>();
        char currentAlias = 'A';

        foreach (var model in request.Answers.Keys)
        {
            string alias = $"Model {currentAlias}";
            aliases[model] = alias;
            reverseAliases[alias] = model;
            aliasList.Add($"{alias}: {request.Answers[model]}");
            exampleRankingParts.Add(alias);
            currentAlias++;
        }

        var answersText = string.Join("\n\n", aliasList);

        // Create dynamic example ranking based on actual model count
        // For 2 models: "Model A > Model B"
        // For 3 models: "Model A > Model B > Model C"
        var exampleRanking = string.Join(" > ", exampleRankingParts);

        string promptTemplate = _configuration["Prompts:PeerReview"] ??
            throw new InvalidOperationException("PeerReview prompt not configured.");

        // Format with: {0}=question, {1}=answers, {2}=count, {3}=example ranking
        string formattedPrompt = string.Format(promptTemplate,
            request.Question,
            answersText,
            request.Answers.Count,
            exampleRanking);

        try
        {
            var llmResponse = await _openRouterService.QueryModelAsync(
                request.JudgeModel,
                formattedPrompt,
                apiKey);

            // 3. Parse Ranking and Calculate Scores
            if (!llmResponse.Contains("[RANKING]"))
            {
                return StatusCode(500, new
                {
                    error = "Failed to parse ranking. The judge model did not return a valid ranking format.",
                    raw = llmResponse
                });
            }

            // Extract ranking part more robustly
            var rankingStartIndex = llmResponse.IndexOf("[RANKING]") + "[RANKING]".Length;
            var remainingText = llmResponse.Substring(rankingStartIndex).Trim();
            var rankingPart = remainingText.Split('\n')[0].Trim();

            var scoreResults = new List<string>();
            var maxScore = request.Answers.Count;
            var processedModels = new HashSet<string>();

            // Split by '>' for ranking levels
            var rankedGroups = rankingPart.Split('>').Select(s => s.Trim()).ToList();
            int currentScore = maxScore;

            foreach (var group in rankedGroups)
            {
                // Handle tied models (Model A = Model B)
                var tiedAliases = group.Split('=').Select(s => s.Trim()).ToList();

                foreach (var alias in tiedAliases)
                {
                    var cleanAlias = alias.Trim();

                    if (reverseAliases.ContainsKey(cleanAlias))
                    {
                        var realModelName = reverseAliases[cleanAlias];
                        var shortName = realModelName.Split('/').Last();
                        scoreResults.Add($"{shortName}: {currentScore}");
                        processedModels.Add(cleanAlias);
                    }
                    else
                    {
                        return StatusCode(500, new
                        {
                            error = $"Unknown model alias '{cleanAlias}' in ranking.",
                            raw = llmResponse,
                            rankingPart = rankingPart,
                            expectedAliases = reverseAliases.Keys.ToList()
                        });
                    }
                }

                currentScore--;
            }

            // Validate all models were ranked
            if (processedModels.Count != request.Answers.Count)
            {
                var missingModels = reverseAliases.Keys.Except(processedModels).ToList();
                return StatusCode(500, new
                {
                    error = "Not all models were included in the ranking.",
                    missing = string.Join(", ", missingModels),
                    processed = string.Join(", ", processedModels),
                    expected = request.Answers.Count,
                    actual = processedModels.Count,
                    raw = llmResponse
                });
            }

            var finalOutput = string.Join("\n", scoreResults);

            return Json(new
            {
                scores = finalOutput,
                review = llmResponse
            });
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(500, new { error = $"HTTP request failed: {ex.Message}" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                error = $"An error occurred: {ex.Message}",
                details = ex.ToString()
            });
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


