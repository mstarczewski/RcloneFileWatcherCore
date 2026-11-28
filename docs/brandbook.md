# Brandbook — Uniwersalny System Wizualny „Blueprint Clear”

Kompletny, niezależny od domeny system projektowy (Design System) do budowania spójnych wizualnie aplikacji webowych, desktopowych, paneli administracyjnych, stron wizytówkowych oraz dokumentacji.

Możesz skopiować ten plik do dowolnego nowego repozytorium (również jako kontekst dla asystenta AI) razem z paczką czcionek i plikiem `tokens.css` z sekcji 9.

---

## 1. Filozofia i zasady optyczne

System łączy **techniczną precyzję rysunku kreślarskiego** z **ciepłą, papierową czytelnością dokumentów**:

1. **Zero czystej czerni (`#000000`) i czystej bieli (`#FFFFFF`)** — w trybie jasnym tłem jest ciepła, złamana biel papieru (`#FAF9F6`), a tekstem głęboki grafit (`#1C1E21`), co eliminuje efekt halacji. W trybie ciemnym bazą jest stonowany grafit (`#121212` / `#1E1E1E`) z miękką szarością tekstu (`#E6E6E6`).
2. **Kontrast WCAG AAA ($\ge 7:1$)** dla tekstu głównego i barw semantycznych na kartach. Tekst pomocniczy spełnia min. WCAG AA ($\ge 4,5:1$).
3. **Zdesaturowane barwy semantyczne bez aberracji chromatycznej** — na ciemnym tle czerwień (`#FF9E9B`), zieleń (`#6EE7B7`) i błękit (`#93C5FD`) są celowo rozbielone i zdesaturowane, dzięki czemu nie rozmywają się i nie męczą wzroku.
4. **Ostra, techniczna geometria** — w aplikacjach roboczych zaokrąglenia są minimalne (`4px` / `2px`), ikony mają kwadratowe zakończenia linii (`square` / `miter`), a kluczowe sekcje i komunikaty podkreśla **lewa belka akcentowa `4px`**.
5. **Trzy spójne konteksty w jednym języku**:
   - **Aplikacja robocza** (`light` / `dark` / `auto`, stały ciemny pasek boczny jako kotwica nawigacji),
   - **Strona wizytówkowa / Landing** (`blueprint` — głęboki granat `#070C18`, siatka kreślarska, delikatne ziarno papieru),
   - **Dokumentacja / Instrukcja** (ciepły papier `#F6F5F0` / ciemny granat `#070C18`, gotowa do druku).
6. **Offline-first** — wszystkie kroje pisma hostowane lokalnie w `.woff2` (licencja SIL OFL 1.1), bez zapytań do zewnętrznych CDN-ów.

---

## 2. Architektura rodziny aplikacji (co jest stałe, a co się zmienia)

| Warstwa | Wspólna dla wszystkich aplikacji (NIE zmieniaj) | Indywidualna dla aplikacji (możesz dostosować) |
|---|---|---|
| **Tła, powierzchnie, ramki, tekst** | Cała paleta neutralna (`--bg`, `--surface*`, `--border`, `--text*`, `--sidebar-*`) | — |
| **Typografia i skala** | `Barlow` + `Barlow Semi Condensed` + `IBM Plex Mono`, `tabular-nums` | — |
| **Geometria i komponenty** | Promienie `4px`/`2px`, lewa belka `4px`, tabele, alerty, ikony kreślarskie `1.5px` | — |
| **Znak / Logo** | Kafelek `64×64`, `rx="15"`, siatka wewnętrzna `4×4` | Inicjał / symbol ułożony z kafelków + kolor 1 kafelka wyróżniającego |
| **Kolor akcentu** | Domyślny **Kobalt** (`#1D3B6E` / `#93C5FD`) | Opcjonalny akcent główny z tabeli 3.3 albo akcent wtórny `--brand-accent` |
| **Wordmark (nazwa)** | `Barlow Semi Condensed 700`, `letter-spacing: 0.03em` | Dwuczłonowa nazwa z wyróżnieniem drugiego członu gradientem |

---

## 3. Paleta kolorów

### 3.1. Aplikacja — Motyw jasny (domyślny / dokumentowy / druk)

| Token CSS | HEX / Wartość | Zastosowanie |
|---|---|---|
| `--bg` | `#FAF9F6` | Tło główne strony (ciepła, złamana biel) |
| `--surface` | `#F0EFEA` | Karty, panele, sekcje nagłówkowe |
| `--surface-2` | `#E6E4DD` | Nagłówki tabel, boksy podsumowań, paski podziału |
| `--surface-3` | `#DDDAD0` | Stany `hover`, neutralne chipy, kod inline |
| `--border` | `#CFCBC2` | Obramowania kart, pól i separatorów |
| `--text` | `#1C1E21` | Tekst główny i nagłówki |
| `--text-2` | `#4A4F55` | Tekst drugorzędny, etykiety w tabelach |
| `--muted` | `#5E6368` | Tekst pomocniczy, metadane, daty (kontrast 5,3:1 na `#F0EFEA`) |
| `--accent` | `#1D3B6E` | Główny akcent (domyślny kobalt): przyciski primary, linki, belki `4px` |
| `--accent-2` | `#2B549A` | Jaśniejszy odcień akcentu: gradienty, aktywne obramowania |
| `--accent-soft` | `#EBF0F9` | Delikatne tło akcentowe: ikony KPI, chipy, zaznaczenia, focus ring |
| `--on-accent` | `#FAF9F6` | Tekst na tle `--accent` |
| `--pos` / `--pos-soft` | `#165B3F` / `#E7F4EE` | Sukces, wzrost, potwierdzenie |
| `--neg` / `--neg-soft` | `#8F2424` / `#F9EBEB` | Błąd, spadek, akcja destrukcyjna |
| `--warn` / `--warn-soft` | `#7A460A` / `#FCF2E3` | Ostrzeżenie, stan wymagający uwagi, etykiety wyróżnione |
| `--info` / `--info-soft` | `#164B70` / `#EAF3F9` | Informacja neutralna |
| `--brand-accent` / `-2` | `#8F2424` / `#B8423A` | Opcjonalny akcent wtórny marki (np. drugi człon nazwy, sekcje krytyczne) |

