using System.Globalization;

namespace Web.Components.Shared;

/// <summary>Формат чисел і дат для українського інтерфейсу незалежно від культури ОС сервера.</summary>
public static class Formats
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk-UA");

    public static string Money(decimal value) => value.ToString("N2", Culture) + " ₴";

    public static string Date(DateTime value) => value.ToString("dd.MM.yyyy HH:mm", Culture);
}
