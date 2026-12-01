namespace Infrastructure.Tests;

/// <summary>
/// Лабораторна 13, додаткове завдання 2: Infrastructure залежить лише всередину — від Core.
/// Ні HTTP (ASP.NET Core), ні точок входу (Api, Cli), ні клієнта (Web) вона не бачить.
/// </summary>
public sealed class ArchitectureTests
{
    [Theory]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Api")]
    [InlineData("Web")]
    [InlineData("Cli")]
    [InlineData("CrossApp.Contracts")]
    public void InfrastructureAssembly_DoesNotReferenceOuterLayers(string forbidden)
    {
        string[] references = typeof(EfOrderStore).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? "")
            .ToArray();

        Assert.DoesNotContain(references, name =>
            name == forbidden || name.StartsWith(forbidden + ".", StringComparison.Ordinal));
        Assert.Contains("Core", references);
    }
}
