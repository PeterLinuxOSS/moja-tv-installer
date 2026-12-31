# Moja TV inštalátor

Program pre mobil s Androidom a pre Windows, ktorý dá [Moju TV](https://github.com/PeterLinuxOSS/moja-tv) do televízora Samsung.

**[Stiahnuť pre Android](https://github.com/PeterLinuxOSS/moja-tv-installer/releases/download/v0.2.1/MojaTV.apk)** (Android 8 a novší)

**[Stiahnuť pre Windows](https://github.com/PeterLinuxOSS/moja-tv-installer/releases/download/v0.2.1/MojaTV-Instalator.exe)**

> Skúšobná verzia. Všetky kroky sú otestované s vymysleným televízorom, inštalácia na skutočný ešte nie.
> Celý postup aj iná cesta sú v [návode](https://peterlinuxoss.github.io/moja-tv/).

Android sa spýta na inštaláciu z neznámeho zdroja, lebo appka nie je z Obchodu Play.
Windows pri spustení ukáže varovanie, lebo program nie je podpísaný: **Ďalšie informácie** → **Spustiť aj tak**.

Čo urobí:

1. nájde televízor v domácej sieti
2. otvorí na ňom okienko Developer mode (pošle 1 2 3 4 5 za teba)
3. povie, čo doň napísať, a počká na reštart
4. stiahne Moju TV a nainštaluje ju

Účet Samsung si vypýta, iba keď ho televízor vyžaduje.
Televízor musíš raz potvrdiť, nastaviť a reštartovať ty, to za teba žiadny program neurobí.

## Zostavenie

.NET 10 SDK:

```
git clone --recursive https://github.com/PeterLinuxOSS/moja-tv-installer
cd moja-tv-installer
dotnet publish src -c Release -r win-x64 -p:DebugType=none -o out/win-x64
dotnet run --project test
```

Android (treba aj `dotnet workload install android`, Android SDK a JDK 21):

```
dotnet publish android -c Release -o out/release
```

Appku zostavuje a vo virtuálnom mobile skúša [GitHub](.github/workflows/android.yml). Podpisuje sa mimo neho skriptom [sign.js](android/sign.js).

Testy nepotrebujú televízor. `dotnet run --project test serve 8399` ukáže okno s vymysleným televízorom.

## Licencia

GPL-3.0-only, pozri [LICENSE](LICENSE).
Spojenie s televízorom, podpis a inštaláciu robí [Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung) (Copyright (C) 2025-2026 Patrick Stel and contributors, GPL-3.0-only), nezmenené v priečinku `apps2samsung`.
Časti tretích strán sú v jeho [NOTICE.md](apps2samsung/NOTICE.md).
Moja TV nie je produkt spoločnosti Samsung.
