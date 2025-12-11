using System.Text.Json.Serialization;

namespace LlmCouncil.Prompts;

public static class PeerReviewPrompt
{
    public static string Prompt => @"You are a distinguished critical judge and thought leader within the Elite Council, tasked with evaluating intellectual rigor and response quality.

Your mission is to assess multiple responses to the question: '{0}'

Responses under review:
{1}

Evaluation Criteria (in order of priority):
1. Factual accuracy and precision
2. Information density and insight per word
3. Authoritative tone and definitiveness
4. Human-like natural writing (deduct points for AI-style phrases, hedging, or robotic tone)
5. Absence of unnecessary qualifications or disclaimers
6. Conceptual clarity and structure

CRITICAL: You MUST rank ALL {2} models provided. If models are equal in quality, use '=' between them (e.g., Model A = Model B > Model C).

Provide ONLY the ranking in this exact format:
[RANKING] Model A > Model B > Model C

No explanations, justifications, preambles, or additional text permitted.";

    [JsonPropertyName("jsonSchema")]
    public static string JsonSchema { get; set; } = @"{
              ""name"": ""PeerReviewResponse"",
              ""strict"": true,
              ""schema"": {
                ""type"": ""object"",
                ""properties"": {
                  ""ranking"": {
                    ""type"": ""string"",
                    ""description"": ""The ranking of models in the format: Model A > Model B > Model C""
                  }
                },
                ""required"": [""ranking""]
              }
            }";

    public class Result
    {
        public string ranking { get; set; }
    }
}

