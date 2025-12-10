namespace LlmCouncil.Models.DTOs.Home;

public class SynthesisRequest
{
    public string ChiefJusticeModel { get; set; }
    public string Question { get; set; }
    public Dictionary<string, string> PhaseOneAnswers { get; set; }
    public Dictionary<string, string> PhaseTwoReviews { get; set; }
}
