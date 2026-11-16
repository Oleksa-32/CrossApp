using Api.Contracts;
using Core.Abstractions;
using FluentValidation;

namespace Api.Validation;

/// <summary>Межі параметрів пагінації: некоректна сторінка — 400, а не порожня відповідь.</summary>
public sealed class ListOrdersQueryValidator : AbstractValidator<ListOrdersQuery>
{
    public const int SearchMaxLength = 100;

    public ListOrdersQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Номер сторінки починається з 1.");

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, OrderPageQuery.MaxPageSize)
            .WithMessage($"Розмір сторінки — від 1 до {OrderPageQuery.MaxPageSize}.");

        RuleFor(query => query.Search)
            .MaximumLength(SearchMaxLength).WithMessage($"Рядок пошуку — до {SearchMaxLength} символів.");
    }
}
