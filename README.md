# Wind Browser 1.0.1

Prosta przeglądarka na laptopa z Windows, oparta na silniku **Chromium** (Microsoft Edge **WebView2**).

![Wind Browser](WindBrowser/Assets/logo.png)

## Co nowego w 1.0.1

- **Pasek kart** z półokrągłymi kartami, ikonami stron, przyciskiem „+”, menu prawego przycisku (duplikuj, zamknij pozostałe), Ctrl+Shift+T przywraca zamkniętą kartę
- **Półokrągły pasek adresu** z ikoną kłódki i gwiazdką zakładki
- **Pasek zakładek** (Ctrl+D, prawy przycisk: zmień nazwę, usuń; nadmiar w menu »)
- **Historia** (Ctrl+H) z wyszukiwarką i grupowaniem po dniach
- **Pobieranie plików** (Ctrl+J): własna lista z postępem, folder do wyboru w Ustawieniach
- **Blokowanie reklam i trackerów** (tarcza na pasku, licznik zablokowanych zapytań)
- **4 motywy**: Wietrzny, Jasny, Ciemny i Szkło (przezroczysty akryl, Windows 11)
- **Nowa strona startowa**: wietrzne animowane tło, zegar, wyszukiwarka, pogoda (Open-Meteo), kalendarz, skróty do zakładek
- **Profile**: osobne zakładki, historia, hasła i ciasteczka; przełączanie z przycisku profilu
- **Tłumaczenie stron** (Menu → Przetłumacz stronę), **PDF-y** w wbudowanej przeglądarce (Ctrl+O otwiera plik z dysku)
- **Hasła i autouzupełnianie**: wbudowany menedżer Chromium
- **Instalator** `WindBrowser-Setup-1.0.1.exe`

Wersja 1.0.1 jest wciąż prosta: blokada reklam działa na wbudowanej liście domen (nie jest to pełny EasyList),
a przeglądanie zapisanych haseł i czat z innymi to plany na kolejne wersje.

## Jak zbudować przez GitHub

1. Wrzuć zawartość tego folderu do nowego repozytorium na GitHubie (gałąź `main`).
2. Zakładka **Actions** → **Build Wind Browser** uruchomi się sama (kilka minut).
3. W gotowym uruchomieniu pobierz z sekcji **Artifacts**:
   - `WindBrowser-Setup` – instalator,
   - `WindBrowser-Portable` – samo `WindBrowser.exe` w ZIP-ie.

Oficjalne wydanie (Releases): `git tag v1.0.1 && git push origin v1.0.1`.

## Budowanie lokalnie

Wymagane: Windows 10/11 i [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project WindBrowser
```

## Skróty

`Ctrl+T` nowa karta · `Ctrl+W` zamknij · `Ctrl+Tab` następna · `Ctrl+L` adres · `Ctrl+D` zakładka · `Ctrl+H` historia ·
`Ctrl+J` pobrane · `Ctrl+O` otwórz plik · `Ctrl+,` ustawienia · `F11` pełny ekran · `F12` narzędzia deweloperskie

Dane profilu: `%AppData%\WindBrowser\Profiles\<nazwa>`.
