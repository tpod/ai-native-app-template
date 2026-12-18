namespace AppTemplate.Domain.Common.Rules;

public enum SourceType
{
    Law,
    Regulation,

    /// <summary>A decision by a court or a supervisory authority.</summary>
    AuthorityDecision,
    IndustryCode,
    Contract,
    InternalDecision,
}
