namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>The planned run an in-process call executes, and the claim it runs under.</summary>
internal sealed record ScheduledAttempt(Guid RunId, int Attempt);