**Stały ciemny pasek boczny (w trybie jasnym) oraz motyw PWA:**
- `--sidebar-bg`: `#141B26` *(także `theme_color` i `background_color` w `manifest.webmanifest`)*
- `--sidebar-text`: `#D0D7E2` · `--sidebar-muted`: `#7F8EA3`
- `--sidebar-active`: `rgb(147 197 253 / 16%)` + pasek `inset 3px 0 0 #93C5FD`

---

### 3.2. Aplikacja — Motyw ciemny (`dark` oraz `auto` przy `prefers-color-scheme: dark`)

| Token CSS | HEX / Wartość | Zastosowanie |
|---|---|---|
| `--bg` | `#121212` | Tło główne strony |
| `--surface` | `#1E1E1E` | Karty i panele |
| `--surface-2` | `#191919` | Nagłówki tabel, podpola w kartach |
| `--surface-3` | `#262626` | Stany `hover`, chipy neutralne |
| `--border` | `#333333` | Obramowania kart i pól |
| `--text` | `#E6E6E6` | Tekst główny |
| `--text-2` | `#B0B0B0` | Tekst drugorzędny |
| `--muted` | `#9A9A9A` | Tekst pomocniczy i metadane |
| `--accent` | `#93C5FD` | Główny akcent (jasny kobalt, kontrast $\ge 7:1$) |
| `--accent-2` | `#BFDBFE` | Jaśniejszy odcień / `hover` |
| `--accent-soft` | `#162338` | Tło ikon KPI, aktywnych pól i chipów |
| `--on-accent` | `#0F1A2C` | Ciemny tekst na jasnych przyciskach `--accent` |
| `--pos` / `--pos-soft` | `#6EE7B7` / `#113326` | Sukces, wzrost |
| `--neg` / `--neg-soft` | `#FF9E9B` / `#3B1818` | Błąd, strata, usuwanie (tekst na pełnym przycisku: `#2A1010`) |
| `--warn` / `--warn-soft` | `#FCD34D` / `#382B0E` | Ostrzeżenie, uwaga |
| `--info` / `--info-soft` | `#7DD3FC` / `#112A38` | Informacja |
| `--brand-accent` / `-2` | `#FF9E9B` / `#FFC9C6` | Akcent wtórny marki |
| `--sidebar-bg` | `#171717` | Tło paska bocznego |
| `--sidebar-text` / `--sidebar-muted` | `#C8C8C8` / `#8F8F8F` | Tekst paska bocznego |
| `--sidebar-active` | `rgb(147 197 253 / 14%)` | Aktywna pozycja menu (+ pasek `inset 3px 0 0 var(--accent)`) |

**Karta wyróżniona (`.kpi.hero`) — jednakowa w obu motywach:**
- Tło: `linear-gradient(135deg, #162B50, #1D3B6E)` *(dla innych wariantów akcentu: gradient dwóch najciemniejszych odcieni wybranego motywu)*.
- Tekst: `#EBF0F9`, etykiety: `#B8C9E6`, semantyka na ciemnym tle: pozytywna `#A7F3D0`, negatywna `#FFCDCB`, ostrzeżenie `#FCD34D`.

---

### 3.3. Gotowe warianty akcentu dla różnych aplikacji (opcjonalne)

Jeśli chcesz rozróżniać aplikacje kolorem przewodnim (zachowując 100% tej samej optyki WCAG AAA i neutralnych teł), podmień wyłącznie zestaw 4 zmiennych akcentowych (`--accent`, `--accent-2`, `--accent-soft`, `--on-accent`):

| Wariant (sugerowane domeny) | Jasny: `--accent` / `--accent-2` / `--accent-soft` | Ciemny: `--accent` / `--accent-2` / `--accent-soft` / `--on-accent` |
|---|---|---|
| **Kobalt** *(domyślny — analityka, finanse, narzędzia systemowe)* | `#1D3B6E` / `#2B549A` / `#EBF0F9` | `#93C5FD` / `#BFDBFE` / `#162338` / `#0F1A2C` |
| **Szmaragd** *(dom, zdrowie, nawyki, ekologia)* | `#165B3F` / `#1F7A52` / `#E7F4EE` | `#6EE7B7` / `#A7F3D0` / `#113326` / `#0F2A1F` |
| **Morski / Cyjan** *(homelab, sieci, media, podróże)* | `#164B70` / `#0E7490` / `#EAF3F9` | `#7DD3FC` / `#BAE6FD` / `#112A38` / `#0D2330` |
| **Indygo / Śliwka** *(notatki, wiedza, kreatywność, AI)* | `#4C3585` / `#6D4FA8` / `#F1ECFA` | `#C4B5FD` / `#DDD6FE` / `#23193B` / `#19102E` |
| **Bursztyn** *(warsztat, energia, logistyka, zadania)* | `#7A460A` / `#A15E0E` / `#FCF2E3` | `#FCD34D` / `#FDE68A` / `#382B0E` / `#2E2307` |
| **Karmin** *(bezpieczeństwo, archiwa, monitoring awarii)* | `#8F2424` / `#B8423A` / `#F9EBEB` | `#FF9E9B` / `#FFC9C6` / `#3B1818` / `#2A1010` |

