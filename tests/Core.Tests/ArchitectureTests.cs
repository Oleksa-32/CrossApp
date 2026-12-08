using System.Reflection;
using System.Xml.Linq;
using Core.Domain;

namespace Core.Tests;

/// <summary>
/// Лабораторна 13, додаткове завдання 2: тест-«вартовий» архітектури. Падає, щойно Core почне
/// залежати від зовнішнього шару чи технології — навіть якщо компілятор і решта тестів мовчать.
/// Дві перевірки доповнюють одна одну:
/// <list type="bullet">
/// <item>рефлексія — збірки, на які РЕАЛЬНО посилається IL Core.dll (типи, що використано в коді);</item>
/// <item>Core.csproj — заявлені пакети і проєкти (пакет без жодного використання в IL не видно, але
/// він уже тягне транзитивні залежності й спокушає ним скористатися).</item>
/// </list>
/// </summary>
public sealed class ArchitectureTests
{
    // Core — найвнутрішній шар: ні EF/SQL, ні HTTP/ASP.NET, ні Blazor, ні наших зовнішніх проєктів.
    public static TheoryData<string> ForbiddenPrefixes =>
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Data.Sqlite",
        "System.Data",
        "Microsoft.AspNetCore",
        "Scalar.AspNetCore",
        "FluentValidation",
        "Microsoft.Extensions.Hosting",
        "Infrastructure",
        "Api",
        "Web",
        "Cli",
        "CrossApp.Contracts",
    ];

    private static readonly Assembly CoreAssembly = typeof(Order).Assembly;

    [Theory]
    [MemberData(nameof(ForbiddenPrefixes))]
    public void CoreAssembly_DoesNotReference(string forbidden)
    {
        string[] offenders = CoreAssembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? "")
            .Where(name => name == forbidden || name.StartsWith(forbidden + ".", StringComparison.Ordinal))
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"Core посилається на {string.Join(", ", offenders)}. Залежності мають бути спрямовані всередину: " +
            "абстракцію оголошує Core, реалізацію дає Infrastructure, склеює Api (DI).");
    }

    [Fact]
    public void CoreProject_HasNoProjectReferences_AndNoForbiddenPackages()
    {
        XDocument project = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Core", "Core.csproj"));

        Assert.Empty(project.Descendants("ProjectReference"));
        string[] packages = project.Descendants("PackageReference")
            .Select(package => (string?)package.Attribute("Include") ?? "")
            .ToArray();
        foreach (string forbidden in ForbiddenPrefixes)
            Assert.DoesNotContain(packages, package => package.StartsWith(forbidden, StringComparison.Ordinal));
    }

    [Fact]
    public void CoreAbstractions_AreImplementedOutsideOfCore_ForAsyncStore()
    {
        // Інверсія залежностей: інтерфейс сховища для Api — у Core, а реалізації в самому Core немає.
        Type contract = typeof(Abstractions.IAsyncOrderStore);

        Assert.True(contract.IsInterface);
        Assert.DoesNotContain(CoreAssembly.GetTypes(), type => type.IsClass && contract.IsAssignableFrom(type));
    }

    // Корінь репозиторію — каталог з CrossApp.sln, вище за bin/Debug/net10.0 тестів.
    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CrossApp.sln")))
                return dir.FullName;
        }

        throw new InvalidOperationException("Не знайдено CrossApp.sln вище за каталог тестів.");
    }
}
