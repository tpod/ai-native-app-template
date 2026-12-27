using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Contractors;

public readonly record struct ContractorId : IValueObject<ContractorId, Guid>
{
    private ContractorId(Guid value) => Value = value;

    public Guid Value { get; }

    public static ContractorId From(Guid value) => new(value);

    public static ContractorId FromTrusted(Guid value) => new(value);

    /// <summary>The group of the people who sign in for the firm.</summary>
    public AccessGroup ToAccessGroup() => AccessGroup.FromTrusted($"contractor:{Value:D}");
}