> **Zasada spójności:** W trybie jasnym `--on-accent` dla wszystkich powyższych wariantów to zawsze `#FAF9F6`. Jeśli wolisz maksymalną jednolitość, zostaw **Kobalt** jako stały akcent wszystkich aplikacji, a różnicuj je tylko **symbolem w logo i jednym kafelkiem koloru wtórnego (`--brand-accent`)**.

---

### 3.4. Strona wizytówkowa („Dark Blueprint”) i Dokumentacja

#### Strona wizytówkowa / Landing (`data-theme="blueprint"`)
- **Tła:** `--bg: #070C18`, `--bg-2: #0A1224`, `--card: #0E1830`, kod: `#050912`.
- **Tekst:** `--ink: #FAF9F6`, `--ink-2: #C5CFE0`, `--mut: #8494AF`.
- **Akcenty:** `--blue: #93C5FD`, `--blue-2: #BFDBFE`, `--blue-3: #60A5FA`, `--cobalt: #3A6CC0`, `--navy: #132A52`.
- **Semantyka:** `--red: #FF9E9B` / `--red-2: #FFC9C6`, `--green: #6EE7B7`, `--amber: #FCD34D`.
- **Linie i ramki:** `--line: rgb(147 197 253 / 15%)`, `--line-2: rgb(147 197 253 / 30%)`.

#### Dokumentacja / Baza wiedzy (tryb czytelniczy)
- **Jasna:** tło `#F6F5F0`, powierzchnia `#EFEEE8`, karty `#FFFFFF`, tekst `#16191D` / `#33383F` / `#5E6368`, akcent `#1F4E9C`, czerwień `#B4232A`, zieleń `#17754F`, bursztyn `#8A5A00`, ramki `rgb(19 42 82 / 14%)`.
- **Ciemna:** tło `#070C18`, powierzchnia `#0B1326`, karty `#0E1830`, tekst `#F3F4F1` / `#C5CFE0` / `#8E9DB8`, akcent `#93C5FD`, ramki `rgb(147 197 253 / 16%)`.

---

### 3.5. Paleta wykresów, serii danych i tagów

Sąsiednie serie różnią się **odcieniem, nie tylko jasnością**. W trybie jasnym wypełnienia słupków/wycinków mają krycie `0.85`, w trybie ciemnym `0.60` (duże jasne płaszczyzny nie rażą wtedy wzroku; wypełnienia pod liniami: `0.18`–`0.35`).

| Seria | Tryb jasny (krycie `0.85`) | Tryb ciemny (krycie `0.60`) | Charakter |
|---:|---|---|---|
| 1 | `#2B549A` | `#93C5FD` | Kobalt / Błękit |
| 2 | `#1F7A52` | `#6EE7B7` | Szmaragd / Mięta |
| 3 | `#B4690E` | `#FCD34D` | Bursztyn / Złoto |
| 4 | `#B03030` | `#FF9E9B` | Karmin / Koral |
| 5 | `#6D4FA8` | `#C4B5FD` | Fiolet / Lawenda |
| 6 | `#0E7490` | `#7DD3FC` | Cyjan / Niebo |
| 7 | `#A33F73` | `#F0ABFC` | Magenta / Orchidea |
| 8 | `#8A5A0B` | `#FDBA74` | Ochra / Brzoskwinia |
| 9 | `#0F766E` | `#5EEAD4` | Morski / Turkus |
| 10 | `#5E7FB8` | `#BEF264` | Stalowy / Limonka |
| 11 | `#4A4F55` | `#B0B0B0` | Grafit / Popiel |

**Osie i elementy pomocnicze wykresów:**
- Etykiety osi: `#4B5563` (jasny) / `#D1D5DB` (ciemny)
- Linie osi: `#D1D5DB` (jasny) / `#374151` (ciemny)
- Siatka wykresu: `#E5E7EB` (jasny) / `#282F3C` (ciemny)
- Dymek (tooltip): `#111827` na `#F9FAFB` (jasny) / `#F9FAFB` na `#1F2937` (ciemny)
- Celownik (crosshair): `#9CA3AF` (jasny) / `#6B7280` (ciemny)

**Paleta 8 kolorów dla awatarów, kategorii i etykiet (deterministyczna z hasha nazwy):**
`#2B549A`, `#0F766E`, `#7C3AED`, `#B45309`, `#BE123C`, `#475569`, `#1D4ED8`, `#047857`

---

## 4. Typografia

### 4.1. Trzy kroje (SIL Open Font License 1.1 — pełny darmowy użytek)

