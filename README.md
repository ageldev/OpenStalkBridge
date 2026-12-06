# OpenStalk Bridge

Open-source bridge for the **MOZA Multi-function Stalk** (VID_346E / PID_0024) in **Euro Truck Simulator 2** and **American Truck Simulator**.
Same idea as *MOZA Truck Stalk Bridge*: the stalk is read over Windows HID and the game receives **semantic inputs via the official SCS Input SDK**, with telemetry-aware (closed-loop) control — but every mapping is editable and the source is open.

## What is new compared to the original

| Feature | Where |
|---|---|
| **Fully custom mapping** – any stalk position (HID button) → any function, several functions per button, press or release trigger | *Mapping* tab |
| **Press-to-find** – press a stalk position and its button row lights up and scrolls into view | *Mapping* |
| **EU Light Stalk Layout** – pull = headlight flash, push = high-beam toggle | *Settings* checkbox |
| **3-Blink Comfort Turn Signal** – tap < 430 ms keeps the indicator on ~1.9 s (≈3 flashes), cancelled early by the opposite indicator; long hold = normal instant cancel. Both times adjustable | *Settings* checkbox + values |
| Any extra game control (beacon, retarder, engine brake, …) via `GameInputPulse` / `GameInputHold` | `openstalk_inputs.txt` + Mapping |
| Keyboard output for anything else (`KeyboardKey`, e.g. F5) | Mapping |
| Speed-limit cruise with **offset** (e.g. limit +5) and optional pause after manual +/- | Settings |
| Optional: release parking brake when D/R is selected | Settings |
| Apply current stalk positions (light ring, wiper ring, D/N/R/P) when the game connects | Settings |
| Editable game control names (if SCS renames something, no new release needed) | Settings → Game control names |
| **Press-to-find mapping** – press a stalk position, its button row (1-28) lights up and scrolls into view | *Mapping* tab |
| **Tap / long press / double tap** – up to several functions per position (e.g. press = horn, long press = air horn) | Trigger column + *Settings* |
| **Retarder** – retarder +/-/off/stage functions, or turn the right stalk into a retarder lever with one switch | Mapping / *Settings → Retarder* |
| **Interface languages** – English, Türkçe, Deutsch, 中文 | top bar / *Settings → Appearance* |
| **Ready-made MOZA layout** – all 28 stalk buttons mapped out of the box (lights, indicators, strobe on the fog switch, beacon on the REAR ring, wipers, P/R/N/D, cruise ON/OFF/SET-/RES+) | *Mapping → Reset to defaults* |
| Headlight flash behaviour: while held or strobe | *Settings* |
| Warning when a mapped game control is missing from `openstalk_inputs.txt` | toast + Log |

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

## Installer

`build.ps1` also builds **`dist-installer\OpenStalkBridge-Setup-<version>.exe`** when Inno Setup 6 is installed (GitHub Actions installs it automatically and offers it as the *OpenStalkBridge-Setup* artifact). The setup:

* asks for the language (English, Türkçe, Deutsch, 中文 when available) and starts the app in that language,
* shows the license / terms of use,
* installs per user (no admin rights) to `%LOCALAPPDATA%\Programs\OpenStalk Bridge`,
* optional: start with Windows (hidden in the tray) and a desktop shortcut,
* removes the start-up entry again on uninstall.

The app itself: the window's close button hides it to the tray (Exit is in the tray menu), "Start with Windows", "Start hidden" and "Close to tray" can be changed under *Settings → Windows*. Starting the app a second time just brings the running window back.

## First start

1. Run `dist\OpenStalkBridge.exe` → *Settings* → **Install plugin: ETS2 / ATS** (copies the DLL and `openstalk_inputs.txt` to `bin\win_x64\plugins`).
2. MOZA Pit House: turn **off** "Adaptive to ETS2/ATS" (otherwise double inputs). Remove old stalk bindings in the game if they double up.
3. HidHide (optional): hide the stalk, put `OpenStalkBridge.exe` on the allow-list.
4. Start the game, accept the "SDK features" dialog. *Status* must show stalk **and** plugin connected.
5. All 28 stalk buttons are mapped out of the box. To change one: *Mapping* → move the stalk → its row lights up → pick a function (saved automatically).
6. Cruise step **5** in the game options (km/h in ETS2, mph in ATS) for the speed-limit mode. D/N/R/P needs an **automatic** transmission setting.

