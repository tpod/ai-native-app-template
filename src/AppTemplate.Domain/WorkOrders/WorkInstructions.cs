using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.WorkOrders;

/// <summary>What the contractor should do, in the officer's words. The contractor never sees those of the tenant.</summary>
public sealed record WorkInstructions : IValueObject<WorkInstructions, string>
{
    public const int MaxLength = 2000;

    private WorkInstructions(string value) => Value = value;

    public string Value { get; }

    public static OneOf<WorkInstructions, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "work_instructions", "Instructions", MaxLength).MapT0(text => new WorkInstructions(text));

    public static WorkInstructions FromTrusted(string value) => new(value);
}
