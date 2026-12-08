using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Web.Components.Shared;

/// <summary>
/// Показує помилки 400 від Api біля відповідних полів EditForm (завдання 6–7). Сервер повертає
/// словник errors із ключами-шляхами: "Customer", "Lines[0].Quantity" (FluentValidation) або
/// "$.lines[0].quantity" (тіло не розібралося). Компонент проходить шлях по моделі форми, знаходить
/// об'єкт і властивість — FieldIdentifier(model.Lines[0], "Quantity") — і кладе повідомлення у
/// власний ValidationMessageStore. Тоді &lt;ValidationMessage For="() =&gt; line.Quantity" /&gt; і червона
/// рамка поля працюють так само, як для помилок DataAnnotations.
/// Помилку поля прибирає перша ж зміна цього поля, усі — нове надсилання форми.
/// </summary>
public sealed partial class ServerValidator : ComponentBase, IDisposable
{
    private EditContext? _context;
    private ValidationMessageStore? _store;

    [CascadingParameter]
    private EditContext? CurrentEditContext { get; set; }

    protected override void OnParametersSet()
    {
        if (CurrentEditContext is null)
            throw new InvalidOperationException($"{nameof(ServerValidator)} має бути всередині EditForm.");

        // Нова модель (перехід /orders/new → /orders/{id}) — новий EditContext: переприв'язатися.
        if (ReferenceEquals(CurrentEditContext, _context))
            return;

        Detach();
        _context = CurrentEditContext;
        _store = new ValidationMessageStore(_context);
        _context.OnValidationRequested += OnValidationRequested;
        _context.OnFieldChanged += OnFieldChanged;
    }

    /// <summary>
    /// Розкладає помилки по полях. Повертає список «Поле: повідомлення» для загального блоку над формою
    /// (перелік полів з 400 — вимога завдання 7), включно з ключами, яких на формі немає.
    /// </summary>
    public IReadOnlyList<string> DisplayErrors(IReadOnlyDictionary<string, string[]> errors)
    {
        if (_context is null || _store is null)
            return [];

        _store.Clear();
        var summary = new List<string>();
        foreach ((string key, string[] messages) in errors)
        {
            (FieldIdentifier field, string label) = Resolve(_context.Model, key);
            _store.Add(field, messages);
            summary.AddRange(messages.Select(message => $"{label}: {message}"));
        }

        _context.NotifyValidationStateChanged();
        return summary;
    }

    public void Clear()
    {
        _store?.Clear();
        _context?.NotifyValidationStateChanged();
    }

    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e) => _store?.Clear();

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e) => _store?.Clear(e.FieldIdentifier);

    /// <summary>
    /// "Lines[1].Quantity" → (model.Lines[1], "Quantity") з підписом «Рядок 2 · Кількість».
    /// Регістр не важить ("$.lines[1].quantity" — те саме поле). Шлях, якого немає в моделі
    /// (поле, якого форма не має), — помилка рівня форми: FieldIdentifier(model, "").
    /// </summary>
    public static (FieldIdentifier Field, string Label) Resolve(object model, string key)
    {
        string path = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        object current = model;
        var labels = new List<string>();
        string[] segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < segments.Length; i++)
        {
            Match match = SegmentPattern().Match(segments[i]);
            PropertyInfo? property = match.Success
                ? current.GetType().GetProperty(match.Groups["name"].Value,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                : null;
            if (property is null)
                return (new FieldIdentifier(model, string.Empty), key);

            bool last = i == segments.Length - 1;
            bool indexed = match.Groups["index"].Success;
            if (last && !indexed)
            {
                labels.Add(DisplayName(property));
                return (new FieldIdentifier(current, property.Name), string.Join(" · ", labels));
            }

            object? value = property.GetValue(current);
            if (indexed)
            {
                int index = int.Parse(match.Groups["index"].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (value is not IList list || index >= list.Count || list[index] is not { } item)
                    return (new FieldIdentifier(model, string.Empty), key);
                labels.Add($"Рядок {index + 1}");
                if (last)   // помилка самого рядка ("Lines[0]": "Рядок не може бути null") — на поле списку
                    return (new FieldIdentifier(current, property.Name), string.Join(" · ", labels));
                current = item;
            }
            else if (value is not null)
            {
                labels.Add(DisplayName(property));
                current = value;
            }
            else
            {
                return (new FieldIdentifier(model, string.Empty), key);
            }
        }

        return (new FieldIdentifier(model, string.Empty), key);
    }

    private static string DisplayName(PropertyInfo property) =>
        property.GetCustomAttribute<System.ComponentModel.DataAnnotations.DisplayAttribute>()?.GetName() ?? property.Name;

    [GeneratedRegex(@"^(?<name>[A-Za-z_][A-Za-z0-9_]*)(\[(?<index>\d+)\])?$")]
    private static partial Regex SegmentPattern();

    private void Detach()
    {
        if (_context is null)
            return;
        _context.OnValidationRequested -= OnValidationRequested;
        _context.OnFieldChanged -= OnFieldChanged;
        _store?.Clear();
    }

    public void Dispose() => Detach();
}
