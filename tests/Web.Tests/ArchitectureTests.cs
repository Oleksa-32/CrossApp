using Web.Services;

namespace Web.Tests;

/// <summary>
/// Лабораторна 13, додаткове завдання 2: Web знає лише HTTP-контракт Api (CrossApp.Contracts).
/// Посилання на Core чи Infrastructure означало б другий шлях до даних в обхід Api і друге
/// джерело правди для бізнес-правил (наприклад, перерахунок суми замовлення в браузері).
/// </summary>
public sealed class ArchitectureTests
{
    [Theory]
    [InlineData("Core")]
    [InlineData("Infrastructure")]
    [InlineData("Api")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.Data.Sqlite")]
    public void WebAssembly_DoesNotReference(string forbidden)
    {
        string[] references = typeof(OrdersApiClient).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? "")
            .ToArray();

        Assert.DoesNotContain(references, name =>
            name == forbidden || name.StartsWith(forbidden + ".", StringComparison.Ordinal));
        Assert.Contains("CrossApp.Contracts", references);
    }

    [Fact]
    public void ContractsAssembly_DependsOnNothingOfOurs()
    {
        string[] references = typeof(OrderResponse).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? "")
            .ToArray();

        Assert.DoesNotContain(references, name => name is "Core" or "Infrastructure" or "Api" or "Web");
    }
}