| Rola | Zmienna CSS | Krój | Wagi | Zastosowanie |
|---|---|---|---|---|
| **Interfejs i treść** | `--font` | **Barlow** | `400`, `400 italic`, `500`, `600`, `700` | Tekst ciągły, opisy, formularze, tabele tekstowe |
| **Nagłówki i etykiety** | `--font-heading` | **Barlow Semi Condensed** | `500`, `600`, `700` | `h1`–`h4`, logotyp, przyciski, zakładki, chipy, etykiety KPI i formularzy, nagłówki tabel |
| **Liczby i kody** | `--font-mono` | **IBM Plex Mono** | `400`, `500`, `600` | Liczby, kwoty, procenty, metryki KPI, daty w tabelach, kody, ścieżki, nadtytuły |

```css
--font: "Barlow", "Segoe UI Variable", "Segoe UI", system-ui, -apple-system, sans-serif;
--font-heading: "Barlow Semi Condensed", "Barlow", sans-serif;
--font-mono: "IBM Plex Mono", ui-monospace, SFMono-Regular, Consolas, monospace;
```

Wszystkie czcionki należy przechowywać lokalnie jako `.woff2` w dwóch podzbiorach: `latin` oraz `latin-ext` (pełna obsługa polskich znaków `ą ć ę ł ń ó ś ź ż`). Cały pakiet (22 pliki) zajmuje ok. 440 KB i doładowuje się selektywnie przez `unicode-range`.

### 4.2. Zasady optyczne i skala typograficzna

- **Baza tekstu w aplikacji:** `14.5px`, `line-height: 1.55`, `letter-spacing: 0.015em`. Na stronach marketingowych: `clamp(15.5px, 1vw, 17px)`.
- **Kolorowy tekst minimum w wadze `500`:** linki, etykiety statusów (`.pos`, `.neg`, `.warn`), chipy i delty nigdy nie powinny mieć wagi `400` (zapobiega rozmyciu na monitorach o różnym układzie subpikseli).
- **Minimalne czytelne rozmiary:** tekst drugoplanowy min. `.86rem` (~12,5 px), wersaliki (`UPPERCASE`) min. `.80rem` (~11,6 px) z rozstrzeleniem `0.03em`–`0.08em`.
- **Liczby zawsze tabelaryczne:** dla wszystkich wartości liczbowych w UI i tabelach używaj `font-family: var(--font-mono); font-variant-numeric: tabular-nums; white-space: nowrap;`, wyrównując kolumny liczbowe do prawej.

| Element | Krój | Waga | Rozmiar (Aplikacja) | Rozmiar (Landing) |
|---|---|---:|---|---|
| `h1` | Barlow Semi Condensed | `600` / `700` | `1.6rem` (`1.35rem` mobile) | `clamp(2.5rem, 6.2vw, 5.2rem)` |
| `h2` | Barlow Semi Condensed | `600` / `700` | `1.2rem` | `clamp(1.9rem, 4vw, 3.2rem)` |
| `h3` | Barlow Semi Condensed | `600` | `1.05rem` | `1.38rem` |
| Wartość KPI | IBM Plex Mono | `600` | `1.65rem` (`1.28rem` `.sm`) | — |
| Etykieta KPI / pola | Barlow Semi Condensed | `600` | `.82rem`–`.84rem` (`UPPERCASE`) | — |
| Kicker / Eyebrow | IBM Plex Mono | `500` | — | `.72rem`–`.80rem` (`UPPERCASE`, tracking `.14em`) |
| Treść bazowa | Barlow | `400` | `14.5px` | `15.5–17px` |

---

## 5. System budowy znaków (Logo `64×64` + Wordmark)

Każda aplikacja z Twojej rodziny dostaje własną ikonę zbudowaną z tego samego, rozpoznawalnego modułu:

### 5.1. Geometria kafelka ikony
- **Format:** kwadrat `viewBox="0 0 64 64"`, zaokrąglenie `rx="15"` (~23,4% boku — dobrze wygląda jako favicon, ikona PWA, ikona desktopowa i maskable icon).
- **Tło:** przekątny gradient (`0,0 → 64,64`) od jaśniejszego do głębokiego odcienia koloru aplikacji — domyślnie `#3A6CC0 → #132A52` — oraz delikatny wewnętrzny obrys `#FFFFFF` (`opacity: 0.14`, `1px`).
- **Siatka wewnętrzna `4×4`:** kafelki o boku `10` z odstępem `2` i marginesem `9` od krawędzi (`rx="2"`). Dozwolone współrzędne siatki: **`9`, `21`, `33`, `45`** (połączone sąsiednie pola mają szerokość/wysokość `22`, `34` lub `46`).
- **Warstwa tła:** kafelki siatki w bieli (`#FFFFFF`, krycie `0.06`–`0.16`) budują subtelny wzór „treemap / blueprint”.
- **Warstwa znaku (inicjał lub prosty piktogram):** 3–5 kafelków ułożonych w literę/symbol aplikacji z hierarchią jasności:
  1. Główny element (góra / główna belka): `#FAF9F6`
  2. Elementy uzupełniające: `#BFDBFE` i `#93C5FD` *(lub jasne tony akcentu danej aplikacji)*
  3. Jeden kafelek akcentujący (kropka, stopa, narożnik): kolor wtórny, np. `#FF9E9B` (koral), `#6EE7B7` (mięta) lub `#FCD34D` (bursztyn).

#### Szablon bazowy SVG (do wstawienia własnego monogramu)

