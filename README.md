# Breezy Browser

Prosta przeglądarka na laptopa z Windows, oparta na silniku **Chromium** (Microsoft Edge **WebView2**), napisana w C# (.NET 8, WinForms).

![Breezy Browser](logo.png)

Wersja **1.1.0** dotyczy głównie wyglądu: strony startowej, pasków i ustawień. Wydana stabilna wersja to 1.0.1 (wtedy program nazywał się Wind Browser).

## Co potrafi

- karty (zaokrąglone, aktywna wyraźnie wyróżniona) i pasek adresu z ikoną bezpieczeństwa oraz przyciskiem wyszukiwania; Enter: adres (np. `wp.pl`, `https://...`) otwiera stronę, zwykły tekst jest szukany w wybranej wyszukiwarce,
- pasek zakładek (można go wyłączyć), historia, własna lista pobierania, blokowanie reklam i trackerów, menu „⋯” z najczęstszymi opcjami,
- motywy: Wietrzny (domyślny), Jasny, Ciemny, Systemowy i Szkło,
- strona startowa (`start.html`): statyczna tapeta, duży pasek wyszukiwania, zegar, skróty z zakładek, pogoda i kalendarz,
- profile (osobne zakładki, historia, hasła i ciasteczka), tłumaczenie stron, PDF-y w wbudowanej przeglądarce.

## Ustawienia (Ctrl+,)

- **Wygląd:** motyw, tapeta (Breezy, Zmierzch, Las, Grafit, Poranek albo własne zdjęcie z dysku), kolor akcentu, zaokrąglenie rogów.
- **Start:** pokaż/ukryj pole wyszukiwania, strona startowa, miasto do pogody, format zegara.
- **Wyszukiwanie:** Google (domyślnie), Bing, DuckDuckGo, Brave albo własny adres z `{query}`.
- **Karty i pasek:** pasek zakładek, położenie przycisku profilu (prawa lub lewa strona).
- **Ogólne:** blokada reklam, język tłumaczenia, folder pobierania, profil, czyszczenie danych, informacje o programie.

## Jak zbudować przez GitHub

1. Wgraj zawartość tego folderu do repozytorium na GitHubie (gałąź `main`).
2. Zakładka **Actions** → **Build Breezy Browser** uruchomi się sama (kilka minut).
3. W gotowym uruchomieniu pobierz z sekcji **Artifacts**:
   - `BreezyBrowser-Setup` – instalator,
   - `BreezyBrowser-Portable` – samo `BreezyBrowser.exe` w ZIP-ie.

Plik z regułami budowania to `.github/workflows/build.yml`, a skrypt instalatora to `WindBrowser.iss`.

## Budowanie lokalnie

Wymagane: Windows 10/11 i [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project WindBrowser.csproj
```

## Skróty

`Ctrl+T` nowa karta · `Ctrl+W` zamknij · `Ctrl+Tab` następna · `Ctrl+L` adres · `Ctrl+D` zakładka · `Ctrl+H` historia ·
`Ctrl+J` pobrane · `Ctrl+O` otwórz plik · `Ctrl+,` ustawienia · `F11` pełny ekran · `F12` narzędzia deweloperskie

## Gdzie są dane

Dane leżą w `%AppData%\BreezyBrowser`, a każdy profil w osobnym folderze `Profiles\<nazwa>` (tam jest też `settings.json` z ustawieniami tego profilu). Przy pierwszym uruchomieniu 1.1.0 dane z `%AppData%\WindBrowser` (wersja 1.0.x) są kopiowane do nowego folderu; stary folder zostaje bez zmian jako kopia zapasowa.

Nazwy plików projektu (`WindBrowser.csproj`, `WindBrowser.iss`, przestrzeń nazw `WindBrowser`) zostały celowo bez zmian. Plik `start.html` jest wkompilowany w program, więc nie trzeba go dołączać do `BreezyBrowser.exe`.
