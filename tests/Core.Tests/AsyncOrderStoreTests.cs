using Core.Abstractions;
using Core.Domain;
using Core.Dto;

namespace Core.Tests;

/// <summary>
/// Лабораторна 10: сторінка з пошуком і сортуванням (OrderPageQuery) і доменне правило PUT
/// «змінювати можна лише чернетку» (Order.Revise). Тести адаптера SynchronizedOrderStore
/// видалено разом із ним у лабораторній 13: з тижня 11 Api працює через EfOrderStore.
/// </summary>
public sealed class AsyncOrderStoreTests
{
    [Fact]
    public void PageQuery_FiltersByProductName_AndSortsNewestFirst()
    {
        Order older = TestData.Build("O-OLD", "C-1", OrderStatus.Draft, (TestData.Laptop(), 1));
        Order newer = Order.Create("O-NEW", "C-2", TestData.Date.AddDays(1));
        newer.AddLine(TestData.Laptop(), 1);
        Order other = TestData.Build("O-X", "C-3", OrderStatus.Draft, (TestData.Cable(), 1));

        PagedResult<Order> page = new OrderPageQuery(Search: "ноут").Apply(new[] { older, other, newer }.AsQueryable());

        Assert.Equal(2, page.Total);
        Assert.Equal(["O-NEW", "O-OLD"], page.Items.Select(order => order.Id));
    }

    [Fact]
    public void PageQuery_SkipsPreviousPages()
    {
        IQueryable<Order> orders = TestData.Orders().AsQueryable();   // 5 замовлень з однаковою датою

        PagedResult<Order> page = new OrderPageQuery(Page: 2, PageSize: 2).Apply(orders);

        Assert.Equal(5, page.Total);
        Assert.Equal(["O-MID", "O-SMALL"], page.Items.Select(order => order.Id));   // порядок за id
    }

    [Theory]   // лабораторна 12, додаткове завдання 2: той самий порядок, що й у EfOrderStore
    [InlineData(OrderSortField.Total, false, new[] { "O-C", "O-A", "O-B" })]
    [InlineData(OrderSortField.Total, true, new[] { "O-B", "O-A", "O-C" })]
    [InlineData(OrderSortField.Customer, false, new[] { "O-B", "O-C", "O-A" })]
    [InlineData(OrderSortField.Id, true, new[] { "O-C", "O-B", "O-A" })]
    public void PageQuery_SortsByChosenField_AndDirection(OrderSortField field, bool descending, string[] expected)
    {
        Order a = TestData.Build("O-A", "C-3", OrderStatus.Draft, (TestData.Cable(), 5));    // 500
        Order b = TestData.Build("O-B", "C-1", OrderStatus.Draft, (TestData.Laptop(), 1));   // найдорожче
        Order c = TestData.Build("O-C", "C-2", OrderStatus.Draft, (TestData.Cable(), 1));    // 100

        PagedResult<Order> page = new OrderPageQuery(Sort: new OrderSort(field, descending))
            .Apply(new[] { a, b, c }.AsQueryable());

        Assert.Equal(expected, page.Items.Select(order => order.Id));
    }

    [Fact]
    public void Revise_Draft_ReturnsNewVersion_WithSameIdAndDate()
    {
        Order draft = TestData.Build("O-1", "C-1", OrderStatus.Draft, (TestData.Cable(), 1));

        Order revised = draft.Revise("c-2", draft.CreatedOn, [new OrderLineDto("P-MOU", "Миша", 2500m, 2)]);

        Assert.Equal(("O-1", "C-2", 5000m), (revised.Id, revised.CustomerId, revised.Total));
        Assert.Equal(100m, draft.Total);   // початковий об'єкт не змінено
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Cancelled)]
    public void Revise_NotDraft_ThrowsDomainException(OrderStatus status)
    {
        Order order = TestData.Build("O-1", "C-1", status, (TestData.Cable(), 1));

        Assert.Throws<DomainException>(() =>
            order.Revise("C-1", order.CreatedOn, [new OrderLineDto("P-CAB", "Кабель", 100m, 1)]));
    }
}
