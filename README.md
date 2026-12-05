# OpenStalk Bridge

Open-source bridge for the **MOZA Multi-function Stalk** (VID_346E / PID_0024) in **Euro Truck Simulator 2** and **American Truck Simulator**.
Same idea as *MOZA Truck Stalk Bridge*: the stalk is read over Windows HID and the game receives **semantic inputs via the official SCS Input SDK**, with telemetry-aware (closed-loop) control — but every mapping is editable and the source is open.

## What is new compared to the original

| Feature | Where |
|---|---|
| **Fully custom mapping** – any stalk position (HID button) → any function, several functions per button, press or release trigger | *Mapping* tab |
| **Learn wizard** – walks through every stalk position, you just move the stalk | *Mapping* → *Learn wizard* |
| **EU Light Stalk Layout** – pull = headlight flash, push = high-beam toggle | *Settings* checkbox |
| **3-Blink Comfort Turn Signal** – tap < 430 ms keeps the indicator on ~1.9 s (≈3 flashes), cancelled early by the opposite indicator; long hold = normal instant cancel. Both times adjustable | *Settings* checkbox + values |
| Any extra game control (beacon, retarder, engine brake, …) via `GameInputPulse` / `GameInputHold` | `openstalk_inputs.txt` + Mapping |
| Keyboard output for anything else (`KeyboardKey`, e.g. F5) | Mapping |
| Speed-limit cruise with **offset** (e.g. limit +5) and optional pause after manual +/- | Settings |
| Optional: release parking brake when D/R is selected | Settings |
| Apply current stalk positions (light ring, wiper ring, D/N/R/P) when the game connects | Settings |
| Editable game control names (if SCS renames something, no new release needed) | Settings → Game control names |

Kept from the original: indicators, high beam / flash, light ring, D/N/R/P with telemetry, P = neutral + parking brake, horn, parking brake, front wiper ring (MIST/OFF/INT/LO/HI), hazard on the rear ring, cruise resume/toggle/+/- with repeat, speed-limit cruise (300 ms steps, pauses without a limit, stops when the game refuses steps), release-all on stalk/plugin/heartbeat loss, HidHide optional, Steam library detection.

## Parts

```
app/      C# (.NET 8, WinForms) desktop app: HID reading, mapping, logic, UI
plugin/   C++ SCS SDK plugin (Telemetry + Input SDK), talks to the app over \\.\pipe\OpenStalkBridge
```

## Build

1. Install **Visual Studio 2022** (workload *Desktop development with C++*), **CMake**, **.NET 8 SDK**.
2. Download the **SCS SDK 1.14+** (modding.scssoft.com → Documentation → Engine → SDK → Telemetry) and extract it to `plugin\sdk` so that `plugin\sdk\include\scssdk_input.h` exists.
3. `powershell -ExecutionPolicy Bypass -File .\build.ps1` → everything ends up in `dist\`.

No Windows PC with Visual Studio? Push the repo to GitHub: `.github/workflows/build.yml` builds it on GitHub Actions (put the SDK in `plugin/sdk` or set the `SCS_SDK_URL` repository variable) and offers `dist` as a download.

## First start

1. Run `dist\OpenStalkBridge.exe` → *Settings* → **Install plugin: ETS2 / ATS** (copies the DLL and `openstalk_inputs.txt` to `bin\win_x64\plugins`).
2. MOZA Pit House: turn **off** "Adaptive to ETS2/ATS" (otherwise double inputs). Remove old stalk bindings in the game if they double up.
3. HidHide (optional): hide the stalk, put `OpenStalkBridge.exe` on the allow-list.
4. Start the game, accept the "SDK features" dialog. *Status* must show stalk **and** plugin connected.
5. *Mapping* → **Learn wizard** → move the stalk as asked (*Skip* if a position does not light up) → **Save**.
6. Cruise step **5** in the game options (km/h in ETS2, mph in ATS) for the speed-limit mode. D/N/R/P needs an **automatic** transmission setting.

## Things to check first (not yet tested on real hardware)

* **Game log** (`Documents\Euro Truck Simulator 2\game.log.txt`) – look for `[OpenStalk]`. If it says *Unable to register input device*, one name in `openstalk_inputs.txt` is unknown to the game: remove it (likely candidates: `wipersback`, `airhorn`) and set the matching name in *Settings → Game control names* to empty.
* **D/N/R/P** uses *shift up / shift down* and checks the displayed gear. If neutral is hard to reach, enable `gear0` in `openstalk_inputs.txt` and set *Neutral* = `gear0`.
* **Wipers**: telemetry only reports on/off, so the app tracks the speed position itself. If it drifts, put the ring on OFF once.
* Log file: `%LOCALAPPDATA%\OpenStalkBridge\openstalk.log`; settings: `%APPDATA%\OpenStalkBridge\config.json`.

---

## Türkçe kısa özet

**OpenStalk Bridge**, MOZA çok fonksiyonlu kol (stalk) için açık kaynaklı köprü: orijinal *MOZA Truck Stalk Bridge*'in yaptığı her şeyi yapar, ayrıca:

* **Tam özel tuş ataması** (Mapping sekmesi, her pozisyona istediğin fonksiyon, bas/bırak tetikleyici) ve **öğrenme sihirbazı**.
* **EU ışık düzeni** (çekince selektör, itince uzun far aç/kapa) – Settings'te onay kutusu.
* **3 yanıp sönmeli konfor sinyali** (430 ms'den kısa dokunuşta sinyal ~1,9 sn yanar, ters sinyalle iptal) – Settings'te onay kutusu, süreler ayarlanabilir.
* Oyunun her kontrolü (`openstalk_inputs.txt`) ve klavye tuşu atanabilir; hız limiti cruise'a ofset; D/R seçince el frenini indirme seçeneği.

Derleme: `plugin\sdk` içine SCS SDK'yı aç, `build.ps1` çalıştır (veya GitHub Actions). Kurulum: uygulama → Settings → *Install plugin* → oyunu başlat → Mapping → *Learn wizard* → Save.

Not affiliated with MOZA Racing, SCS Software or Nefarius. MIT license.
