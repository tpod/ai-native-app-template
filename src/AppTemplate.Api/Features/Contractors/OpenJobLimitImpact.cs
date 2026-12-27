using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Settings;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Contractors;

/// <summary>Says in a change_setting preview how many contractors already have more open jobs than the proposed limit.</summary>
public sealed class OpenJobLimitImpact : ISettingImpact
{
    public string SettingName => ContractorSettings.OpenJobLimit.Name;

    public async Task<string?> Describe(string currentText, string proposedText, SettingScope? scope, ActionContext ctx)
    {
        var limit = int.Parse(proposedText, CultureInfo.InvariantCulture);
        var contractors = ctx.Db.Contractors.AsNoTracking();
        if (scope is not null)
        {
            var id = ContractorId.From(scope.Id);
            contractors = contractors.Where(c => c.Id == id);
        }

        var orders = ctx.Db.WorkOrders;
        var over = await contractors.CountAsync(
            c => orders.Count(w => w.ContractorId == c.Id && (w.Status == WorkOrderStatus.Assigned || w.Status == WorkOrderStatus.Planned)) > limit, ctx.CancellationToken);
        return over switch
        {
            0 => null,
            1 => $"1 contractor already has more than {proposedText} open jobs.",
            _ => $"{over} contractors already have more than {proposedText} open jobs.",
        };
    }
}
