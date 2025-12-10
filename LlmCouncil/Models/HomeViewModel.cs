namespace LlmCouncil.Models;

public class HomeViewModel
{
    public List<string> AvailableModels { get; set; } = new();
    public List<string> SelectedModels { get; set; } = new();
    public string? SelectedChiefJustice { get; set; }
}