```xml
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="NazwaAplikacji">
  <defs>
    <linearGradient id="bg" x1="0" y1="0" x2="64" y2="64" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="#3A6CC0"/>
      <stop offset="1" stop-color="#132A52"/>
    </linearGradient>
  </defs>
  <rect width="64" height="64" rx="15" fill="url(#bg)"/>
  <rect x=".5" y=".5" width="63" height="63" rx="14.5" fill="none" stroke="#FFF" stroke-opacity=".14"/>

  <!-- Warstwa 1: subtelna siatka tła (4×4: 9, 21, 33, 45) -->
  <g fill="#FFF">
    <rect x="9"  y="9"  width="46" height="10" rx="2" opacity=".08"/>
    <rect x="9"  y="21" width="22" height="10" rx="2" opacity=".12"/>
    <rect x="33" y="21" width="22" height="10" rx="2" opacity=".06"/>
    <rect x="9"  y="33" width="10" height="22" rx="2" opacity=".10"/>
    <rect x="21" y="33" width="34" height="10" rx="2" opacity=".08"/>
    <rect x="21" y="45" width="22" height="10" rx="2" opacity=".12"/>
    <rect x="45" y="45" width="10" height="10" rx="2" opacity=".06"/>
  </g>

  <!-- Warstwa 2: znak aplikacji (zmień na inicjał lub piktogram nowej aplikacji) -->
  <rect x="14" y="13" width="36" height="10" rx="2" fill="#FAF9F6"/>
  <rect x="14" y="25" width="10" height="14" rx="2" fill="#BFDBFE"/>
  <rect x="26" y="27" width="18" height="9"  rx="2" fill="#93C5FD"/>
  <rect x="40" y="41" width="10" height="10" rx="2" fill="#FF9E9B"/>
</svg>
```

### 5.2. Konwencja zapisu nazwy (Wordmark)
- Krój: **Barlow Semi Condensed**, waga `700`, `letter-spacing: 0.03em`.
- Konstrukcja dwuczłonowa (CamelCase, bez spacji): pierwszy człon w kolorze tekstu (`#E6E6E6` na ciemnym, `#1C1E21` na jasnym), drugi człon w elemencie `<b>` z subtelnym poziomym gradientem (`90deg`) akcentu wtórnego lub głównego (`var(--brand-accent-2) → var(--brand-accent)`).

---

## 6. Ikonografia („styl kreślarski”)

Wszystkie ikony w UI powinny być rysowane jednolitą kreską techniczną:

- `viewBox="0 0 24 24"`, `fill="none"`, `stroke="currentColor"`
- `stroke-width="1.5"` *(zawsze z kropką dziesiętną)*
- `stroke-linecap="square"`, `stroke-linejoin="miter"`, `stroke-miterlimit="2"`
- **Rozmiary:** `16px` (małe przyciski, tabele, chipy), `20px` (standard UI i nawigacja), `28px` (wyróżnione karty i landing).
- **Kafelek marki przy ikonie nawigacji (`.icon-tile`):** opcjonalny kwadracik `4×4` w prawym górnym narożniku poza polem rysunku (`x="20.5" y="-0.5"`, z `overflow="visible"`). W menu jest przygaszony (`opacity: 0.4`), przy aktywnej pozycji świeci pełnym `--accent`, a gdy sekcja wymaga uwagi użytkownika (powiadomienie / alarm) — zmienia kolor na bursztyn `#FBBF24`.

```html
<svg class="icon" width="20" height="20" viewBox="0 0 24 24"
     fill="none" stroke="currentColor" stroke-width="1.5"
     stroke-linecap="square" stroke-linejoin="miter" stroke-miterlimit="2"
     overflow="visible" aria-hidden="true">
  <rect x="3" y="3" width="11" height="7"/>
  <rect x="17" y="3" width="4" height="7"/>
  <rect x="3" y="13" width="6" height="8"/>
  <rect x="12" y="13" width="9" height="8"/>
  <rect class="icon-tile" x="20.5" y="-0.5" width="4" height="4"/>
</svg>
```

---

## 7. Układ, geometria, detale „Blueprint” i ruch

### 7.1. Szkielet aplikacji i responsywność
- **Sidebar:** `--sidebar-w: 252px`, zwinięty `--sidebar-w-collapsed: 76px`.
- **Topbar:** `--topbar-h: 60px`, `position: sticky; top: 0`, półprzezroczysty blur (`color-mix(in srgb, var(--surface) 86%, transparent)` + `backdrop-filter: saturate(180%) blur(12px)`).
- **Treść (`.content`):** `padding: 24px`, `max-width: 1600px` (z opcjonalnym trybem `data-width="wide"` na monitory 4K).
- **Siatki:** odstęp `gap: 16px` (`.grid-2`, `.grid-3`, `.grid-4`, `.grid-main: 2fr 1fr`).
- **Progi responsywne:**
  - `<= 1280px` — `.grid-4` → 2 kolumny, `.grid-main` → 1 kolumna.
  - `<= 1023px` — sidebar jako wysuwana szuflada (`min(86vw, 300px)`), `.grid-3` → 1 kolumna.
  - `<= 680px` — `padding: 14px`, `.grid-2` i `.form-grid` → 1 kolumna, modale pełnoekranowe.

### 7.2. Zaokrąglenia i cienie
- **Aplikacja:** `--radius: 4px` (karty, przyciski, inputy), `--radius-sm: 2px` (chipy, alerty, małe przyciski, kod inline).
- **Strona wizytówkowa:** `8px` (przyciski, bloki kodu), `12px` (karty bento), `16px` (sekcje CTA).
- **Cienie (jasny):** karty `0 1px 2px rgb(28 30 33 / 5%), 0 4px 14px rgb(28 30 33 / 6%)`; modale `0 10px 36px rgb(28 30 33 / 12%)`.
- **Cienie (ciemny):** karty `0 1px 2px rgb(0 0 0 / 35%), 0 4px 18px rgb(0 0 0 / 30%)`; modale `0 10px 40px rgb(0 0 0 / 45%)`.