## Updating from an older version

The plugin changed (retarder telemetry, extra input device): after updating, press **Install for ETS2 / ATS** again with the game closed. An old `openstalk_inputs.txt` without an `[extra]` section is replaced automatically (a `.bak` copy is kept).

## Things to check first (not yet tested on real hardware)

* **Game log** (`Documents\Euro Truck Simulator 2\game.log.txt`) – look for `[OpenStalk]`. If it says *Unable to register input device*, one name in `openstalk_inputs.txt` is unknown to the game: remove it (likely candidates: `wipersback`, `airhorn`) and set the matching name in *Settings → Game control names* to empty.
* **D/N/R/P** uses *shift up / shift down* and checks the displayed gear. If neutral is hard to reach, enable `gear0` in `openstalk_inputs.txt` and set *Neutral* = `gear0`.
* **Wipers**: telemetry only reports on/off, so the app tracks the speed position itself. If it drifts, put the ring on OFF once.
* Log file: `%LOCALAPPDATA%\OpenStalkBridge\openstalk.log`; settings: `%APPDATA%\OpenStalkBridge\config.json`.

---

## Türkçe kısa özet

**OpenStalk Bridge**, MOZA çok fonksiyonlu kol (stalk) için açık kaynaklı köprü: orijinal *MOZA Truck Stalk Bridge*'in yaptığı her şeyi yapar, ayrıca:

* **Tam özel tuş ataması** (Atamalar sekmesi: kolu oynat, satır yanar; bas / dokun / uzun bas / çift dokun / bırak tetikleyicileri) ve **hazır MOZA düzeni**.
* **EU ışık düzeni** (çekince selektör, itince uzun far aç/kapa) – Settings'te onay kutusu.
* **3 yanıp sönmeli konfor sinyali** (430 ms'den kısa dokunuşta sinyal ~1,9 sn yanar, ters sinyalle iptal) – Settings'te onay kutusu, süreler ayarlanabilir.
* Oyunun her kontrolü (`openstalk_inputs.txt`) ve klavye tuşu atanabilir; selektör (tuttukça / çakarlı), retarder, tepe lambası, hız limiti cruise'a ofset, Tır / Otobüs algılama, sistem tepsisi ve Windows ile başlatma, 4 dilli arayüz ve kurulum.

Derleme: `plugin\sdk` içine SCS SDK'yı aç, `build.ps1` çalıştır (veya GitHub Actions). Kurulum: `OpenStalkBridge-Setup` → dil seç → Ayarlar → *ETS2'ye kur* → oyunu başlat ve SDK uyarısını onayla. 28 butonun hepsi hazır atanmış gelir; değiştirmek için Atamalar'da kolu oynat, yanan satırda fonksiyonu seç.

Not affiliated with MOZA Racing, SCS Software or Nefarius. MIT license.

---

## Deutsch - Kurzfassung

**OpenStalk Bridge** ist eine Open-Source-Bridge für den MOZA-Multifunktionshebel in ETS2 und ATS: fertige Belegung aller 28 Tasten, freie Belegung (Drücken / Tippen / Lang drücken / Doppeltippen / Loslassen), EU-Lichthebel, Komfortblinker, Lichthupe als Halten oder Stroboskop, Retarder, Tempomat nach Tempolimit, Oberfläche auf Englisch, Türkisch, Deutsch und Chinesisch.
Installation: `OpenStalkBridge-Setup` ausführen → Sprache wählen → Einstellungen → *Für ETS2 installieren* → Spiel starten und den SDK-Dialog bestätigen. In Pit House "Adaptive to ETS2/ATS" ausschalten.

## 中文 - 简介

**OpenStalk Bridge** 是用于 ETS2 / ATS 的 MOZA 多功能拨杆开源桥接程序：28 个按键均有默认映射，可自由映射（按下 / 短按 / 长按 / 双击 / 松开），欧式灯光拨杆、三闪舒适转向灯、闪灯（按住常亮或爆闪）、缓速器、按限速巡航，界面支持英语、土耳其语、德语和中文。
安装：运行 `OpenStalkBridge-Setup` → 选择语言 → 设置 → *安装到 ETS2* → 启动游戏并确认 SDK 对话框。请在 Pit House 中关闭 "Adaptive to ETS2/ATS"。
