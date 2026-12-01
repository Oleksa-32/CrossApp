using Core.Domain;
using Core.Dto;

namespace Core.Tests;

/// <summary>
/// Лабораторна 13: дані ззовні, що порушують інваріант сутності, дають DomainValidationException
/// з назвою поля (Api → 400), а недопустима дія в поточному стані — базовий DomainException (Api → 409).
/// </summary>
public sealed class DomainValidationTests
{
    private static readonly DateTime Date = new(2026, 11, 1, 10, 0, 0);

    [Fact]
    public void CreateDraft_ValidData_BuildsDraftWithTotalComputedInCore()
    {
        Order order = Order.CreateDraft("o-1", "c-1", Date,
            [new OrderLineDto("P-1", "Цемент", 185.5m, 40), new OrderLineDto("P-2", "Пісок", 10m, 3)]);

        Assert.Equal(("O-1", OrderStatus.Draft, 7450m), (order.Id, order.Status, order.Total));
    }

    [Fact]
    public void CreateDraft_EmptyCustomer_ThrowsDomainValidation_ForCustomerId()
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            Order.CreateDraft("O-1", " ", Date, [new OrderLineDto("P-1", "Цемент", 1m, 1)]));

        Assert.Equal("CustomerId", ex.Field);
        Assert.IsAssignableFrom<ArgumentException>(ex.InnerException);
    }

    [Theory]
    [InlineData(0, 1, "Lines[1].Quantity")]
    [InlineData(-5, 1, "Lines[1].Quantity")]
    [InlineData(1, -1, "Lines[1].UnitPrice")]
    public void CreateDraft_BadSecondLine_PointsToThatLineAndField(int quantity, decimal price, string field)
    {
        var ex = Assert.Throws<DomainValidationException>(() => Order.CreateDraft("O-1", "C-1", Date,
            [new OrderLineDto("P-1", "Цемент", 1m, 1), new OrderLineDto("P-2", "Пісок", price, quantity)]));

        Assert.Equal(field, ex.Field);
    }

    [Fact]
    public void Revise_DraftWithBadData_ThrowsDomainValidation_AndKeepsOriginal()
    {
        Order draft = Order.CreateDraft("O-1", "C-1", Date, [new OrderLineDto("P-1", "Цемент", 10m, 1)]);

        var ex = Assert.Throws<DomainValidationException>(() =>
            draft.Revise("C-1", Date, [new OrderLineDto("", "Цемент", 10m, 1)]));

        Assert.Equal("Lines[0].ProductId", ex.Field);
        Assert.Equal(10m, draft.Total);
    }

    [Fact]
    public void Revise_Confirmed_IsStateConflict_NotValidation()
    {
        Order order = Order.CreateDraft("O-1", "C-1", Date, [new OrderLineDto("P-1", "Цемент", 10m, 1)]);
        order.Confirm();

        // Навіть з некоректними даними спершу перевіряється стан: це 409, а не 400.
        var ex = Assert.Throws<DomainException>(() => order.Revise("", Date, []));
        Assert.IsNotType<DomainValidationException>(ex);
    }
}