### 7.3. Charakterystyczne detale (Key Visuals)
- **Lewa belka `4px`:** nagłówek widoku (`.page-header h1` + dolna linia sekcji `2px solid var(--accent)`), nagłówki raportów (`.doc-h1`), alerty (`.alert`), karty wpisów priorytetowych.
- **Górna belka `3px`–`4px`:** karta logowania (`.auth-card`), karty obiektów z własnym kolorem, karty wyróżnione.
- **Siatka kreślarska tła (ekran logowania / puste stany / landing):**
  - W aplikacji (dopasowana do motywu): podwójna siatka `140×140 px` (`11%` `--accent`) i `28×28 px` (`5%` `--accent`) wygaszana radialną maską.
  - Na landing page: siatka `56×56 px` (`rgb(147 197 253 / 4.5%)`) + delikatne ziarno papieru SVG (`opacity: 0.03`) i kątownik celownika `9×9 px` w prawym górnym rogu karty (`.card::after`).

### 7.4. Ruch i dostępność
- **Krzywa bazowa:** `--ease: cubic-bezier(.2, .7, .2, 1)`.
- **Mikrointerakcje:** szybkie (`0.15s`–`0.20s`), przyciski uginają się o `1px` w `:active`.
- **Dostępność:** zawsze respektuj `@media (prefers-reduced-motion: reduce)` (wyłącz animacje tła i przejścia pozycji).

---

## 8. Wzorce komponentów UI

| Komponent | Standard |
|---|---|
| **Przyciski (`.btn`)** | Wysokość `38px` (`.btn-sm: 32px`), `Barlow Semi Condensed 600`, `letter-spacing: 0.03em`. Warianty: domyślny, `.btn-primary` (`--accent`), `.btn-danger` (obrys `--neg`), `.btn-danger-fill` (wypełnienie `--neg`), `.btn-ghost`. |
| **Karty (`.card`)** | Tło `--surface`, ramka `1px solid var(--border)`, `padding: 20px`, `border-radius: 4px`, `box-shadow: var(--shadow)`. |
| **Karty KPI (`.kpi`)** | Etykieta `UPPERCASE` (`Barlow Semi Condensed`), ikona `38×38` w prawym górnym rogu na tle `--accent-soft`, wartość `1.65rem` w `IBM Plex Mono`, pod spodem `.delta-chip` (`pos` / `neg` / `flat`). |
| **Chipy (`.chip`)** | `padding: 2px 9px`, `border-radius: 2px`, `Barlow Semi Condensed 600`, `.82rem`. Warianty: neutralny, `.accent`, `.pos`, `.neg`, `.warn`. |
| **Pieczątka / Oznaczenie (`.stamp`)** | Obramowanie `1.5px solid var(--warn)`, lekki przechył `rotate(-3deg)`, `UPPERCASE`, `letter-spacing: .12em`, podwójna ramka wewnętrzna. |
| **Zakładki (`.tabs-bar`)** | Płaskie przyciski `8px 14px` w `Barlow Semi Condensed 600`; aktywna wypełniona `--accent` + `--on-accent`. |
| **Tabele (`table.simple`)** | Nagłówki na `--surface-2` (`UPPERCASE`, `Barlow Semi Condensed`), dolna linia nagłówka `2px solid var(--accent)`, delikatny zebra-striping (`color-mix 45% --surface-2`), liczby `.num` w `IBM Plex Mono` do prawej. |
| **Formularze (`.input`)** | Wysokość `40px` (`.input-sm: 34px`), etykieta nad polem `UPPERCASE` `.82rem` w `Barlow Semi Condensed`, fokus: `outline: 2px solid var(--accent-soft); border-color: var(--accent)`. |
| **Alerty (`.alert`)** | `padding: 12px 16px`, `border-radius: 2px`, lewa belka `4px`, tło `*-soft`, tekst w pasującym kolorze semantycznym. |
| **Druk (`@media print`)** | Ukrywa `.sidebar`, `.topbar`, `.page-actions`, `.no-print`; znosi cienie i włącza `break-inside: avoid` na kartach. |

---

## 9. Gotowy plik startowy `tokens.css` (kopiuj-wklej)

Wklej jako `tokens.css` w dowolnym projekcie (HTML, React, Vue, Svelte, Blazor, Electron, Tauri) i przełączaj motyw atrybutem `<html data-theme="light | dark | auto | blueprint">`.

