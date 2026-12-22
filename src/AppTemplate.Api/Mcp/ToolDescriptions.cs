using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Api.Mcp;

/// <summary>Agent-facing descriptions of the tools (MCP) and operations (OpenAPI) generated for an action.</summary>
public static class ToolDescriptions
{
    public const string PreviewPrefix = ActionRegistry.PreviewPrefix;

    /// <summary>Added to every query that returns a <see cref="Page{TRow}"/>.</summary>
    public const string PagedNote = "Returns one page, not the whole list: total is the number of matching rows on all pages. Narrow with search and filters before reading more pages (page, pageSize up to 100). includeCounts adds the number of rows per filter option.";

    /// <summary>
    /// The description of <paramref name="tool"/>, which is <c>preview_{name}</c> or <c>{name}</c> of <paramref name="d"/>:
    /// the action description, a note for a paged list, a preview note for preview tools, the possible error codes, and for execute tools
    /// the previewToken and user-confirmation requirement.
    /// </summary>
    public static string For(ActionDescriptor d, string tool)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(tool);

        var isPreview = d.Kind == ActionKind.Mutation && string.Equals(tool, PreviewPrefix + d.Name, StringComparison.Ordinal);
        var isExecute = d.Kind == ActionKind.Mutation && !isPreview;
        List<string> parts = [d.Description];

        if (d.OutputType is { IsGenericType: true } output && output.GetGenericTypeDefinition() == typeof(Page<>))
        {
            parts.Add(PagedNote);
        }

        if (isPreview)
        {
            parts.Add($"Preview only: saves nothing and returns summary, changes, sideEffects, warnings and the previewToken for {d.Name}.");
        }

        if (d.Rules.Count > 0)
        {
            parts.Add($"Business rules: {string.Join(" ", d.Rules.Select(Describe))} list_rules shows their sources.");
        }

        var codes = d.ErrorCodes.Where(c => isExecute || c != ErrorMetadata.For(typeof(RuleAcknowledgementRequired)).Code).ToList();
        if (codes.Count > 0)
        {
            parts.Add($"Possible error codes: {string.Join(", ", codes)}.");
        }

        if (isExecute)
        {
            parts.Add($"Requires previewToken from preview_{d.Name}. Show the user the preview summary and changes and get their confirmation before calling this tool. Pass an optional reason saying why; it is stored in history.");
        }

        return string.Join(" ", parts);
    }

    private static string Describe(BusinessRule rule)
        => $"{rule.Id} ({(rule is SoftRule ? "soft, needs acknowledgedRules and a reason" : "hard, blocks")}): {rule.Statement}";
}
