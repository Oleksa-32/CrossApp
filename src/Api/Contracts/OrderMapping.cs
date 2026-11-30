using Core.Abstractions;
using Core.Domain;
using Core.Dto;
using CrossApp.Contracts;

namespace Api.Contracts;

/// <summary>
/// Єдине місце перетворень між доменом і HTTP-контрактом. Самі DTO з лабораторної 12 лежать у
/// спільному проєкті src/Contracts (його бачить і Blazor-клієнт), а мапінг лишився тут, в Api:
/// Contracts не залежить від Core, тож Web отримує формат JSON, але не доменну модель.
/// </summary>
public static class OrderMapping
{
    public static OrderResponse ToResponse(this Order order) => new(
        order.Id,
        order.CustomerId,
        order.CreatedOn,
        order.Status.ToString(),
        order.Lines
            .Select(line => new OrderLineResponse(
                line.ProductId, line.ProductName, line.UnitPrice, line.Quantity, line.LineTotal))
            .ToList(),
        order.Total);

    public static PagedResponse<OrderResponse> ToResponse(this PagedResult<Order> page) =>
        new(page.Items.Select(order => order.ToResponse()).ToList(), page.Total, page.Page, page.PageSize);

    /// <summary>Нове замовлення-чернетка; інваріанти ще раз перевіряють Order.Create і AddLine.</summary>
    public static Order ToNewOrder(this SaveOrderRequest request, string id, DateTime now)
    {
        Order order = Order.Create(id, request.Customer, request.CreatedAt ?? now);
        foreach (OrderLineDto line in request.ToLineDtos())
            order.AddLine(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity);
        return order;
    }

    /// <summary>Повна заміна наявного замовлення (PUT): нова версія з тим самим номером.</summary>
    public static Order ToRevisionOf(this SaveOrderRequest request, Order existing) =>
        existing.Revise(request.Customer, request.CreatedAt ?? existing.CreatedOn, request.ToLineDtos());

    private static IEnumerable<OrderLineDto> ToLineDtos(this SaveOrderRequest request) =>
        request.Lines.Select(line => new OrderLineDto(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity));
}