```css
/* ==========================================================================
   Blueprint Clear — Uniwersalne tokeny i baza wizualna
   Typografia: Barlow + Barlow Semi Condensed + IBM Plex Mono (lokalne .woff2)
   ========================================================================== */

/* --- 0. Czcionki lokalne (SIL OFL 1.1, latin + latin-ext) --- */
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 400; font-display: swap;
  src: url('fonts/barlow-400-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 400; font-display: swap;
  src: url('fonts/barlow-400-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow'; font-style: italic; font-weight: 400; font-display: swap;
  src: url('fonts/barlow-400-italic-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow'; font-style: italic; font-weight: 400; font-display: swap;
  src: url('fonts/barlow-400-italic-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/barlow-500-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/barlow-500-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/barlow-600-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/barlow-600-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 700; font-display: swap;
  src: url('fonts/barlow-700-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow'; font-style: normal; font-weight: 700; font-display: swap;
  src: url('fonts/barlow-700-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }

@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/barlow-semi-condensed-500-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/barlow-semi-condensed-500-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/barlow-semi-condensed-600-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/barlow-semi-condensed-600-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 700; font-display: swap;
  src: url('fonts/barlow-semi-condensed-700-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'Barlow Semi Condensed'; font-style: normal; font-weight: 700; font-display: swap;
  src: url('fonts/barlow-semi-condensed-700-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }

@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 400; font-display: swap;
  src: url('fonts/ibm-plex-mono-400-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 400; font-display: swap;
  src: url('fonts/ibm-plex-mono-400-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/ibm-plex-mono-500-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 500; font-display: swap;
  src: url('fonts/ibm-plex-mono-500-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/ibm-plex-mono-600-latin-ext.woff2') format('woff2'); unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+20A0-20AB, U+20AD-20C4; }
@font-face { font-family: 'IBM Plex Mono'; font-style: normal; font-weight: 600; font-display: swap;
  src: url('fonts/ibm-plex-mono-600-latin.woff2') format('woff2'); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+2000-206F, U+20AC, U+2122, U+2212; }

/* --- 1. Motyw jasny (domyślny) --- */
:root,
:root[data-theme="light"] {
  --font: "Barlow", "Segoe UI Variable", "Segoe UI", system-ui, -apple-system, sans-serif;
  --font-heading: "Barlow Semi Condensed", "Barlow", sans-serif;
  --font-mono: "IBM Plex Mono", ui-monospace, SFMono-Regular, Consolas, monospace;

  --radius: 4px;
  --radius-sm: 2px;
  --sidebar-w: 252px;
  --sidebar-w-collapsed: 76px;
  --topbar-h: 60px;
  --ease: cubic-bezier(.2, .7, .2, 1);

  --bg: #FAF9F6;
  --surface: #F0EFEA;
  --surface-2: #E6E4DD;
  --surface-3: #DDDAD0;
  --border: #CFCBC2;

  --text: #1C1E21;
  --text-2: #4A4F55;
  --muted: #5E6368;

  /* Akcent główny (domyślnie Kobalt — podmień wg tabeli 3.3 dla innej domeny) */
  --accent: #1D3B6E;
  --accent-2: #2B549A;
  --accent-soft: #EBF0F9;
  --on-accent: #FAF9F6;

  /* Kolory semantyczne */
  --pos: #165B3F;
  --pos-soft: #E7F4EE;
  --neg: #8F2424;
  --neg-soft: #F9EBEB;
  --warn: #7A460A;
  --warn-soft: #FCF2E3;
  --info: #164B70;
  --info-soft: #EAF3F9;
  --brand-accent: #8F2424;
  --brand-accent-2: #B8423A;

  --shadow: 0 1px 2px rgb(28 30 33 / 5%), 0 4px 14px rgb(28 30 33 / 6%);
  --shadow-lg: 0 10px 36px rgb(28 30 33 / 12%);

  --sidebar-bg: #141B26;
  --sidebar-text: #D0D7E2;
  --sidebar-muted: #7F8EA3;
  --sidebar-active: rgb(147 197 253 / 16%);

  /* Wykresy */
  --chart-1: #2B549A; --chart-2: #1F7A52; --chart-3: #B4690E; --chart-4: #B03030;
  --chart-5: #6D4FA8; --chart-6: #0E7490; --chart-7: #A33F73; --chart-8: #8A5A0B;
  --chart-9: #0F766E; --chart-10: #5E7FB8; --chart-11: #4A4F55;
  --chart-axis-label: #4B5563;
  --chart-axis-line: #D1D5DB;
  --chart-grid-line: #E5E7EB;
  color-scheme: light;
}

/* --- 2. Motyw ciemny --- */
:root[data-theme="dark"] {
  --bg: #121212;
  --surface: #1E1E1E;
  --surface-2: #191919;
  --surface-3: #262626;
  --border: #333333;

  --text: #E6E6E6;
  --text-2: #B0B0B0;
  --muted: #9A9A9A;

  --accent: #93C5FD;
  --accent-2: #BFDBFE;
  --accent-soft: #162338;
  --on-accent: #0F1A2C;

  --pos: #6EE7B7;
  --pos-soft: #113326;
  --neg: #FF9E9B;
  --neg-soft: #3B1818;
  --warn: #FCD34D;
  --warn-soft: #382B0E;
  --info: #7DD3FC;
  --info-soft: #112A38;
  --brand-accent: #FF9E9B;
  --brand-accent-2: #FFC9C6;

  --shadow: 0 1px 2px rgb(0 0 0 / 35%), 0 4px 18px rgb(0 0 0 / 30%);
  --shadow-lg: 0 10px 40px rgb(0 0 0 / 45%);

  --sidebar-bg: #171717;
  --sidebar-text: #C8C8C8;
  --sidebar-muted: #8F8F8F;
  --sidebar-active: rgb(147 197 253 / 14%);

  --chart-1: #93C5FD; --chart-2: #6EE7B7; --chart-3: #FCD34D; --chart-4: #FF9E9B;
  --chart-5: #C4B5FD; --chart-6: #7DD3FC; --chart-7: #F0ABFC; --chart-8: #FDBA74;
  --chart-9: #5EEAD4; --chart-10: #BEF264; --chart-11: #B0B0B0;
  --chart-axis-label: #D1D5DB;
  --chart-axis-line: #374151;
  --chart-grid-line: #282F3C;
  color-scheme: dark;
}

/* --- 3. Tryb systemowy (data-theme="auto") --- */
@media (prefers-color-scheme: dark) {
  :root[data-theme="auto"] {
    --bg: #121212; --surface: #1E1E1E; --surface-2: #191919; --surface-3: #262626; --border: #333333;
    --text: #E6E6E6; --text-2: #B0B0B0; --muted: #9A9A9A;
    --accent: #93C5FD; --accent-2: #BFDBFE; --accent-soft: #162338; --on-accent: #0F1A2C;
    --pos: #6EE7B7; --pos-soft: #113326; --neg: #FF9E9B; --neg-soft: #3B1818;
    --warn: #FCD34D; --warn-soft: #382B0E; --info: #7DD3FC; --info-soft: #112A38;
    --brand-accent: #FF9E9B; --brand-accent-2: #FFC9C6;
    --shadow: 0 1px 2px rgb(0 0 0 / 35%), 0 4px 18px rgb(0 0 0 / 30%);
    --shadow-lg: 0 10px 40px rgb(0 0 0 / 45%);
    --sidebar-bg: #171717; --sidebar-text: #C8C8C8; --sidebar-muted: #8F8F8F;
    --sidebar-active: rgb(147 197 253 / 14%);
    --chart-1: #93C5FD; --chart-2: #6EE7B7; --chart-3: #FCD34D; --chart-4: #FF9E9B;
    --chart-5: #C4B5FD; --chart-6: #7DD3FC; --chart-7: #F0ABFC; --chart-8: #FDBA74;
    --chart-9: #5EEAD4; --chart-10: #BEF264; --chart-11: #B0B0B0;
    --chart-axis-label: #D1D5DB; --chart-axis-line: #374151; --chart-grid-line: #282F3C;
    color-scheme: dark;
  }
}

/* --- 4. Wariant wizytówkowy / Landing (data-theme="blueprint") --- */
:root[data-theme="blueprint"] {
  --bg: #070C18;
  --surface: #0E1830;
  --surface-2: #0A1224;
  --surface-3: #132A52;
  --border: rgb(147 197 253 / 16%);
  --text: #FAF9F6;
  --text-2: #C5CFE0;
  --muted: #8494AF;
  --accent: #93C5FD;
  --accent-2: #BFDBFE;
  --accent-soft: rgb(58 108 192 / 22%);
  --on-accent: #0B1730;
  --pos: #6EE7B7; --neg: #FF9E9B; --warn: #FCD34D; --info: #7DD3FC;
  --brand-accent: #FF9E9B; --brand-accent-2: #FFC9C6;
  color-scheme: dark;
}

/* --- 5. Baza typograficzna i kluczowe wzorce --- */
*, *::before, *::after { box-sizing: border-box; }
html, body {
  margin: 0;
  font-family: var(--font);
  font-size: 14.5px;
  line-height: 1.55;
  letter-spacing: 0.015em;
  background: var(--bg);
  color: var(--text);
  -webkit-font-smoothing: antialiased;
  -moz-osx-font-smoothing: grayscale;
}
h1, h2, h3, h4 {
  margin: 0;
  font-family: var(--font-heading);
  font-weight: 600;
  letter-spacing: 0.02em;
}
code, .num, .tabular {
  font-family: var(--font-mono);
  font-variant-numeric: tabular-nums;
}
:is(.pos, .neg, .warn, a) { font-weight: 500; }
a { color: var(--accent); text-decoration: none; }
a:hover { text-decoration: underline; }
.pos { color: var(--pos); }
.neg { color: var(--neg); }
.warn { color: var(--warn); }
.muted { color: var(--muted); }
```

