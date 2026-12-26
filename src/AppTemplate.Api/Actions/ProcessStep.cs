namespace AppTemplate.Api.Actions;

/// <summary>
/// The step of a longer process that a change belongs to, stated by the app's code. It says what plan the change
/// follows, not what set it off: that is the <see cref="Cause"/>.
/// </summary>
/// <param name="Process">A stable name of the process, e.g. <c>first-response</c>.</param>
/// <param name="Version">The version of the process definition.</param>
/// <param name="Step">The step's name within the process, e.g. <c>escalate</c>.</param>
/// <param name="Instance">Which run of the process, when it has an id.</param>
public sealed record ProcessStep(string Process, int Version, string Step, string? Instance = null);
