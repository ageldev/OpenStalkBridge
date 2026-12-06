# OpenStalk Bridge

Use the **MOZA Multi-function Stalk** in **Euro Truck Simulator 2** and **American Truck Simulator** like the real thing: indicators that cancel themselves, a light switch that matches the game, wipers, gear selector, cruise control, retarder and more.

OpenStalk Bridge is free, open source and unofficial. It runs quietly in the system tray and is ready before you start the game.

**English** · [Türkçe](#türkçe) · [Deutsch](#deutsch) · [中文](#中文)

---

## Download and requirements

* Download **OpenStalkBridge-Setup.exe** from the [Releases](../../releases) page.
* Windows 10 or 11 (64-bit). The interface uses Microsoft Edge WebView2, which is built into Windows 11.
* MOZA Multi-function Stalk, connected over USB.
* Euro Truck Simulator 2 and/or American Truck Simulator (Steam or standalone).
* Optional: [HidHide](https://github.com/nefarius/HidHide), see below.

The installer is not code-signed. Windows SmartScreen may show "Windows protected your PC": click **More info → Run anyway**.

## Features

* **Ready out of the box** – all 28 stalk buttons have a sensible default function.
* **Fully customisable** – press any stalk position and its row lights up on the Mapping page; pick a new function in one click.
* **Several functions per position** – Press, Tap, Long press, Double tap or Release (e.g. press = horn, long press = air horn).
* **Smart indicators** – the game state is checked, so the stalk and the truck never disagree. Optional **3-blink comfort signal** for lane changes.
* **Light switch, high beam and headlight flash** – flash while held, or **strobe** while held. Optional **EU layout** (pull = flash, push = high beam).
* **Gear selector P / R / N / D** – P selects neutral and applies the parking brake; leaving P releases it again.
* **Cruise control** – ON, OFF, SET/– and RES/+ work like on a real truck. **Speed-limit cruise** follows the navigation speed limit, with an optional offset.
* **Retarder** – single functions, or turn the right stalk into a retarder lever with one switch.
* **Wipers** MIST / OFF / INT / LO / HI, **hazard lights** and **beacon** on the rear ring.
* **Live dashboard** – speed, cruise, speed limit, lamps, gear and retarder at a glance; detects truck, bus or coach.
* **Safety first** – every held input is released if the stalk is unplugged, the game closes or the app stops.
* **Tray app** – starts with Windows if you want, close button hides to the tray.
* **Languages** – English, Türkçe, Deutsch, 中文. Dark and light theme.

## What it does – and what it doesn't

OpenStalk Bridge reads the stalk's buttons through Windows and hands them to the game through the game's **official plugin interface**, the same way other telemetry and input tools do. The game sees a virtual controller called *OpenStalk Bridge*.

It does **not** change game files, inject into the game's memory, simulate key presses (unless you choose a keyboard key yourself), collect data or use the internet.

## MOZA Pit House and HidHide

* In **MOZA Pit House**, turn **off** "Adaptive to ETS2/ATS" for the stalk. Otherwise the game receives every press twice.
* If the game still reacts to the stalk directly (for example because of old bindings), either remove the stalk's bindings in the game's controls, or hide the stalk from the game with **HidHide** and add `OpenStalkBridge.exe` to HidHide's application list.

## Installation

1. Close ETS2 / ATS.
2. Run **OpenStalkBridge-Setup.exe**, choose your language and accept the license.
3. Optional: tick **Start with Windows** and **Desktop shortcut**.
4. Open OpenStalk Bridge → **Settings → Game plugin → Install for ETS2** (and/or ATS).
5. Start the game and confirm the message about **SDK plugins / advanced features**.
6. In the game options set **cruise control step to 5** (needed for speed-limit cruise) and use an **automatic transmission** (needed for P / R / N / D).
7. The top bar of OpenStalk Bridge should show **Stalk: connected** and **Game: connected**.

**Updating:** close the game, run the new Setup over the old version, then press **Install for ETS2 / ATS** once more.

## Default controls

### Left stalk
| Stalk position | Function |
|---|---|
| Light switch at the tip: OFF / parking / low beam | Lights off / parking lights / low beam |
| Push away | High beam on / off |
| Pull | Headlight flash (or strobe, see Settings) |
| Down / up | Left / right indicator (short tap = 3-blink comfort signal) |
| Switch in the middle (fog lights) | Strobe while switched on |

### Right stalk
| Stalk position | Function |
|---|---|
| Lever positions from top: P / R / N / D | Gear selector (P = neutral + parking brake) |
| Push forward | Parking brake on / off |
| Washer button | Horn |
| Wiper slider MIST / OFF / INT / LO / HI | Front wipers |
| REAR ring OFF / ON | Beacon off / on |
| Rear washer slider | Hazard lights |

### Cruise stalk
| Stalk position | Function |
|---|---|
| ON | Cruise control on |
| Pull | Cruise control off |
| SET / – | Off: set current speed · On: slower (hold to repeat) |
| RES / + | Off: resume last speed · On: faster (hold to repeat) |

Speed-limit cruise is switched on the Dashboard, or map it to any button you like.

## Troubleshooting

* **"Game: not connected"** – install the plugin again (Settings → Game plugin) with the game closed, then confirm the SDK message when the game starts.
* **"Stalk: waiting"** – move the stalk once. If you use HidHide, add `OpenStalkBridge.exe` to its application list.
* **A function does nothing** – a red message names the game control that is missing; also check the **Log** page.
* **Double inputs** – turn off "Adaptive to ETS2/ATS" in Pit House and remove the stalk's bindings in the game.

## Uninstall

Windows Settings → Apps → **OpenStalk Bridge** → Uninstall. To remove the game plugin as well, delete `openstalk_plugin.dll` and `openstalk_inputs.txt` from `<game folder>\bin\win_x64\plugins`.

## Support

Open an [issue](../../issues) and attach the log file (**Log → Open log folder**, `openstalk.log`), your game and version, and what you pressed.

OpenStalk Bridge is an independent community project. It is not made, endorsed or supported by MOZA Racing or SCS Software. All product names and trademarks belong to their owners. Licensed under the [MIT License](LICENSE).

---

## Türkçe

**MOZA çok fonksiyonlu stalk**'ı **Euro Truck Simulator 2** ve **American Truck Simulator**'da gerçeğe yakın kullanmanı sağlayan, ücretsiz, açık kaynaklı ve resmi olmayan bir uygulama. Sistem tepsisinde sessizce çalışır.

**Özellikler:** 28 butonun hepsi hazır atanmış gelir · Atamalar sayfasında kolu oynat, satır yanar, fonksiyonu seç · Bas / dokun / uzun bas / çift dokun / bırak ile bir konuma birden fazla fonksiyon · oyunla uyumlu sinyaller ve 3 yanıp sönmeli konfor sinyali · selektör (tuttukça yanar veya çakarlı) ve AB ışık düzeni · P / R / N / D vites kolu · gerçek tır gibi ON / OFF / SET– / RES+ cruise ve hız limitine göre cruise · retarder · silecekler, dörtlü, tepe lambası · canlı panel, tır / otobüs algılama · Windows ile başlatma · Türkçe, İngilizce, Almanca, Çince arayüz.

**Kurulum:**
1. Oyunu kapat, **OpenStalkBridge-Setup.exe**'yi çalıştır, dili seç ve sözleşmeyi kabul et.
2. Uygulamada **Ayarlar → Oyun plugini → ETS2'ye kur**.
3. Oyunu başlat ve SDK / gelişmiş özellikler uyarısını onayla.
4. Oyunda **cruise adımı 5** ve **otomatik şanzıman** seç.
5. Pit House'ta "Adaptive to ETS2/ATS" seçeneğini kapat (çift giriş olmasın).

Sorun olursa **Kayıt → Kayıt klasörünü aç** ile `openstalk.log` dosyasını bir [issue](../../issues)'ya ekle.

## Deutsch

Kostenloses, quelloffenes und inoffizielles Tool, mit dem sich der **MOZA-Multifunktionshebel** in **ETS2** und **ATS** wie im echten Lkw bedienen lässt. Läuft unauffällig im Infobereich.

**Funktionen:** fertige Belegung aller 28 Tasten · freie Belegung per Hebelbewegung · Drücken / Tippen / Lang drücken / Doppeltippen / Loslassen · Komfortblinker · Lichthupe (halten oder Stroboskop) und EU-Layout · Wählhebel P / R / N / D · Tempomat ON / OFF / SET– / RES+ und Tempolimit-Tempomat · Retarder · Wischer, Warnblinker, Rundumleuchte · Live-Anzeige · Start mit Windows · Oberfläche auf Englisch, Türkisch, Deutsch und Chinesisch.

**Installation:** Spiel schließen → **OpenStalkBridge-Setup.exe** ausführen → Sprache wählen → in der App **Einstellungen → Spiel-Plugin → Für ETS2 installieren** → Spiel starten und den SDK-Hinweis bestätigen → im Spiel Tempomat-Schrittweite 5 und Automatikgetriebe wählen. In Pit House "Adaptive to ETS2/ATS" ausschalten.

## 中文

免费、开源、非官方的工具，让 **MOZA 多功能拨杆** 在 **欧洲卡车模拟 2** 和 **美国卡车模拟** 中像真车一样使用。程序在系统托盘中静默运行。

**功能：** 28 个按键全部有默认功能 · 在“按键映射”页拨动拨杆即可找到对应行并更换功能 · 按下 / 短按 / 长按 / 双击 / 松开 · 三闪舒适转向灯 · 闪灯（按住常亮或爆闪）与欧式布局 · P / R / N / D 挡位 · ON / OFF / SET– / RES+ 定速巡航与按限速巡航 · 缓速器 · 雨刮、危险警示灯、警示灯 · 实时仪表板 · 开机启动 · 英语、土耳其语、德语、中文界面。

**安装：** 关闭游戏 → 运行 **OpenStalkBridge-Setup.exe** → 选择语言 → 在程序中 **设置 → 游戏插件 → 安装到 ETS2** → 启动游戏并确认 SDK 提示 → 游戏中将巡航步进设为 5 并使用自动变速箱。请在 Pit House 中关闭 "Adaptive to ETS2/ATS"。

---

## For developers

The project has two parts: `app/` (C# .NET 8, WinForms + WebView2 interface in `app/ui/index.html`) and `plugin/` (C++ game plugin, talks to the app over a named pipe). `installer/` holds the Inno Setup script.

Build on Windows with Visual Studio 2022 (C++ workload), CMake, .NET 8 SDK and Inno Setup 6: put the SCS SDK headers in `plugin/sdk/include` and run `build.ps1`. GitHub Actions builds the same on every push (set the `SCS_SDK_URL` repository variable instead of committing the SDK).
