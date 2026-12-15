# Breezy Browser

Prosta przeglądarka na laptopa z Windows, oparta na silniku **Chromium** (Microsoft Edge **WebView2**), napisana w C# (.NET 8, WinForms).

![Breezy Browser](logo.png)

Wersje 1.1.x dotyczą głównie wyglądu: strony startowej, pasków i ustawień. **1.1.2** naprawia błąd „Parameter is not valid” przy zamykaniu kart, dodaje turkusowy motyw Breezy, tapety dopasowane do motywów, kafelki na stronie startowej, foldery zakładek, nowe okna „Pobrane” i „O programie” oraz sprawdzanie aktualizacji.

## Co potrafi

- karty na samej górze okna (zaokrąglone, z płynnymi animacjami, przeciąganie kart, przyciski okna po prawej) i pasek adresu z ikoną bezpieczeństwa oraz przyciskiem wyszukiwania; Enter: adres (np. `wp.pl`, `https://...`) otwiera stronę, zwykły tekst jest szukany w wybranej wyszukiwarce,
- pasek zakładek (można go wyłączyć): ikony stron, foldery i „Inne zakładki”, przeciąganie w celu zmiany kolejności, upuszczanie adresu ze strony na pasek, menu prawego przycisku,
- historia, własne okno „Pobrane”, blokowanie reklam i trackerów, menu „⋯” i menu prawego przycisku w stylu Breezy,
- motywy: Breezy (domyślny, turkusowy), Wietrzny, Jasny, Ciemny, Systemowy i Szkło. Każdy ma własną tapetę, a w Ustawieniach tapetę można wybrać osobno („Zgodna z motywem” to pierwszy kafelek),
- strona startowa (`start.html`): tapeta z łukiem i delikatnym ruchem wiatru (można wyłączyć), duży pasek wyszukiwania, zegar, kafelki skrótów (dodawanie „+”, prawy przycisk: edytuj/usuń), pogoda i kalendarz,
- profile (osobne zakładki, historia, hasła i ciasteczka), tłumaczenie stron, PDF-y w wbudowanej przeglądarce,
- dziennik błędów: zamiast okna z wyjątkiem pojawia się mała informacja, a szczegóły trafiają do `%AppData%\BreezyBrowser\Logs`,
- sprawdzanie aktualizacji (Ustawienia i „O programie”).

## Ustawienia (Ctrl+,)

Ustawienia otwierają się w nowej karcie „Ustawienia”. To jedna długa strona z listą działów po lewej, w kolorach bieżącego motywu. Zmiany zapisują się i działają od razu, a przycisk „Przywróć domyślne” cofa wszystko. Plik `settings.html` jest wkompilowany w program.

- **Wygląd:** motyw, tapeta (Zgodna z motywem, Breezy, Niebo, Zmierzch, Las, Grafit, Poranek albo własne zdjęcie), animowane tło, kolor akcentu, zaokrąglenie rogów.
- **Start:** pokaż/ukryj pole wyszukiwania, strona startowa, miasto do pogody, format zegara.
- **Wyszukiwanie:** Google (domyślnie), Bing, DuckDuckGo, Brave albo własny adres z `{query}`.
- **Karty i pasek:** pasek zakładek, położenie przycisku profilu.
- **Ogólne:** blokada reklam, język tłumaczenia, folder pobierania, profil, czyszczenie danych, aktualizacje, dziennik błędów.

## Jak zbudować przez GitHub

1. Wgraj zawartość tego folderu do repozytorium na GitHubie (gałąź `main`).
   **Uwaga:** przeciąganie plików na stronę GitHuba pomija foldery i pliki zaczynające się od kropki. Plik `.github/workflows/build.yml` oraz `.gitignore` utwórz przez „Add file → Create new file” (wpisz ścieżkę z ukośnikami, np. `.github/workflows/build.yml`) i wklej zawartość.
2. Zakładka **Actions** → **Build Breezy Browser** uruchomi się sama (kilka minut). Numer wersji bierze z `WindBrowser.csproj` (`<Version>`), więc nazwy plików zawsze zgadzają się z wersją programu.
3. W gotowym uruchomieniu pobierz z sekcji **Artifacts**:
   - `BreezyBrowser-Setup` – instalator,
   - `BreezyBrowser-Portable` – samo `BreezyBrowser.exe` w ZIP-ie.

### Wydanie i aktualizacje w programie

Przycisk „Sprawdź aktualizacje” szuka najnowszego **wydania (Release)** na GitHubie i pobiera z niego plik `BreezyBrowser-Setup-x.y.z.exe`. Wydanie powstaje, gdy wypchniesz tag zaczynający się od `v`, np. `v1.1.2` (GitHub → Releases → Draft a new release → Create new tag). Instalator aktualizuje tylko wersję zainstalowaną z instalatora; wersja przenośna otwiera stronę wydania.

## Budowanie lokalnie

Wymagane: Windows 10/11 i [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project WindBrowser.csproj
```

## Skróty

`Ctrl+T` nowa karta · `Ctrl+W` zamknij · `Ctrl+Tab` następna · `Ctrl+L` adres · `Ctrl+D` zakładka · `Ctrl+H` historia ·
`Ctrl+J` pobrane · `Ctrl+O` otwórz plik · `Ctrl+,` ustawienia · `F11` pełny ekran · `F12` narzędzia deweloperskie

## Gdzie są dane

Dane leżą w `%AppData%\BreezyBrowser`, a każdy profil w osobnym folderze `Profiles\<nazwa>` (tam jest też `settings.json`, `bookmarks` i `tiles.json`). Poza profilami: `Icons` (zapamiętane ikony stron) i `Logs` (dziennik błędów). Przy pierwszym uruchomieniu wersji 1.1.x dane z `%AppData%\WindBrowser` (wersja 1.0.x) są kopiowane do nowego folderu; stary folder zostaje bez zmian jako kopia zapasowa.

Nazwy plików projektu (`WindBrowser.csproj`, `WindBrowser.iss`, przestrzeń nazw `WindBrowser`) zostały celowo bez zmian. Pliki `start.html` i `settings.html` są wkompilowane w program.

Instalator usuwa przy okazji stare skróty „Wind Browser” z pulpitu i menu Start. Instalacja jest zawsze per użytkownik (bez uprawnień administratora), dzięki czemu aktualizacja nadpisuje poprzednią wersję zamiast tworzyć drugą.
