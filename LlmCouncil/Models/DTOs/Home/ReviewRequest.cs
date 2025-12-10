namespace LlmCouncil.Models.DTOs.Home;

public class ReviewRequest
{
    public string JudgeModel { get; set; }
    public string Question { get; set; }
    public Dictionary<string, string> Answers { get; set; }
}
