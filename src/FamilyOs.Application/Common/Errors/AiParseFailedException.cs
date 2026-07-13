namespace FamilyOs.Application.Common.Errors;

/// <summary>
/// The AI provider's response could not be parsed as the expected JSON shape, even after the
/// one corrective retry (06-ai-minoseg-vegrehajtasi-terv F3). Thrown only by extractors with no
/// safe "graceful default" (structured data — deadlines/tasks/classify/facets): an empty result
/// would be indistinguishable from "genuinely nothing found". Caught by AiJobExecutor and
/// surfaces as AiProcessingJob.ErrorMessage, so admin tooling can tell "0 found" apart from
/// "couldn't understand the response".
/// </summary>
public sealed class AiParseFailedException : InfrastructureException
{
    public AiParseFailedException(string message) : base(message)
    {
    }
}
