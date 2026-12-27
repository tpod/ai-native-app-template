using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.WorkOrders;

public static class WorkOrderTopics
{
    public static readonly Topic Visits = new("visits", "Visits");

    public static readonly Topic Costs = new("costs", "Costs");
}
