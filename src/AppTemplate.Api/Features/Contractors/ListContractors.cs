using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Contractors;

public enum ContractorSort
{
    Name,
    Status,
}

public sealed record ListContractorsInput(
    IReadOnlyList<ContractorStatus>? Status = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    ContractorSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<ContractorSort>;

[Query(
    "list_contractors",
    "List contractors, by default ordered by name, with the last day that their gas registration and liability insurance cover, and how many jobs each has open. Search matches part of the name; status keeps contractors in any of the given statuses (active, suspended).",
    Permission = "contractors.read")]
public sealed class ListContractors : IQuery<ListContractorsInput, Page<ContractorSummaryDto>>
{
    private static readonly ListDefinition<Contractor, ListContractorsInput, ContractorSort> List =
        ListDefinition.For<Contractor, ListContractorsInput, ContractorSort>(c => c.Id)
            .Search(c => c.Name)
            .Filter(i => i.Status, c => c.Status)
            .Sort(ContractorSort.Name, c => c.Name)
            .Sort(ContractorSort.Status, c => c.Status)
            .Build();

    public async Task<OneOf<Page<ContractorSummaryDto>>> Run(ListContractorsInput input, ActionContext ctx)
    {
        var orders = ctx.Db.WorkOrders;
        return await List.ToPage(
            ctx.Db.Contractors.AsNoTracking(),
            input,
            c => new ContractorSummaryDto(
                c.Id.Value,
                c.Name.Value,
                c.Status,
                c.Certificates.Where(x => x.Kind == CertificateKind.GasRegistration).Max(x => (DateOnly?)x.ValidUntil),
                c.Certificates.Where(x => x.Kind == CertificateKind.LiabilityInsurance).Max(x => (DateOnly?)x.ValidUntil),
                orders.Count(w => w.ContractorId == c.Id && (w.Status == WorkOrderStatus.Assigned || w.Status == WorkOrderStatus.Planned))),
            ctx.CancellationToken);
    }
}
