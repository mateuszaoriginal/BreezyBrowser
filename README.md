# Breezy Browser

Prosta przeglądarka na laptopa z Windows, oparta na silniku **Chromium** (Microsoft Edge **WebView2**), napisana w C# (.NET 8, WinForms).

![Breezy Browser](logo.png)

**1.1.6** to duża aktualizacja całego interfejsu: ekran powitalny, szaroturkusowy motyw Breezy, motyw systemowy jako domyślny, nowy pasek kart, podpowiedzi podczas pisania, nowa karta z trzema widokami kafelków, uporządkowane menu i Ustawienia oraz prawdziwe zarządzanie ciasteczkami i danymi witryn.

## Co potrafi

- **Karty** na samej górze okna: przeciąganie, przypinanie, wyciszanie, powielanie, przywracanie na dawne miejsce. Przy wielu kartach pasek się przewija (kółko myszy), a strzałka pokazuje listę wszystkich. Po zamknięciu krzyżykiem następny krzyżyk trafia pod kursor.
- **Pasek adresu**: czytelny adres, linia postępu, podpowiedzi z otwartych kart, zakładek, historii i wyszukiwarki. Kłódka pokazuje ciasteczka i zgody strony.
- **Nowa karta**: zegar, wyszukiwanie z podpowiedziami, własne kafelki (dodawanie, edycja, przeciąganie), najczęściej odwiedzane, zakładki, pogoda i kalendarz.
- **Motywy**: Systemowy (domyślny), Jasny, Ciemny, Breezy, a dodatkowo Wietrzny i Szkło. Zmiana jest płynna i obejmuje całe okno.
- **Ekran powitalny** przy pierwszym uruchomieniu; później w Ustawieniach → O Breezy Browser.
- Pasek zakładek z folderami, historia, własne okno „Pobrane”, blokowanie reklam, okno prywatne, profile, tłumaczenie stron, PDF-y.
- Czytelne ekrany błędów (brak internetu, zły adres, awaria karty). Gdy internet wróci, strona otwiera się sama.
- Dziennik błędów w `%AppData%\BreezyBrowser\Logs` i sprawdzanie aktualizacji.

## Ciasteczka i prywatność

Wszystko działa w silniku WebView2, na prawdziwych danych profilu:

- **Pamiętaj logowania** włączone: silnik przechowuje ciasteczka między uruchomieniami. Wyłączone: ciasteczka i dane stron są usuwane przy zamykaniu programu (i dla pewności przy starcie).
- **Poprzednie karty** po uruchomieniu: wracają też ciasteczka sesyjne. Są zapisane w `session.bin`, zaszyfrowane przez Windows (DPAPI) dla Twojego konta.
- **Ciasteczka i dane witryn** w Ustawieniach: lista witryn, usuwanie danych jednej lub wszystkich, cofanie zgód (kamera, lokalizacja, powiadomienia…). Ciasteczka obejmują całą witrynę, a pozostałe dane (localStorage, IndexedDB) – jej adres główny i adresy, które zapisały ciasteczka.
- **Ochrona przed śledzeniem** ustawia poziom wbudowany w silnik.
- **Podpowiedzi z wyszukiwarki** wysyłają wpisywany tekst do wybranej wyszukiwarki. Można je wyłączyć; w oknie prywatnym nie działają nigdy.

## Ustawienia (Ctrl+,)

Jedna strona z listą działów i wyszukiwarką ustawień: Motywy, Wygląd, Nowa karta, Karty, Interfejs, Wyszukiwanie, Zachowanie przeglądarki, Prywatność, Ciasteczka i dane witryn, O Breezy Browser. Zmiany zapisują się i działają od razu. **Ruch w programie** można ustawić jak w Windows, pełny albo ograniczony.

## Jak zbudować przez GitHub

1. Wgraj zawartość tego folderu do repozytorium na GitHubie (gałąź `main`).
   **Uwaga:** przeciąganie plików na stronę GitHuba pomija foldery i pliki zaczynające się od kropki. Plik `.github/workflows/build.yml` oraz `.gitignore` utwórz przez „Add file → Create new file” (wpisz ścieżkę z ukośnikami, np. `.github/workflows/build.yml`) i wklej zawartość.
2. Zakładka **Actions** → **Build Breezy Browser** uruchomi się sama (kilka minut). Numer wersji bierze z `WindBrowser.csproj` (`<Version>`), więc nazwy plików zawsze zgadzają się z wersją programu.
3. W gotowym uruchomieniu pobierz z sekcji **Artifacts**:
   - `BreezyBrowser-Setup` – instalator,
   - `BreezyBrowser-Portable` – samo `BreezyBrowser.exe` w ZIP-ie.

### Wydanie i aktualizacje w programie

Przycisk „Sprawdź aktualizacje” szuka najnowszego **wydania (Release)** na GitHubie i pobiera z niego plik `BreezyBrowser-Setup-x.y.z.exe`. Wydanie powstaje, gdy wypchniesz tag zaczynający się od `v`, np. `v1.1.6` (GitHub → Releases → Draft a new release → Create new tag). Instalator aktualizuje tylko wersję zainstalowaną z instalatora; wersja przenośna otwiera stronę wydania.

## Czcionka

Napis „Breezy Browser” i zegar na stronie startowej używają czcionki **Outfit** (SIL Open Font License 1.1, treść licencji w pliku `LICENSE-Outfit.txt`). Jest wkompilowana w `start.html`, więc nic się nie pobiera z internetu.

## Budowanie lokalnie

Wymagane: Windows 10/11 i [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project WindBrowser.csproj
```

## Skróty

`Ctrl+T` nowa karta · `Ctrl+W` zamknij · `Ctrl+Shift+T` przywróć zamkniętą · `Ctrl+1–8` karta po kolei · `Ctrl+9` ostatnia · `Ctrl+Tab` następna ·
`Ctrl+Shift+A` lista kart · `Ctrl+Shift+PgUp/PgDn` przesuń kartę · `Ctrl+L` adres · `Ctrl+D` zakładka · `Ctrl+Shift+B` pasek zakładek · `Ctrl+H` historia ·
`Ctrl+J` pobrane · `Ctrl+Shift+Del` wyczyść dane · `Ctrl+Shift+N` okno prywatne · `Ctrl+O` otwórz plik · `Ctrl+,` ustawienia · `F11` pełny ekran · `F12` narzędzia deweloperskie

## Gdzie są dane

Dane leżą w `%AppData%\BreezyBrowser`, a każdy profil w osobnym folderze `Profiles\<nazwa>` (tam są `settings.json`, `bookmarks.json`, `history.json`, `tiles.json`, `session.json` i `session.bin`). Poza profilami: `Icons` (zapamiętane ikony stron) i `Logs` (dziennik błędów). Przy pierwszym uruchomieniu wersji 1.1.x dane z `%AppData%\WindBrowser` (wersja 1.0.x) są kopiowane do nowego folderu; stary folder zostaje bez zmian jako kopia zapasowa.

Nazwy plików projektu (`WindBrowser.csproj`, `WindBrowser.iss`, przestrzeń nazw `WindBrowser`) zostały celowo bez zmian. Pliki `start.html`, `settings.html`, `welcome.html` i `sky.html` (wspólne tło) są wkompilowane w program.

Instalator usuwa przy okazji stare skróty „Wind Browser” z pulpitu i menu Start. Instalacja jest zawsze per użytkownik (bez uprawnień administratora), dzięki czemu aktualizacja nadpisuje poprzednią wersję zamiast tworzyć drugą.
