using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Components.Forms;
using Web.Components.Shared;
using Web.Contracts;

namespace Web.Tests;

/// <summary>Модель форми: DataAnnotations, мапінг у контракт і розкладання серверних помилок по полях.</summary>
public sealed class OrderFormTests
{
    private static OrderFormModel TwoLines() => new()
    {
        Customer = "C-001",
        Lines =
        [
            new OrderLineFormModel { ProductId = "A-100", ProductName = "Цемент М400", UnitPrice = 185.5m, Quantity = 40 },
            new OrderLineFormModel { ProductId = "P-002", ProductName = "Пісок", UnitPrice = 60m, Quantity = 3 }
        ]
    };

    [Theory]
    [InlineData("Customer", "Customer", "Клієнт")]
    [InlineData("Lines[1].Quantity", "Quantity", "Рядок 2 · Кількість")]
    [InlineData("$.lines[0].productName", "ProductName", "Рядок 1 · Назва товару")]   // ключ з BadRequestExceptionHandler
    [InlineData("lines", "Lines", "Рядки")]
    public void Resolve_MapsServerKey_ToFormField(string key, string field, string label)
    {
        OrderFormModel model = TwoLines();

        (FieldIdentifier identifier, string text) = ServerValidator.Resolve(model, key);

        Assert.Equal(field, identifier.FieldName);
        Assert.Equal(label, text);
        object expectedOwner = key.Contains('[') ? model.Lines[key.Contains("[1]") ? 1 : 0] : model;
        Assert.Same(expectedOwner, identifier.Model);
    }

    [Theory]
    [InlineData("Lines[5].Quantity")]   // такого рядка вже немає на формі
    [InlineData("Discount")]            // поле, якого форма не має
    [InlineData("Lines[0].Unknown")]
    public void Resolve_UnknownPath_BecomesFormLevelError_WithRawKey(string key)
    {
        OrderFormModel model = TwoLines();

        (FieldIdentifier identifier, string text) = ServerValidator.Resolve(model, key);

        Assert.Same(model, identifier.Model);
        Assert.Equal("", identifier.FieldName);
        Assert.Equal(key, text);
    }

    [Fact]
    public void ToRequest_TrimsText_AndKeepsAllLines()
    {
        OrderFormModel model = TwoLines();
        model.Customer = "  C-001 ";
        model.Lines[0].ProductName = " Цемент М400 ";

        SaveOrderRequest request = model.ToRequest();

        Assert.Equal("C-001", request.Customer);
        Assert.Equal(2, request.Lines.Count);
        Assert.Equal(new SaveOrderLineRequest("A-100", "Цемент М400", 185.5m, 40), request.Lines[0]);
        Assert.Equal(7600m, model.PreviewTotal);
    }

    [Fact]
    public void From_Response_FillsEditableModel()
    {
        var response = new OrderResponse("O-1", "C-007", new DateTime(2026, 11, 30, 10, 0, 0), OrderStatuses.Draft,
            [new OrderLineResponse("A-100", "Цемент", 100m, 2, 200m)], 200m);

        OrderFormModel model = OrderFormModel.From(response);

        Assert.Equal(("C-007", response.CreatedAt), (model.Customer, model.CreatedAt));
        Assert.Equal(("A-100", 2), (model.Lines.Single().ProductId, model.Lines.Single().Quantity));
    }

    [Fact]
    public void DataAnnotations_OnLine_ReportEmptyIdAndNegativeQuantity()
    {
        var line = new OrderLineFormModel { ProductName = "Цемент", UnitPrice = 10m, Quantity = -1 };
        var results = new List<ValidationResult>();

        bool valid = Validator.TryValidateObject(line, new ValidationContext(line), results, validateAllProperties: true);

        Assert.False(valid);
        Assert.Equal(["ProductId", "Quantity"], results.SelectMany(result => result.MemberNames).Order());
    }

    [Fact]
    public void DataAnnotations_EmptyLines_IsFormError()
    {
        var model = new OrderFormModel { Customer = "C-001", Lines = [] };
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        Assert.Equal("Додайте хоча б один рядок.", Assert.Single(results).ErrorMessage);
    }
}