---

## 10. Gotowa reguła do `CLAUDE.md` / instrukcji projektu

Możesz wkleić poniższy krótki blok do pliku instrukcji w każdym nowym projekcie, aby narzędzia AI automatycznie trzymały się tego brandbooka:

```markdown
## Styl wizualny (Blueprint Clear)
- Motywy `light`, `dark` i `auto` (`data-theme` na `<html>`). Zero czystego `#000000` i `#FFFFFF`; kontrast WCAG AAA (≥ 7:1).
- Jasny: tło `#FAF9F6`, karty `#F0EFEA`, tekst `#1C1E21`, ramki `#CFCBC2`, akcent `#1D3B6E` (lub wariant domeny), stały ciemny sidebar `#141B26`.
- Ciemny: tło `#121212`, karty `#1E1E1E`, tekst `#E6E6E6`, ramki `#333333`, akcent `#93C5FD`, zdesaturowane kolory semantyczne (`#6EE7B7`, `#FF9E9B`, `#FCD34D`, `#7DD3FC`).
- Czcionki lokalne `.woff2` (zero zewnętrznych CDN-ów): `Barlow` (UI, `14.5px`), `Barlow Semi Condensed` (nagłówki, etykiety, przyciski), `IBM Plex Mono` (`tabular-nums` dla liczb i kodów). Kolorowy tekst min. `font-weight: 500`.
- Ikony SVG `24×24`, `stroke-width="1.5"`, `stroke-linecap="square"`, `stroke-linejoin="miter"`.
- Geometria: promienie `4px`/`2px`, lewa belka akcentowa `4px` dla nagłówków stron i alertów, wsparcie `@media print` oraz `prefers-reduced-motion`.
```
