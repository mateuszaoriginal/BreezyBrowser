namespace WindBrowser;

/// <summary>
/// Losowy znak rozpoznawczy na jedno uruchomienie programu. Wstawiamy go tylko do własnych stron
/// (startowej i ustawień), a program przyjmuje od nich polecenia wyłącznie z tym znakiem.
/// Dzięki temu zwykła strona internetowa nie może udawać naszej strony i np. zmieniać ustawień.
/// </summary>
internal static class PageToken
{
    public static string Value { get; } = Guid.NewGuid().ToString("N");
}
