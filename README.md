# OpenStalk Bridge

Use the **MOZA Multi-function Stalk** in **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive** and **OMSI 2** like the real thing: turn signals that cancel themselves, a light switch that matches the game, wipers, gear selector, cruise control, retarder, bus doors and more.

OpenStalk Bridge is free, open source and unofficial. It runs quietly in the system tray and is ready before you start the game.

**English** · [Türkçe](#türkçe) · [Deutsch](#deutsch) · [Español](#español) · [Русский](#русский) · [中文](#中文) · [한국어](#한국어)

![OpenStalk Bridge dashboard: turn signals, lights, gear and speed-limit cruise live](docs/media/dashboard.gif)

📖 **[A tour of OpenStalk Bridge, with animations](docs/ARTICLE.md)**

---

## How it compares

| | **OpenStalk Bridge** | MOZA Truck Stalk Bridge ¹ | Stalk bound directly in the game ² |
|---|:---:|:---:|:---:|
| Price | Free | – | Free |
| Source code | **Open (GPL-3.0)** | Closed | – |
| Stalk and vehicle stay in sync (game state is checked) | ✅ | ✅ | ❌ |
| **Assetto Corsa EVO** (signals, lights, wipers, rain light) | ✅ | – | ❌ out of sync |
| **BeamNG.drive** (signals, lights, fog lights, P / R / N / D, cruise) | ✅ | – | ❌ out of sync |
| **OMSI 2** (signals, lights, wipers, gears, doors, kneeling, stop brake, retarder) | ✅ | – | ❌ out of sync |
| Ready-made layout for all stalk positions | ✅ | ✅ | ❌ |
| **Change any position to any function** | ✅ | ❌ fixed layout | ⚠️ in-game only, no logic |
| **Several functions per position** (tap, long press, double tap, release) | ✅ | ❌ | ❌ |
| **3-blink comfort turn signal** | ✅ | ❌ | ❌ |
| **EU light stalk layout** (pull = flash) | ✅ | ❌ | ⚠️ |
| Gear selector P / R / N / D with parking brake | ✅ | ✅ | ❌ |
| Cruise ON / OFF / SET– / RES+ | ✅ | ✅ | ⚠️ |
| Speed-limit cruise | ✅ with offset | ✅ | ❌ |
| **Right stalk and slide switch: you choose** gears, wipers or retarder lever | ✅ | ❌ | ⚠️ |
| Any game control or keyboard key on a spare position | ✅ | ❌ | ⚠️ |

¹ Based on its public README (checked September 2026). "–" = not stated there. If something has changed, please open an issue and we will correct the table.
² Binding the stalk's buttons directly in the game's controls. Latched positions (light switch, wiper slider, shift lever) act as single key presses, so the stalk and the vehicle easily get out of step. ⚠️ = partly possible.

---

## Download and requirements

* Download **OpenStalkBridge-Setup.exe** from the [Releases](../../releases) page.
* Windows 10 or 11 (64-bit). The interface uses Microsoft Edge WebView2, which is built into Windows 11.
* MOZA Multi-function Stalk, connected over USB.
* At least one of: Euro Truck Simulator 2, American Truck Simulator (Steam or standalone), Assetto Corsa EVO, BeamNG.drive, OMSI 2 (Steam, or openOMSI).
* Optional: [HidHide](https://github.com/nefarius/HidHide), see below.

The installer is not code-signed. Windows SmartScreen may show "Windows protected your PC": click **More info → Run anyway**.

## Features

* **Ready out of the box** – all 28 stalk buttons have a sensible default function.
* **Fully customizable** – press any stalk position and its row lights up on the Mapping page; pick a new function in one click.
* **Several functions per position** – Press, Tap, Long press, Double tap or Release (e.g. press = horn, long press = air horn).
* **Turn signals that behave like a real stalk** – a latched stalk keeps the signal on until you bring it back to the centre; a short tap gives the **3-blink comfort signal** for lane changes. The app tells a tap from a latch by watching the centre position, because the MOZA stalk only pulses its signal buttons.
* **Light switch, high beam and headlight flash** – flash while held, or **strobe** while held. Optional **EU layout** (pull = flash, push = high beam).
* **Gear selector P / R / N / D** – each latched lever position is a gear, held like a real selector, so the gearbox cannot jump back to N. P selects neutral and applies the parking brake; leaving P releases it. The spring position at the bottom toggles the parking brake.
* **Exact positions in one step** – lights, gear, wipers and retarder use the game's direct controls (e.g. *low beam*, *wipers position 2*, *retarder stage 3*) instead of cycling through modes, so nothing gets out of step.
* **Cruise control** – ON, OFF, SET/– and RES/+ work like on a real truck. **Speed-limit cruise** follows the navigation speed limit, with an optional offset.
* **Right stalk and slide switch, your choice** – the right stalk's four lever positions and the wiper slide switch can each be the **gear selector**, the **wipers** or a **retarder lever** (Settings → General). Default: lever = gears, slide switch = wipers.
* **Wipers** MIST / OFF / INT / LO / HI, **hazard lights** and **beacon** on the rear ring.
* **Live dashboard** – speed, cruise, speed limit, lamps, gear and retarder at a glance. Shows the vehicle's name and whether it is a truck, a city bus, a coach (e.g. Scania Touring, Volvo 9700) or a car (the Ford and Dodge cars in ATS). In OMSI 2 it shows the doors, stop brake, kneeling and the passengers' stop request.
* **Safety first** – every held input is released if the stalk is unplugged, the game closes or the app stops.
* **Guided setup** – a card on the Dashboard lists the games it finds and sets each one up in one click (plugin, mod or keys), and tells you when the plugin in a game is outdated.
* **Checks your game settings** – warns in red if the game does not know a control name, or if the transmission is set to H-shifter (P / R / N / D needs *Automatic*).
* **Tray app** – starts with Windows if you want, close button hides to the tray.
* **Update notifications** – tells you when a new version is out, with a direct download link. Nothing is installed without your click, and you can turn it off.
* **Languages** – English, Türkçe, Deutsch, Español, Русский, 中文, 한국어. Dark and light theme.

## What it does – and what it doesn't

OpenStalk Bridge reads the stalk's buttons through Windows and hands them to the game the way each game allows: the **official plugin interface** in ETS2 / ATS (the game sees a virtual controller called *OpenStalk Bridge*) and OMSI 2, a small **mod** in BeamNG.drive, and **key presses** in Assetto Corsa EVO, which has no input interface for add-ons.

It does **not** inject into a game's memory or collect data. Game files are only touched where you set the game up: the plugin or mod files it copies, and in AC EVO the missing keys it writes into the controls file when you click *Set up keys* (a backup is kept). The only internet access is the update check, which you can turn off.

## MOZA Pit House and HidHide

* In **MOZA Pit House**, turn **off** "Adaptive to ETS2/ATS" for the stalk. Otherwise the game receives every press twice.
* If the game still reacts to the stalk directly (for example because of old bindings), either remove the stalk's bindings in the game's controls, or hide the stalk from the game with **HidHide** and add `OpenStalkBridge.exe` to HidHide's application list.

## Installation

1. Close your games.
2. Run **OpenStalkBridge-Setup.exe**, choose your language and accept the license.
3. Optional: check **Start with Windows** and **Desktop shortcut**.
4. Open OpenStalk Bridge. The **Dashboard** lists the games it found: click **Install** (ETS2, ATS, BeamNG.drive, OMSI 2) or **Set up keys** (AC EVO). If a game is not found, use **Choose game folder…**.
5. ETS2 / ATS: start the game and confirm the message about **SDK plugins / advanced features**.
6. In the game options set **cruise control step to 5** (needed for speed-limit cruise) and use an **automatic transmission** (needed for P / R / N / D).
7. The top bar of OpenStalk Bridge should show **Stalk: connected** and **Game: connected**.

**Updating:** close the game, run the new Setup over the old version, then press **Update** on the Dashboard card (BeamNG and OMSI 2 are updated by themselves when the game is not running).

## Default controls

### Left stalk
| Stalk position | Function |
|---|---|
| Light switch at the tip: OFF / parking / low beam | Lights off / parking lights / low beam |
| Push away | High beam on / off |
| Pull | Headlight flash (or strobe, see Settings) |
| Down / up | Left / right turn signal (short tap = 3-blink comfort signal) |
| Switch in the middle (fog lights) | Strobe while switched on |

### Right stalk
| Stalk position | Function |
|---|---|
| Lever positions from top: P / R / N / D | Gear selector (P = neutral + parking brake) – or wipers / retarder, see Settings → General |
| Lowest position (spring) | Parking brake on / off |
| Washer button | Horn |
| Wiper slider MIST / OFF / INT / LO / HI | Front wipers – or gears / retarder, see Settings → General |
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

## Assetto Corsa EVO

![OpenStalk Bridge in Assetto Corsa EVO: car layout with signals, lights, rain light and wipers](docs/media/acevo.gif)

Bound directly in AC EVO, the stalk falls out of step with the car at once: a signal stays on after the stalk is back in the middle, the lights and wipers jump. OpenStalk Bridge reads the car's state from AC EVO's shared memory and keeps it in step with the stalk, just like in ETS2/ATS. The app switches to a car layout by itself when you drive AC EVO.

* Turn signals cancel when the stalk returns to the middle; a short tap gives the 3-blink comfort signal
* The light ring's three positions are the game's three light stages: **off / low beam / high beam**. One key per position, so the lights cannot get out of step. The headlight flash goes to high beam while pulled (to low beam if the high beam is on) and back to where it was
* Right stalk = wiper stalk, like in a real car (rest = off, then slow / medium / fast; pulling it wipes while held). Prefer the wiper slide switch, as in ETS2/ATS? Settings → Assetto Corsa EVO → Wipers
* The fog switch turns the car's fog / rain light on and off with each flick. The dashboard only shows the lamps the car really has: rear fog (amber), front fog (green, e.g. Abarth 695) or the red **RAIN** light of race cars
* Shows the car you drive, long names in a short official form, plus hazard lights
* Keys are only sent while AC EVO is the window in front. If AC EVO runs as administrator, Windows blocks them: the app tells you and restarts itself as administrator with one click

**One-time setup:** in AC EVO **Assists** turn off *Automatic Headlights* and *Automatic Wipers*, and in **Controls** remove the stalk from the light, signal, wiper, hazard and rain light controls. **OpenStalk binds its keys in AC EVO by itself:** click **Set up keys** on the Dashboard while the game is closed (if it is open, the keys are set as soon as you close it). A backup of the game's file is kept. The keys, all on the number pad (NumLock on; the app switches it on by itself if it is off):

| AC EVO control | Key |
|---|---|
| Left / Right Direction Indicator | Num 7 / Num 9 |
| Hazard Lights | Num 8 |
| Flashing Lights | Num 5 |
| Rain Lights | Num 2 |
| Light Stage 1 / 2 / 3 | Num 1 / Num 3 / Num 6 |
| Wipers Stage 1 / 2 / 4 / 5 | Num 0 / Num 4 / Num . / Num / |

## BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

BeamNG.drive gets its own small mod, so OpenStalk Bridge does not press any keys there: the mod sets the car's turn signals, hazard lights, lights, fog lights, horn and gear directly and reports the car's state back to the app.

* Turn signals cancel when the stalk returns to the middle; a short tap gives the 3-blink comfort signal – by default only on cars from 2005 on, like in real life (Settings → BeamNG.drive)
* The light ring switches **off / low beam / high beam** (BeamNG cars have no separate parking light stage); the headlight flash works while pulled, also with the high beam on (it dips to low beam while pulled, like many real cars)
* The cruise stalk drives BeamNG's own **cruise control**: ON / OFF holds the current speed, SET/– and RES/+ change it in **5 km/h** steps (hold for more), OFF cancels and RES brings the last speed back
* The right stalk is the **P / R / N / D** gear selector – BeamNG cars have a real **P**. A new or reset car is put into the gear the stalk is in
* **Manual cars:** the dashboard shows the gear number instead of P / R / N / D, and the stalk leaves the gears alone
* The fog switch turns the fog lights on and off with each flick
* Shows the car you drive

**Setup:** nothing to copy. OpenStalk Bridge puts its mod into BeamNG's `mods` folder by itself and shows a short setup on the dashboard the first time BeamNG runs (if BeamNG was already running, restart it once). No key bindings are needed in BeamNG; if you bound the stalk there before, remove those bindings. BeamNG has **its own stalk layout** on the Mapping page, so any position can be given any function you like. You can turn BeamNG support off in Settings → BeamNG.drive.

![BeamNG.drive setup: the app installs its mod by itself](docs/media/setup_bng.gif)

## OMSI 2

![OpenStalk Bridge in OMSI 2: requested door, stop brake, kneeling and the red stop request](docs/media/omsi.gif)

OMSI 2 gets its own small plugin (`openstalk_omsi.dll` + `.opl`), so the stalk works the bus you are driving: it presses the bus's own switches through OMSI's trigger system and reads the bus's state back. Works in **OMSI 2 (Steam)** and **openOMSI**; openOMSI is recommended.

* Turn signals cancel when the stalk returns to the middle, also when a bus cancels its signal by itself; a short tap gives the 3-blink comfort signal
* Light ring off / parking / low beam, high beam and headlight flash, as on the bus's light switch
* **Cruise stalk = door stalk:** the ring opens / closes the **front door**, push up applies the stop brake and opens **the doors where a passenger pressed the stop button** (no request = all rear doors; push again = close), push down = **kneeling**, pull = horn
* **Fog switch:** first flick front fog (if the bus has it), second flick front + rear, third flick off
* **Right stalk and slide switch:** each can be the **wipers** (push up = faster, pull = washer), the **gear selector** (D / N / R) or the **retarder** lever. Default: right stalk = wipers, slide switch = gears. A retarder the bus doesn't have is shown as *No retarder*
* **Bus dashboard:** front / rear doors, stop brake, kneeling, fog lamps, the gear (also manual gearboxes) and a red stop request lamp worded like the one in real buses – *STOP REQUESTED*, *DURACAK*, *WAGEN HÄLT* …

**The cruise stalk in OMSI 2**

| Stalk position | Function | What it does |
|---|---|---|
| ON (ring), 25 | Front door | Opens / closes the front door. Some buses only move it with the stop brake on; when the bus's script says so, the app puts the brake on first. |
| RES / + (up), 27 | Stop brake + requested doors | First applies the stop brake, if the bus has one. Then opens **the doors where a passenger pressed the stop button**. If nobody asked, all rear doors open. The front door stays closed (unless it is the bus's only door). Push again: the open doors close, then the stop brake is released. |
| SET / – (down), 26 | Kneeling | Lowers / raises the bus. If the bus only kneels with the stop brake on, the app applies it first. |
| Pull, 28 | Horn | Sounds as long as you hold it. |

The numbers are the button numbers on the Dashboard. Every position can be changed on the **Mapping** page.

**Setup**

1. Close OMSI and open OpenStalk Bridge. It finds OMSI 2 (Steam) and openOMSI and installs its plugin by itself. If the game is somewhere else, click **Choose game folder…** on the Dashboard card or in Settings → OMSI 2.
2. **Remove the MOZA stalk from OMSI's own controls:** clear everything assigned to the stalk in the game's controller settings. Otherwise every movement counts twice, once from the game and once from the app. If the game then says that nothing is assigned to the stalk, that is correct: leave it that way.
3. **openOMSI only:** new installations start with plugins switched off. The app notices this and shows a **Turn on** button on the Dashboard (close openOMSI first). By hand: openOMSI launcher → *Settings → General → Online → Disable plugins* **off**.
4. Start the game and get into a bus. A small box in the corner says *OpenStalk Bridge is active*. It may stay hidden in exclusive full screen, and can be switched off in Settings → OMSI 2.

**What gets installed, and what it does**

Two small files go into the game's `plugins` folder. No game file and no bus file is changed.

| File | What it does |
|---|---|
| `openstalk_omsi.dll` | The plugin that OMSI loads. It decides nothing itself: it tells the app how the bus's switches, lamps and doors stand (20 times a second) and presses the keys the app asks for. |
| `openstalk_omsi.opl` | A plain text file: the list of switches and keys the plugin may use. The app writes it from the buses you have installed. |
| `openstalk_omsi.log` | Written by the plugin, for bug reports. **Export logs** in the app includes it. |

The plugin and the app talk to each other only inside your PC (127.0.0.1). To remove it, switch OMSI 2 off in Settings (or uninstall the app) and delete these three files.

**How it finds the right switch on every bus**

OMSI has no common list of controls: every bus names its switches in its own scripts, in any language. So the app does not go by brand or by name:

1. **It reads the buses you have.** The app goes through the script files of every installed bus (read only) and brings the plugin's list up to date by itself, also when you add a bus later.
2. **It tries the keys outside the game.** When you get into a bus, the app runs that bus's scripts in the background, in a small script engine of its own. It presses each key there and watches what happens: which lamp comes on, which door moves, whether the bus kneels, how fast the wiper blade moves.
3. **It presses only the right key in the game** and then checks in the bus's state that the switch really moved. That keeps the stalk and the bus in step.

OMSI reads the plugin's list only when it starts. So after you add a new bus, the game may need one restart; the app tells you in the game when that is the case. If a bus's scripts can't be read, the app falls back to the common names it knows from more than 1,000 script files. Turn signals, horn and gears always use OMSI's common key names. Not every bus will be perfect: if something doesn't react, please fill in the [OMSI 2 bus form](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml) with the bus name and the exported logs.

## Troubleshooting

* **"Game: not connected"** – install the plugin again (Dashboard card or Settings) with the game closed, then confirm the SDK message when the game starts (ETS2 / ATS).
* **OMSI 2 does nothing** – check that `openstalk_omsi.dll` and `openstalk_omsi.opl` are in the game's `plugins` folder (openOMSI: `%LOCALAPPDATA%\Programs\openOMSI\Plugins`). The plugin writes `openstalk_omsi.log` next to them. In openOMSI, *Settings → General → Online → Disable plugins* must be off (it is on after a new installation; the Dashboard shows a warning with a button to change it).
* **"Stalk: waiting"** – move the stalk once. If you use HidHide, add `OpenStalkBridge.exe` to its application list.
* **A function does nothing** – a red message names the game control that is missing; also check the **Log** page.
* **Double inputs** – turn off "Adaptive to ETS2/ATS" in Pit House and remove the stalk's bindings in the game.

## Uninstall

Windows Settings → Apps → **OpenStalk Bridge** → Uninstall. To remove the game parts as well: ETS2 / ATS `openstalk_plugin.dll` and `openstalk_inputs.txt` in `<game folder>\bin\win_x64\plugins`; BeamNG `OpenStalkBridge_BeamNG.zip` in its `mods` folder; OMSI 2 `openstalk_omsi.dll` / `.opl` in its `plugins` folder.

## Support

Open an [issue](../../issues) and attach the log file (**Log → Open log folder**, `openstalk.log`), your game and version, and what you pressed.

OpenStalk Bridge is an independent community project. It is not made, endorsed or supported by MOZA Racing, SCS Software, Kunos Simulazioni, BeamNG or MR Software. All product names and trademarks belong to their owners. Licensed under the [GNU GPL v3.0](LICENSE): you may use, change and share it freely, but changed versions must stay open source under the same license.

**Official releases are published only on this repository's [Releases](../../releases) page.** If you find OpenStalk Bridge somewhere else, it may be modified.

---

## Türkçe

**MOZA Multi-function Stalk**'u **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive** ve **OMSI 2**'de gerçek bir araçtaki gibi kullanmanı sağlar. Sinyaller kendiliğinden söner, far anahtarı oyunla hep aynı konumda kalır. Silecek, vites kolu, hız sabitleyici, retarder, otobüs kapıları ve daha fazlası hazır gelir.

OpenStalk Bridge ücretsiz ve açık kaynaklıdır, resmi bir MOZA uygulaması değildir. Arka planda, saatin yanındaki simgede sessizce çalışır. Oyunu açtığında zaten hazır olur.

Diğer seçeneklerle farkını görmek için yukarıdaki **How it compares** tablosuna göz at. Animasyonlu tanıtım için: **[makale (İngilizce)](docs/ARTICLE.md)**.

### İndirme ve gereksinimler

* **OpenStalkBridge-Setup.exe**'yi [Releases](../../releases) sayfasından indir.
* Windows 10 ya da 11 (64 bit). Arayüz için Microsoft Edge WebView2 gerekir. Windows 11'de zaten yüklü gelir.
* USB'ye takılı bir MOZA Multi-function Stalk.
* Şu oyunlardan en az biri: Euro Truck Simulator 2, American Truck Simulator (Steam ya da Steam dışı), Assetto Corsa EVO, BeamNG.drive, OMSI 2 (Steam ya da openOMSI).
* İstersen [HidHide](https://github.com/nefarius/HidHide) (ayrıntısı aşağıda).

Kurulum dosyası imzalı değil. Windows SmartScreen "Windows bilgisayarınızı korudu" uyarısı çıkarabilir. **Ek bilgi → Yine de çalıştır** demen yeterli.

### Neler var?

* **Kurar kurmaz çalışır.** Kolun 28 butonunun hepsine mantıklı bir görev atanmış olarak gelir.
* **Her şeyi değiştirebilirsin.** Atamalar sayfasındayken kolu oynat, o konumun satırı yanar. Yeni görevi tek tıkla seçersin.
* **Bir konuma birden fazla görev.** Basınca, kısa dokununca, uzun basınca, çift dokununca ya da bırakınca ayrı ayrı şeyler yaptırabilirsin. Örneğin basınca korna, uzun basınca havalı korna.
* **Gerçek kol gibi sinyal.** Kolu kilitlersen sinyal sen ortaya alana kadar yanar. Kısa dokunursan şerit değiştirmek için **3 kez yanıp söner**. MOZA kolu sinyal butonuna sadece kısa bir an bastığı için uygulama dokunuşla kilitlemeyi kolun orta konumuna bakarak ayırır.
* **Far anahtarı, uzun far ve selektör.** Selektör ister kolu tuttuğun sürece yanar, ister tuttuğun sürece **çakarlı** yanıp söner. İstersen **AB düzenine** de geçebilirsin: kolu çekince selektör, itince uzun far.
* **P / R / N / D vites kolu.** Kolun her kilitli konumu bir vites. Uygulama vitesi gerçek bir vites kolu gibi basılı tutar, şanzıman kendi kendine N'ye dönmez. P'ye alınca vites boşa düşer ve el freni çekilir, P'den çıkınca el freni iner. En alttaki yaylı konum el frenini çeker ya da indirir.
* **Tek hamlede doğru konum.** Far, vites, silecek ve retarder için oyunun doğrudan kontrolleri kullanılır (örneğin *kısa far*, *silecek 2. kademe*, *retarder 3. kademe*). Modlar arasında tek tek dolaşılmadığı için kol ile oyun hiç kopmaz.
* **Hız sabitleyici.** ON, OFF, SET/– ve RES/+ gerçek tırdaki gibi çalışır. **Hız limitine göre cruise** açıksa hız sabitleyici navigasyondaki hız sınırını takip eder. İstersen sınırın biraz üstünde ya da altında gidecek şekilde ayarlayabilirsin.
* **Sağ kol ve kaydırmalı anahtar senin seçimin.** Sağ kolun dört konumu da silecek kaydırmalı anahtarı da ayrı ayrı **vites kolu**, **silecek** ya da **retarder kolu** olabilir (Ayarlar → Genel). Varsayılan: kol = vites, kaydırmalı anahtar = silecek.
* **Silecekler** (MIST / OFF / INT / LO / HI), **dörtlüler** ve arka halkada **tepe lambası**.
* **Canlı panel.** Hız, hız sabitleyici, hız sınırı, lambalar, vites ve retarder tek ekranda. Aracın adını gösterir; tır mı, şehir otobüsü mü, şehirlerarası otobüs mü (ör. Scania Touring, Volvo 9700) yoksa araba mı (ATS'deki Ford ve Dodge'lar) kullandığını da kendisi anlar. OMSI 2'de kapıları, durak frenini, diz çökmeyi ve yolcunun durak isteğini gösterir.
* **Güvenli.** Kol çıkarılırsa, oyun kapanırsa ya da uygulama durursa basılı kalan her şeyi bırakır. Korna çalar halde kalmaz, selektör yanık kalmaz.
* **Kolay kurulum.** Panel'deki kart bulduğu oyunları listeler ve her birini tek tıkla kurar (eklenti, mod ya da tuşlar). Oyundaki eklenti eskiyse de haber verir.
* **Oyun ayarlarını kontrol eder.** Oyun bir kontrol adını tanımazsa ya da şanzıman H-shifter'da kalmışsa (P / R / N / D için *Otomatik* gerekir) kırmızı uyarı verir.
* **Arka planda çalışır.** İstersen Windows'la birlikte açılır. Pencereyi kapatınca uygulama kapanmaz, saatin yanına küçülür.
* **Güncelleme bildirimi.** Yeni sürüm çıkınca haber verir, tek tıkla indirirsin. Sen tıklamadan hiçbir şey kurulmaz, istersen kapatabilirsin.
* **Dil ve tema.** Türkçe, English, Deutsch, Español, Русский, 中文, 한국어. Koyu ve açık tema.

### Ne yapar, ne yapmaz?

OpenStalk Bridge kolun butonlarını Windows üzerinden okur ve her oyuna o oyunun izin verdiği yoldan aktarır: ETS2 / ATS ve OMSI 2'de oyunun **resmi eklenti arayüzü** (ETS2 / ATS bunu *OpenStalk Bridge* adında sanal bir kontrolcü olarak görür), BeamNG.drive'da küçük bir **mod**, eklentiler için giriş arayüzü olmayan Assetto Corsa EVO'da ise **tuş basışları**.

Oyunun belleğine müdahale etmez, veri toplamaz. Oyun dosyalarına yalnızca kurulumda dokunur: kopyaladığı eklenti ya da mod dosyaları, bir de AC EVO'da *Tuşları ata*'ya bastığında kontrol dosyasına eklediği eksik tuşlar (yedeği alınır). İnterneti yalnızca güncelleme kontrolü için kullanır, onu da kapatabilirsin.

### MOZA Pit House ve HidHide

* **MOZA Pit House**'ta kolun "Adaptive to ETS2/ATS" seçeneğini **kapat**. Açık kalırsa oyun her basışı iki kere algılar.
* Oyun hâlâ kola doğrudan tepki veriyorsa (genelde eski tuş atamalarından olur), iki yolun var. Ya oyunun kontrol ayarlarından kola ait atamaları sil, ya da kolu **HidHide** ile oyundan gizle ve `OpenStalkBridge.exe`'yi HidHide'ın uygulama listesine ekle.

### Kurulum

1. Oyunların açıksa kapat.
2. **OpenStalkBridge-Setup.exe**'yi çalıştır, dilini seç ve lisans sözleşmesini kabul et.
3. İstersen **Windows açılınca başlat** ve **Masaüstü kısayolu** kutularını işaretle.
4. OpenStalk Bridge'i aç. **Panel** bulduğu oyunları listeler: **Kur**'a (ETS2, ATS, BeamNG.drive, OMSI 2) ya da **Tuşları ata**'ya (AC EVO) bas. Bulamadığı oyun için **Oyun klasörünü seç…**.
5. ETS2 / ATS: oyunu aç, açılışta çıkan **SDK eklentileri / gelişmiş özellikler** uyarısını onayla.
6. Oyunun ayarlarında **hız sabitleyici adımını 5** yap (hız limitine göre cruise bunu ister) ve **otomatik şanzımana** geç (P / R / N / D bunu ister).
7. OpenStalk Bridge'in üst çubuğunda **Stalk: bağlı** ve **Oyun: bağlı** yazıyorsa her şey hazır.

**Güncelleme:** Oyunu kapat, yeni Setup'ı eskisinin üzerine kur, sonra Panel'deki kartta **Güncelle**'ye bas (BeamNG ve OMSI 2, oyun kapalıyken kendiliğinden güncellenir).

### Varsayılan atamalar

**Sol kol**
| Kolda | Oyunda |
|---|---|
| Uçtaki far anahtarı: OFF / park / kısa far | Farlar kapalı / park lambaları / kısa far |
| Kolu ileri itmek | Uzun farı aç / kapat |
| Kolu kendine çekmek | Selektör (ya da çakarlı, Ayarlar'dan seçilir) |
| Aşağı / yukarı | Sol / sağ sinyal (kısa dokunursan 3 kez yanıp söner) |
| Ortadaki anahtar (sis farı) | Açık olduğu sürece çakarlı |

**Sağ kol**
| Kolda | Oyunda |
|---|---|
| Yukarıdan aşağı P / R / N / D | Vites (P = boş + el freni) |
| En alt (yaylı) konum | El frenini çek / indir |
| Ön yıkama düğmesi | Korna |
| Silecek anahtarı MIST / OFF / INT / LO / HI | Ön silecekler |
| REAR halkası OFF / ON | Tepe lambasını kapat / aç |
| Arka yıkama sürgüsü | Dörtlüler |

**Hız sabitleyici kolu**
| Kolda | Oyunda |
|---|---|
| ON | Hız sabitleyiciyi aç |
| Kolu kendine çekmek | Hız sabitleyiciyi kapat |
| SET / – | Kapalıyken o anki hızı sabitler · Açıkken yavaşlatır (basılı tutarsan art arda yavaşlar) |
| RES / + | Kapalıyken son hıza geri döner · Açıkken hızlandırır (basılı tutarsan art arda hızlanır) |

Hız limitine göre cruise'u Panel'den açıp kapatabilir ya da istediğin bir tuşa atayabilirsin.

### Assetto Corsa EVO

![OpenStalk Bridge in Assetto Corsa EVO: car layout with signals, lights, rain light and wipers](docs/media/acevo.gif)

Kol AC EVO'ya doğrudan bağlanınca araba ile hemen senkronu kaybediyor: kol ortaya dönse de sinyal açık kalıyor, farlar ve silecekler kafasına göre değişiyor. OpenStalk Bridge arabanın durumunu AC EVO'nun paylaşılan belleğinden okur ve ETS2/ATS'deki gibi kolla senkron tutar. AC EVO'yu sürdüğünde uygulama kendiliğinden araba görünümüne geçer.

* Kol ortaya dönünce sinyal söner, kısa dokunuşta 3 kez yanıp söner
* Far ringinin üç konumu oyunun üç far kademesi: **kapalı / kısa / uzun**. Her konum tek bir tuş, bu yüzden farlar kolla ayrışamaz. Selektör, tuttuğun sürece uzuna çıkar (uzunlar açıksa kısaya iner) ve bırakınca eski kademeye döner
* Sağ kol gerçek arabadaki gibi silecek kolu (dinlenme = kapalı, sonra yavaş / orta / hızlı; çektiğin sürece siler). ETS2/ATS'deki gibi kaydırmalı silecek düğmesini mi tercih edersin? Ayarlar → Assetto Corsa EVO → Silecekler
* Sis düğmesini her ittiğinde arabanın sis / yağmur lambası açılır ya da kapanır. Panelde sadece arabada gerçekten olan lambalar görünür: arka sis (sarı), ön sis (yeşil, ör. Abarth 695) ya da yarış arabalarının kırmızı **RAIN** lambası
* Sürdüğün arabanın adını gösterir (uzun adlar resmî kısa haliyle); dörtlüler
* Tuşlar sadece AC EVO öndeki pencereyken gönderilir. AC EVO yönetici olarak çalışıyorsa Windows tuşları engeller: uygulama bunu söyler ve tek tıkla kendini yönetici olarak yeniden başlatır

**Bir kerelik kurulum:** AC EVO'da **Assists** bölümünde *Automatic Headlights* ve *Automatic Wipers*'ı kapat, **Controls**'ta far, sinyal, silecek, dörtlü ve yağmur lambası kontrollerinden kolu kaldır. **Tuşları OpenStalk kendisi atar:** oyun kapalıyken Panel'deki **Tuşları ata**'ya tıkla (oyun açıksa kapattığın anda atanır). Oyunun dosyasının yedeği alınır. Tuşların hepsi Numpad'de (NumLock açık; kapalıysa uygulama kendisi açar): Num 7 / Num 9 sinyaller, Num 8 dörtlüler, Num 5 Flashing Lights, Num 2 Rain Lights, Num 1 / Num 3 / Num 6 Light Stage 1 / 2 / 3, Num 0 / Num 4 / Num . / Num / Wipers Stage 1 / 2 / 4 / 5.

### BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

BeamNG.drive için küçük bir mod var; uygulama orada tuşa basmaz, mod sinyalleri, dörtlüleri, farları, sis farlarını, kornayı ve vitesi doğrudan ayarlar. Sinyaller kol ortaya gelince söner (kısa dokunuşta 3 yanıp sönme varsayılan olarak 2005 ve sonrası araçlarda, gerçekteki gibi), far ringi **kapalı / kısa / uzun** far, sağ kol **P / R / N / D** (BeamNG'de gerçek bir **P** var), sis düğmesi sis farlarını açıp kapatır. Hız sabitleyici kolu BeamNG'nin kendi **hız sabitleyicisini** kullanır: ON / OFF o anki hızı tutar, SET/– ve RES/+ **5 km/s** adımlarla değiştirir (basılı tutunca devam eder), OFF iptal eder, RES son hızı geri getirir. Yeni ya da resetlenen araba kolun bulunduğu vitese geçer; manuel arabalarda panelde vites numarası görünür ve kol vitese dokunmaz. Uzunlar açıkken selektör, çekili tuttuğun sürece kısaya düşer (birçok gerçek araçtaki gibi).

**Kurulum:** bir şey kopyalaman gerekmez. OpenStalk Bridge modunu BeamNG'nin `mods` klasörüne kendisi koyar, BeamNG ilk açıldığında panelde kısa bir kurulum gösterir (BeamNG zaten açıksa bir kez yeniden başlat). BeamNG'de tuş ataması gerekmez; daha önce kolu orada atadıysan o atamaları kaldır. BeamNG'nin Atamalar sayfasında **kendi kol düzeni** var, her konuma istediğin işlevi atayabilirsin.

### OMSI 2

![OMSI 2'de OpenStalk Bridge: istenen kapı, durak freni, diz çökme ve kırmızı DURACAK lambası](docs/media/omsi.gif)

OMSI 2'ye küçük bir eklenti kurulur (`openstalk_omsi.dll` + `.opl`). Kol, sürdüğün otobüsün kendi düğmelerine OMSI'nin tetik sistemiyle basar ve otobüsün durumunu geri okur. **OMSI 2 (Steam)** ve **openOMSI** ile çalışır; openOMSI önerilir.

* Sinyal kol ortaya dönünce söner, otobüs sinyali kendisi kapatsa bile kolla uyumlu kalır. Kısa dokunuş 3 kez yanıp söner
* Far halkası kapalı / park / kısa far; uzun far ve selektör otobüsün far anahtarındaki gibi
* **Cruise kolu = kapı kolu:** halka **ön kapıyı** açar / kapatır, yukarı itmek durak frenini çekip **yolcunun düğmeye bastığı kapıları** açar (istek yoksa bütün arka kapılar; tekrar itince kapatır), aşağı itmek **diz çökme (kneeling)**, çekmek **korna**
* **Sis anahtarı:** ilk basış ön sis (otobüste varsa), ikinci basış ön + arka, üçüncü basış hepsi kapalı
* **Sağ kol ve kaydırmalı anahtar:** her biri **silecek** (yukarı itince hızlanır, çekince su), **vites** (D / N / R) ya da **retarder** kolu olabilir. Varsayılan: sağ kol = silecek, kaydırmalı anahtar = vites. Otobüste retarder yoksa *Retarder yok* yazar
* **Otobüs paneli:** ön / arka kapılar, durak freni, diz çökme, sis lambaları, vites (manuel şanzımanlarda da) ve gerçek otobüslerdeki gibi kırmızı **DURACAK** lambası

**OMSI 2'de cruise kolu**

| Kol konumu | İşlev | Ne yapar |
|---|---|---|
| ON (halka), 25 | Ön kapı | Ön kapıyı açar / kapatır. Bazı otobüslerde bu kapı yalnızca durak freni çekiliyken hareket eder; otobüsün scripti bunu gösteriyorsa uygulama önce freni çeker. |
| RES / + (yukarı), 27 | Durak freni + istenen kapılar | Otobüste durak freni varsa önce onu çeker. Sonra **yolcunun durak düğmesine bastığı kapıları** açar. İstek yoksa bütün arka kapıları açar. Ön kapı kapalı kalır (otobüsün tek kapısı o değilse). Tekrar it: açık kapılar kapanır, ardından durak freni bırakılır. |
| SET / – (aşağı), 26 | Diz çökme (kneeling) | Otobüsü alçaltır / kaldırır. Otobüs yalnızca durak freni çekiliyken çöküyorsa uygulama önce onu çeker. |
| Çekmek, 28 | Korna | Tuttuğun sürece çalar. |

Sayılar Panel'deki düğme numaralarıdır. Her konumu **Atamalar** sayfasından değiştirebilirsin.

**Kurulum**

1. OMSI'yi kapat ve OpenStalk Bridge'i aç. OMSI 2'yi (Steam) ve openOMSI'yi bulur, eklentisini kendisi kurar. Oyun başka bir yerdeyse Panel'deki kartta ya da Ayarlar → OMSI 2'de **Oyun klasörünü seç…**'e bas.
2. **MOZA kolunun OMSI'deki atamalarını kaldır:** oyunun kontrolcü ayarlarında kola atanmış ne varsa sil. Yoksa her hareket iki kez sayılır; biri oyundan, biri uygulamadan gelir. Oyun bundan sonra kola bir şey atanmadığını söylerse bu doğru, öyle bırak.
3. **Yalnızca openOMSI:** yeni kurulumlarda eklentiler kapalı gelir. Uygulama bunu fark eder ve Panel'de **Aç** düğmesi gösterir (önce openOMSI'yi kapat). Elle yapmak için: openOMSI başlatıcısı → *Settings → General → Online → Disable plugins* **kapalı**.
4. Oyunu aç ve bir otobüse bin. Köşede küçük bir kutu *OpenStalk Bridge aktif* der. Gerçek tam ekranda görünmeyebilir; Ayarlar → OMSI 2'den kapatabilirsin.

**Ne kurulur ve ne yapar?**

Oyunun `plugins` klasörüne iki küçük dosya konur. Oyunun ya da otobüslerin hiçbir dosyası değiştirilmez.

| Dosya | Ne yapar |
|---|---|
| `openstalk_omsi.dll` | OMSI'nin yüklediği eklenti. Kendisi hiçbir şeye karar vermez: otobüsün düğmelerinin, lambalarının ve kapılarının durumunu uygulamaya bildirir (saniyede 20 kez) ve uygulamanın istediği tuşlara basar. |
| `openstalk_omsi.opl` | Düz bir metin dosyası: eklentinin kullanabileceği düğme ve tuşların listesi. Uygulama bunu sende kurulu otobüslerden çıkarıp yazar. |
| `openstalk_omsi.log` | Hata bildirimleri için eklentinin tuttuğu kayıt. Uygulamadaki **Log'ları dışa aktar** bunu da ekler. |

Eklenti ve uygulama yalnızca bilgisayarının içinde (127.0.0.1) haberleşir. Kaldırmak için Ayarlar'dan OMSI 2'yi kapat (ya da uygulamayı kaldır) ve bu üç dosyayı sil.

**Her otobüste doğru düğmeyi nasıl buluyor?**

OMSI'de ortak bir kontrol listesi yok: her otobüs düğmelerine kendi scriptlerinde, istediği dilde ad veriyor. Bu yüzden uygulama markaya ya da ada göre gitmez:

1. **Sendeki otobüsleri okur.** Uygulama kurulu her otobüsün script dosyalarını okur (hiçbirini değiştirmez) ve eklentinin listesini kendisi güncel tutar. Sonradan otobüs eklersen de böyle.
2. **Tuşları oyunun dışında dener.** Bir otobüse bindiğinde uygulama o otobüsün scriptlerini arka planda, kendi küçük script motorunda çalıştırır. Orada her tuşa basıp ne olduğuna bakar: hangi lamba yanıyor, hangi kapı oynuyor, otobüs çöküyor mu, silecek ne hızda hareket ediyor.
3. **Oyunda yalnızca doğru tuşa basar**, sonra düğmenin gerçekten yerine geçtiğini otobüsün durumundan kontrol eder. Kol ve otobüs böyle uyumlu kalır.

OMSI eklentinin listesini yalnızca açılırken okur. Bu yüzden yeni bir otobüs ekledikten sonra oyunu bir kez yeniden başlatmak gerekebilir; gerektiğinde uygulama bunu oyunun içinde söyler. Bir otobüsün scriptleri okunamıyorsa uygulama, 1.000'den fazla script dosyasından bildiği yaygın adlara döner. Sinyal, korna ve vites her zaman OMSI'nin ortak tuş adlarını kullanır. Her otobüs kusursuz olmayabilir: bir şey tepki vermiyorsa [OMSI 2 otobüs formunu](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml) doldur; otobüsün adını ve dışa aktardığın kayıtları ekle.

### Sorun mu var?

* **"Oyun: bağlı değil"** yazıyor: Oyun kapalıyken eklentiyi tekrar kur (Ayarlar → Oyun plugini). Oyun açılınca SDK uyarısını onaylamayı unutma.
* **"Stalk: bekleniyor"** yazıyor: Kolu bir kere oynat. HidHide kullanıyorsan `OpenStalkBridge.exe`'yi uygulama listesine eklediğinden emin ol.
* **Bir tuş hiçbir şey yapmıyor:** Ekranda kırmızı bir uyarı çıkar ve hangi oyun kontrolünün eksik olduğunu yazar. **Kayıt** sayfasına da bir bak.
* **Her basış iki kere algılanıyor:** Pit House'ta "Adaptive to ETS2/ATS"yi kapat ve oyundaki kol atamalarını sil.

### Kaldırma

Windows Ayarları → Uygulamalar → **OpenStalk Bridge** → Kaldır. Oyun eklentisini de silmek istersen `<oyun klasörü>\bin\win_x64\plugins` içindeki `openstalk_plugin.dll` ve `openstalk_inputs.txt` dosyalarını sil.

### Destek

Bir [issue](../../issues) aç. Kayıt dosyasını (**Kayıt → Kayıt klasörünü aç**, `openstalk.log`) ekle, hangi oyunu ve sürümü oynadığını, neye bastığını ve ne olduğunu yaz.

OpenStalk Bridge bağımsız bir topluluk projesidir. MOZA Racing, SCS Software, Kunos Simulazioni, BeamNG ya da MR Software ile bir bağlantısı yoktur, onlar tarafından yapılmamış veya onaylanmamıştır. Bütün ürün adları ve markalar sahiplerine aittir. [GNU GPL v3.0](LICENSE) lisansıyla dağıtılır: istediğin gibi kullanabilir, değiştirebilir ve paylaşabilirsin, ama değiştirilmiş sürümler de aynı lisansla açık kaynak olmak zorunda.

**Resmi sürümler yalnızca bu reponun [Releases](../../releases) sayfasında yayınlanır.** OpenStalk Bridge'i başka bir yerde görürsen değiştirilmiş olabilir.

---

## Deutsch

Nutze den **MOZA-Multifunktionshebel** in **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive** und **OMSI 2** wie im echten Fahrzeug: Blinker, die sich selbst zurückstellen, ein Lichtschalter passend zum Spiel, Scheibenwischer, Wählhebel, Tempomat, Retarder und mehr.

OpenStalk Bridge ist kostenlos, quelloffen und inoffiziell. Es läuft unauffällig im Infobereich und ist bereit, bevor du das Spiel startest.

Einen Vergleich mit anderen Lösungen zeigt die Tabelle **How it compares** oben.

### Download und Voraussetzungen

* **OpenStalkBridge-Setup.exe** auf der Seite [Releases](../../releases) herunterladen.
* Windows 10 oder 11 (64 Bit). Die Oberfläche nutzt Microsoft Edge WebView2, das in Windows 11 enthalten ist.
* MOZA-Multifunktionshebel, per USB angeschlossen.
* Mindestens eines davon: Euro Truck Simulator 2, American Truck Simulator (Steam oder eigenständig), Assetto Corsa EVO, BeamNG.drive, OMSI 2 (Steam oder openOMSI).
* Optional: [HidHide](https://github.com/nefarius/HidHide), siehe unten.

Das Installationsprogramm ist nicht digital signiert. Windows SmartScreen zeigt eventuell "Der Computer wurde durch Windows geschützt": **Weitere Informationen → Trotzdem ausführen** wählen.

### Funktionen

* **Sofort einsatzbereit** – alle 28 Tasten des Hebels haben eine sinnvolle Standardfunktion.
* **Frei anpassbar** – auf der Seite Belegung eine Hebelposition betätigen, ihre Zeile leuchtet auf; mit einem Klick eine neue Funktion wählen.
* **Mehrere Funktionen pro Position** – Drücken, Tippen, Lang drücken, Doppeltippen oder Loslassen (z. B. Drücken = Hupe, Lang drücken = Drucklufthorn).
* **Blinker wie beim echten Hebel** – eingerastet bleibt der Blinker an, bis Sie den Hebel in die Mitte zurückführen; kurzes Antippen gibt den **Komfortblinker (3x)** für Spurwechsel. Weil der MOZA-Hebel seine Blinkertasten nur kurz auslöst, unterscheidet die App Antippen und Einrasten an der Mittelstellung.
* **Lichtschalter, Fernlicht und Lichthupe** – Lichthupe solange gehalten oder als **Stroboskop**. Optionales **EU-Layout** (Ziehen = Lichthupe, Drücken = Fernlicht).
* **Wählhebel P / R / N / D** – jede Raststellung ist eine Fahrstufe und wird wie bei einem echten Wählhebel gehalten, das Getriebe springt nicht auf N zurück. P schaltet auf Neutral und zieht die Feststellbremse an; beim Verlassen von P wird sie gelöst. Die federnde unterste Stellung schaltet die Feststellbremse an / aus.
* **Genaue Stellung in einem Schritt** – Licht, Fahrstufe, Scheibenwischer und Retarder nutzen die direkten Steuerungen des Spiels (z. B. *Abblendlicht*, *Wischer Stufe 2*, *Retarder Stufe 3*) statt durch Modi zu schalten, so geraten Hebel und Spiel nie auseinander.
* **Tempomat** – ON, OFF, SET/– und RES/+ funktionieren wie im echten Lkw. Der **Tempolimit-Tempomat** folgt dem Tempolimit der Navigation, optional mit Versatz.
* **Rechter Hebel und Schiebeschalter nach Wahl** – die vier Raststellungen des rechten Hebels und der Wischer-Schiebeschalter können jeweils **Wählhebel**, **Scheibenwischer** oder **Retarderhebel** sein (Einstellungen → Allgemein). Standard: Hebel = Gänge, Schiebeschalter = Wischer.
* **Scheibenwischer** MIST / OFF / INT / LO / HI, **Warnblinker** und **Rundumleuchte** am hinteren Ring.
* **Live-Übersicht** – Geschwindigkeit, Tempomat, Tempolimit, Leuchten, Gang und Retarder auf einen Blick. Zeigt den Namen des Fahrzeugs und erkennt Lkw, Stadtbus, Reisebus (z. B. Scania Touring, Volvo 9700) oder Auto (die Ford- und Dodge-Autos in ATS).
* **Sicherheit zuerst** – alle gehaltenen Eingaben werden gelöst, wenn der Hebel abgesteckt wird, das Spiel schließt oder die App stoppt.
* **Geführte Einrichtung** – eine Karte in der Übersicht listet die gefundenen Spiele und richtet jedes mit einem Klick ein (Plugin, Mod oder Tasten), und meldet, wenn das Plugin in einem Spiel veraltet ist.
* **Prüft Ihre Spieleinstellungen** – warnt rot, wenn das Spiel einen Steuerungsnamen nicht kennt oder das Getriebe auf H-Schaltung steht (P / R / N / D braucht *Automatik*).
* **Infobereich-App** – startet auf Wunsch mit Windows, die Schließen-Taste minimiert in den Infobereich.
* **Update-Hinweis** – meldet neue Versionen mit direktem Download-Link. Ohne Ihren Klick wird nichts installiert, und der Hinweis lässt sich abschalten.
* **Sprachen** – English, Türkçe, Deutsch, Español, Русский, 中文, 한국어. Dunkles und helles Design.

### Was es macht – und was nicht

OpenStalk Bridge liest die Tasten des Hebels über Windows und übergibt sie so, wie es jedes Spiel erlaubt: über die **offizielle Plugin-Schnittstelle** in ETS2 / ATS (das Spiel sieht einen virtuellen Controller namens *OpenStalk Bridge*) und OMSI 2, über einen kleinen **Mod** in BeamNG.drive und über **Tastendrücke** in Assetto Corsa EVO, das keine Eingabe-Schnittstelle für Add-ons hat.

Es greift nicht in den Speicher eines Spiels ein und sammelt keine Daten. Spieldateien werden nur bei der Einrichtung berührt: die kopierten Plugin- oder Mod-Dateien und in AC EVO die fehlenden Tasten, die es bei *Tasten belegen* in die Steuerungsdatei schreibt (mit Sicherung). Das Internet nutzt es nur für die abschaltbare Update-Prüfung.

### MOZA Pit House und HidHide

* In **MOZA Pit House** für den Hebel "Adaptive to ETS2/ATS" **ausschalten**. Sonst erhält das Spiel jeden Druck doppelt.
* Reagiert das Spiel weiterhin direkt auf den Hebel (z. B. wegen alter Belegungen), entweder die Belegungen des Hebels in den Spiel-Steuerungen löschen oder den Hebel mit **HidHide** vor dem Spiel verstecken und `OpenStalkBridge.exe` in die Anwendungsliste von HidHide aufnehmen.

### Installation

1. Spiele schließen.
2. **OpenStalkBridge-Setup.exe** ausführen, Sprache wählen und die Lizenz akzeptieren.
3. Optional: **Mit Windows starten** und **Desktop-Verknüpfung** ankreuzen.
4. OpenStalk Bridge öffnen. Die **Übersicht** listet die gefundenen Spiele: **Installieren** (ETS2, ATS, BeamNG.drive, OMSI 2) oder **Tasten belegen** (AC EVO) klicken. Wird ein Spiel nicht gefunden: **Spielordner wählen…**.
5. ETS2 / ATS: Spiel starten und den Hinweis zu **SDK-Plugins / erweiterten Funktionen** bestätigen.
6. In den Spieloptionen die **Tempomat-Schrittweite auf 5** stellen (für den Tempolimit-Tempomat) und ein **Automatikgetriebe** nutzen (für P / R / N / D).
7. Die obere Leiste von OpenStalk Bridge zeigt **Hebel: verbunden** und **Spiel: verbunden**.

**Aktualisieren:** Spiel schließen, das neue Setup über die alte Version installieren und danach auf der Karte in der Übersicht **Aktualisieren** drücken (BeamNG und OMSI 2 werden bei geschlossenem Spiel von selbst aktualisiert).

### Standardbelegung

**Linker Hebel**
| Hebelposition | Funktion |
|---|---|
| Lichtschalter an der Spitze: OFF / Standlicht / Abblendlicht | Licht aus / Standlicht / Abblendlicht |
| Nach vorn drücken | Fernlicht ein / aus |
| Ziehen | Lichthupe (oder Stroboskop, siehe Einstellungen) |
| Nach unten / oben | Blinker links / rechts (kurz antippen = Komfortblinker) |
| Schalter in der Mitte (Nebelscheinwerfer) | Stroboskop, solange eingeschaltet |

**Rechter Hebel**
| Hebelposition | Funktion |
|---|---|
| Hebelstellungen von oben: P / R / N / D | Wählhebel (P = Neutral + Feststellbremse) |
| Unterste Stellung (federnd) | Feststellbremse an / aus |
| Waschtaste | Hupe |
| Wischerschieber MIST / OFF / INT / LO / HI | Frontscheibenwischer |
| REAR-Ring OFF / ON | Rundumleuchte aus / an |
| Hinterer Waschschieber | Warnblinker |

**Tempomathebel**
| Hebelposition | Funktion |
|---|---|
| ON | Tempomat ein |
| Ziehen | Tempomat aus |
| SET / – | Aus: aktuelle Geschwindigkeit setzen · An: langsamer (halten = wiederholen) |
| RES / + | Aus: letzte Geschwindigkeit fortsetzen · An: schneller (halten = wiederholen) |

Der Tempolimit-Tempomat wird in der Übersicht geschaltet oder auf eine beliebige Taste gelegt.

### Assetto Corsa EVO

![OpenStalk Bridge in Assetto Corsa EVO: car layout with signals, lights, rain light and wipers](docs/media/acevo.gif)

Direkt in AC EVO belegt, verliert der Hebel sofort den Gleichlauf mit dem Auto: Der Blinker bleibt an, obwohl der Hebel in der Mitte ist, Licht und Wischer springen. OpenStalk Bridge liest den Zustand des Autos aus dem Shared Memory von AC EVO und hält ihn wie in ETS2/ATS im Einklang mit dem Hebel. Beim Fahren in AC EVO wechselt die App von selbst auf eine Auto-Ansicht.

* Blinker stellen sich zurück, sobald der Hebel in die Mitte kommt; kurzes Antippen = 3× Komfortblinker
* Die drei Stellungen des Lichtrings sind die drei Lichtstufen des Spiels: **aus / Abblendlicht / Fernlicht**. Eine Taste pro Stellung, daher kann das Licht nicht aus dem Takt geraten. Die Lichthupe schaltet beim Ziehen auf Fernlicht (bei Fernlicht auf Abblendlicht) und danach zurück
* Rechter Hebel = Wischerhebel wie im echten Auto (Ruhe = aus, dann langsam / mittel / schnell; Ziehen wischt, solange gehalten). Lieber der Wischer-Schiebeschalter wie in ETS2/ATS? Einstellungen → Assetto Corsa EVO → Scheibenwischer
* Jedes Antippen des Nebelschalters schaltet Nebel- / Regenlicht des Autos ein oder aus. Die Übersicht zeigt nur die Leuchten, die das Auto wirklich hat: Nebelschlussleuchte (gelb), Nebelscheinwerfer (grün, z. B. Abarth 695) oder das rote **RAIN**-Licht der Rennwagen
* Zeigt das gefahrene Auto (lange Namen in kurzer offizieller Form); Warnblinker
* Tasten werden nur gesendet, solange AC EVO das vordere Fenster ist. Läuft AC EVO als Administrator, blockiert Windows sie: Die App meldet das und startet sich mit einem Klick als Administrator neu

**Einmalige Einrichtung:** In AC EVO unter **Assists** *Automatic Headlights* und *Automatic Wipers* ausschalten und unter **Controls** den Hebel bei Licht, Blinkern, Wischern, Warnblinker und Regenlicht entfernen. **Die Tasten belegt OpenStalk selbst:** bei geschlossenem Spiel auf der Übersicht **Tasten belegen** klicken (läuft das Spiel, passiert es, sobald du es schließt). Eine Sicherung der Spieldatei wird angelegt. Alle Tasten liegen auf dem Ziffernblock (NumLock an; ist es aus, schaltet die App es selbst ein): Num 7 / Num 9 Blinker, Num 8 Warnblinker, Num 5 Flashing Lights, Num 2 Rain Lights, Num 1 / Num 3 / Num 6 Light Stage 1 / 2 / 3, Num 0 / Num 4 / Num , / Num / Wipers Stage 1 / 2 / 4 / 5.

### BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

Für BeamNG.drive gibt es einen kleinen Mod; die App drückt dort keine Tasten, der Mod setzt Blinker, Warnblinker, Licht, Nebelscheinwerfer, Hupe und Gang direkt. Blinker stellen sich in der Mitte zurück, der Lichtring schaltet **aus / Abblendlicht / Fernlicht**, der rechte Hebel ist der Wählhebel **P / R / N / D** (BeamNG hat ein echtes **P**), der Nebelschalter schaltet die Nebelscheinwerfer. Der Tempomathebel steuert den **Tempomat** von BeamNG: ON / OFF hält die aktuelle Geschwindigkeit, SET/– und RES/+ ändern sie in **5-km/h**-Schritten (halten für mehr), OFF bricht ab und RES holt die letzte Geschwindigkeit zurück. Ein neues oder zurückgesetztes Auto kommt in die Stufe des Hebels; bei Schaltwagen zeigt die Übersicht den Gang, und der Hebel lässt die Gänge in Ruhe. Lichthupe geht auch bei Fernlicht (es wird kurz abgeblendet).

**Einrichtung:** nichts zu kopieren. OpenStalk Bridge legt seinen Mod selbst in den `mods`-Ordner von BeamNG und zeigt beim ersten Start von BeamNG eine kurze Einrichtung auf der Übersicht (lief BeamNG schon, einmal neu starten). Keine Tastenbelegung in BeamNG nötig; falls du den Hebel dort belegt hast, diese Belegungen entfernen. BeamNG hat auf der Seite Belegung **eine eigene Hebelbelegung**, jede Stellung lässt sich frei belegen.

### OMSI 2

![OpenStalk Bridge in OMSI 2: angeforderte Tür, Haltestellenbremse, Kneeling und die rote Haltewunsch-Anzeige](docs/media/omsi.gif)

OMSI 2 bekommt ein kleines eigenes Plugin (`openstalk_omsi.dll` + `.opl`). Der Hebel betätigt die Schalter des Busses über das Trigger-System von OMSI und liest den Zustand des Busses zurück. Läuft mit **OMSI 2 (Steam)** und **openOMSI**; openOMSI wird empfohlen.

* Blinker stellen sich in der Mitte zurück, auch wenn ein Bus selbst zurückstellt; kurzes Antippen = 3-mal blinken
* Lichtring aus / Standlicht / Abblendlicht, Fernlicht und Lichthupe wie am Lichtschalter des Busses
* **Tempomathebel = Türhebel:** der Ring öffnet / schließt die **Vordertür**, nach oben legt die Haltestellenbremse ein und öffnet **die Türen, an denen ein Fahrgast gedrückt hat** (ohne Haltewunsch alle hinteren Türen; erneut = schließen), nach unten = **Kneeling**, Ziehen = Hupe
* **Nebelschalter:** erstes Schalten Nebelscheinwerfer (wenn vorhanden), zweites vorne + Nebelschlussleuchte, drittes aus
* **Rechter Hebel und Schiebeschalter:** jeweils **Scheibenwischer** (nach oben = schneller, Ziehen = Waschen), **Wählhebel** (D / N / R) oder **Retarder**. Standard: rechter Hebel = Wischer, Schiebeschalter = Gänge. Hat der Bus keinen Retarder, steht dort *Kein Retarder*
* **Bus-Übersicht:** Vorder- / Hintertüren, Haltestellenbremse, Kneeling, Nebellampen, Gang (auch Schaltgetriebe) und eine rote Haltewunsch-Anzeige wie im echten Bus: **WAGEN HÄLT**

**Der Tempomathebel in OMSI 2**

| Hebelstellung | Funktion | Was passiert |
|---|---|---|
| ON (Ring), 25 | Vordertür | Öffnet / schließt die Vordertür. Bei manchen Bussen bewegt sie sich nur mit eingelegter Haltestellenbremse; zeigt das Skript des Busses das, legt die App die Bremse zuerst ein. |
| RES / + (nach oben), 27 | Haltestellenbremse + angeforderte Türen | Legt zuerst die Haltestellenbremse ein, wenn der Bus eine hat. Öffnet dann **die Türen, an denen ein Fahrgast den Haltewunsch gedrückt hat**. Ohne Haltewunsch öffnen alle hinteren Türen. Die Vordertür bleibt zu (außer sie ist die einzige Tür). Erneut drücken: die offenen Türen schließen, danach löst sich die Haltestellenbremse. |
| SET / – (nach unten), 26 | Kneeling | Senkt / hebt den Bus. Kniet der Bus nur mit Haltestellenbremse, legt die App sie zuerst ein. |
| Ziehen, 28 | Hupe | Hupt, solange du ziehst. |

Die Zahlen sind die Tastennummern in der Übersicht. Jede Stellung lässt sich auf der Seite **Belegung** ändern.

**Einrichtung**

1. OMSI schließen und OpenStalk Bridge öffnen. Die App findet OMSI 2 (Steam) und openOMSI und installiert ihr Plugin selbst. Liegt das Spiel woanders, auf der Karte in der Übersicht oder unter Einstellungen → OMSI 2 **Spielordner wählen…** klicken.
2. **Den MOZA-Hebel aus der Steuerung von OMSI entfernen:** in den Controller-Einstellungen des Spiels alles löschen, was dem Hebel zugewiesen ist. Sonst zählt jede Bewegung doppelt, einmal vom Spiel und einmal von der App. Meldet das Spiel danach, dass dem Hebel nichts zugewiesen ist, ist das richtig: so lassen.
3. **Nur openOMSI:** Neue Installationen starten mit abgeschalteten Plugins. Die App bemerkt das und zeigt in der Übersicht den Knopf **Einschalten** (openOMSI vorher schließen). Von Hand: openOMSI-Launcher → *Settings → General → Online → Disable plugins* **aus**.
4. Spiel starten und in einen Bus steigen. Ein kleines Feld in der Ecke meldet *OpenStalk Bridge ist aktiv*. Im exklusiven Vollbild ist es evtl. nicht zu sehen; abschalten lässt es sich unter Einstellungen → OMSI 2.

**Was installiert wird und was es tut**

Zwei kleine Dateien kommen in den Ordner `plugins` des Spiels. Keine Datei des Spiels oder eines Busses wird geändert.

| Datei | Was sie tut |
|---|---|
| `openstalk_omsi.dll` | Das Plugin, das OMSI lädt. Es entscheidet nichts selbst: Es meldet der App 20-mal pro Sekunde, wie Schalter, Lampen und Türen des Busses stehen, und drückt die Tasten, die die App verlangt. |
| `openstalk_omsi.opl` | Eine einfache Textdatei: die Liste der Schalter und Tasten, die das Plugin benutzen darf. Die App schreibt sie anhand der bei dir installierten Busse. |
| `openstalk_omsi.log` | Protokoll des Plugins für Fehlerberichte. **Logs exportieren** in der App nimmt es mit auf. |

Plugin und App sprechen nur innerhalb deines PCs miteinander (127.0.0.1). Zum Entfernen OMSI 2 in den Einstellungen abschalten (oder die App deinstallieren) und diese drei Dateien löschen.

**Wie es bei jedem Bus den richtigen Schalter findet**

OMSI hat keine gemeinsame Liste von Steuerbefehlen: Jeder Bus benennt seine Schalter in seinen eigenen Skripten, in beliebiger Sprache. Deshalb geht die App nicht nach Marke oder Namen:

1. **Sie liest deine Busse.** Die App geht die Skriptdateien aller installierten Busse durch (nur lesend) und hält die Liste des Plugins selbst aktuell, auch wenn du später einen Bus hinzufügst.
2. **Sie probiert die Tasten außerhalb des Spiels.** Steigst du in einen Bus, führt die App dessen Skripte im Hintergrund in einer eigenen kleinen Skript-Engine aus. Dort drückt sie jede Taste und schaut, was geschieht: welche Lampe angeht, welche Tür sich bewegt, ob der Bus kniet, wie schnell der Wischer läuft.
3. **Im Spiel drückt sie nur die richtige Taste** und prüft dann am Zustand des Busses, ob sich der Schalter wirklich bewegt hat. So bleiben Hebel und Bus im Gleichlauf.

OMSI liest die Liste des Plugins nur beim Start. Nach einem neuen Bus kann deshalb ein Neustart des Spiels nötig sein; die App sagt es dir dann im Spiel. Lassen sich die Skripte eines Busses nicht lesen, nutzt die App die verbreiteten Namen, die sie aus über 1.000 Skriptdateien kennt. Blinker, Hupe und Gänge nutzen immer die gemeinsamen Tastennamen von OMSI. Nicht jeder Bus wird perfekt sein: Reagiert etwas nicht, bitte das [Formular für OMSI-2-Busse](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml) mit dem Namen des Busses und den exportierten Logs ausfüllen.

### Fehlerbehebung

* **"Spiel: nicht verbunden"** – Plugin bei geschlossenem Spiel erneut installieren (Einstellungen → Spiel-Plugin) und beim Spielstart den SDK-Hinweis bestätigen.
* **"Hebel: wartet"** – den Hebel einmal bewegen. Bei HidHide `OpenStalkBridge.exe` in die Anwendungsliste aufnehmen.
* **Eine Funktion reagiert nicht** – eine rote Meldung nennt die fehlende Spielsteuerung; außerdem die Seite **Protokoll** prüfen.
* **Doppelte Eingaben** – in Pit House "Adaptive to ETS2/ATS" ausschalten und die Hebel-Belegungen im Spiel löschen.

### Deinstallation

Windows-Einstellungen → Apps → **OpenStalk Bridge** → Deinstallieren. Um auch das Spiel-Plugin zu entfernen, `openstalk_plugin.dll` und `openstalk_inputs.txt` aus `<Spielordner>\bin\win_x64\plugins` löschen.

### Support

Ein [Issue](../../issues) eröffnen und die Protokolldatei (**Protokoll → Protokollordner öffnen**, `openstalk.log`), Spiel und Version sowie die gedrückte Position angeben.

OpenStalk Bridge ist ein unabhängiges Community-Projekt. Es wird nicht von MOZA Racing, SCS Software, Kunos Simulazioni, BeamNG oder MR Software hergestellt, unterstützt oder empfohlen. Alle Produktnamen und Marken gehören ihren Eigentümern. Lizenz: [GNU GPL v3.0](LICENSE). Sie dürfen die Software frei nutzen, verändern und weitergeben, veränderte Versionen müssen aber unter derselben Lizenz Open Source bleiben.

**Offizielle Versionen erscheinen nur auf der [Releases](../../releases)-Seite dieses Repositorys.** Wenn Sie OpenStalk Bridge woanders finden, ist es möglicherweise verändert.

---

## Español

Usa la **MOZA Multi-function Stalk** en **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive** y **OMSI 2** como una palanca de verdad: intermitentes que se apagan solos, un mando de luces que siempre coincide con el juego, limpiaparabrisas, selector de marchas, control de crucero, retardador y más.

OpenStalk Bridge es gratis, de código abierto y no oficial. Funciona en segundo plano desde la bandeja del sistema. Toda la app está en español. 🌐 **[Página web en español](https://ageldev.github.io/OpenStalkBridge/es/)**

### Descarga e instalación

* Windows 10 / 11 (64 bits). Descarga **OpenStalkBridge-Setup** desde la [página de la versión](https://github.com/ageldev/OpenStalkBridge/releases/latest).
* **ETS2 / ATS:** cierra el juego, abre la app y pulsa **Instalar** en el Panel. Inicia el juego y pulsa **OK** en el mensaje “Advanced SDK features”.
* **MOZA Pit House:** desactiva “Adaptive to ETS2/ATS” para la palanca y quita las asignaciones de la palanca en los controles del juego.
* **P / R / N / D:** pon la transmisión del juego en **Automática**.

### Funciones

* **Intermitentes como una palanca real** – fijada, sigue encendido hasta volver al centro; un toque corto da el intermitente de confort de 3 destellos.
* **Las luces siempre coinciden** – mando de luces, luz larga y ráfaga con los controles directos del juego.
* **Selector P / R / N / D**, **control de crucero** (también según el límite de velocidad), **limpias**, **retardador**, **emergencia** y **rotativo**. La palanca derecha y el interruptor deslizante pueden ser marchas, limpias o retardador.
* **Idiomas:** English, Türkçe, Deutsch, Español, Русский, 中文, 한국어.
* **Cada posición se puede reasignar** – pulsar, toque, pulsación larga, doble toque y soltar.
* **Panel en directo** – muestra el nombre del vehículo y si es un camión, un autobús, un autocar o un coche.

### Assetto Corsa EVO, BeamNG.drive y OMSI 2

* **AC EVO:** en **Assists** desactiva *Automatic Headlights* y *Automatic Wipers*, y en **Controls** quita la palanca de luces, intermitentes, limpias, emergencia y luz de lluvia. **OpenStalk asigna sus teclas en AC EVO por sí solo:** pulsa **Asignar teclas** en el Panel con el juego cerrado (si está abierto, se hace al cerrarlo). Todas en el teclado numérico (NumLock activado; si está apagado, la app lo activa sola). El anillo de luces = apagadas / cortas / largas.
* **BeamNG.drive:** la app coloca su mod en la carpeta `mods` de BeamNG por sí sola (si BeamNG ya estaba abierto, reinícialo una vez). No hace falta asignar teclas. Derecha = **P / R / N / D**. La palanca de crucero maneja el **control de crucero** de BeamNG en pasos de **5 km/h**. En coches manuales el panel muestra la marcha. BeamNG tiene su propio esquema de palanca en la página Asignación.
* **OMSI 2 (Steam y openOMSI):** la app instala su pequeño plugin sola. La palanca de crucero es la palanca de puertas: el anillo = puerta delantera, arriba = **solo las puertas donde un pasajero pidió parada**, abajo = kneeling, tirar = claxon. El interruptor de niebla: antiniebla delantero → delantero + trasero → apagado. La palanca derecha y el interruptor deslizante pueden ser limpias, marchas o retardador. El panel muestra puertas, freno de parada y en rojo **PARADA SOLICITADA**.

#### OMSI 2

**La palanca de crucero en OMSI 2**

| Posición | Función | Qué hace |
|---|---|---|
| ON (anillo), 25 | Puerta delantera | Abre / cierra la puerta delantera. En algunos autobuses solo se mueve con el freno de parada puesto; si el script del autobús lo indica, la app lo pone antes. |
| RES / + (arriba), 27 | Freno de parada + puertas solicitadas | Primero pone el freno de parada, si el autobús lo tiene. Después abre **las puertas donde un pasajero pidió parada**. Si nadie la pidió, abre todas las traseras. La delantera queda cerrada (salvo que sea la única). Otra vez: las puertas abiertas se cierran y luego se suelta el freno de parada. |
| SET / – (abajo), 26 | Kneeling | Baja / sube el autobús. Si solo se arrodilla con el freno de parada puesto, la app lo pone antes. |
| Tirar, 28 | Claxon | Suena mientras tires. |

Los números son los de los botones en el Panel. Cada posición se puede cambiar en la página **Asignación**.

**Configuración**

1. Cierra OMSI y abre OpenStalk Bridge. Encuentra OMSI 2 (Steam) y openOMSI e instala su plugin sola. Si el juego está en otra carpeta, pulsa **Elegir carpeta del juego…** en la tarjeta del Panel o en Ajustes → OMSI 2.
2. **Quita la palanca MOZA de los controles de OMSI:** borra todo lo asignado a la palanca en los ajustes de mandos del juego. Si no, cada movimiento cuenta dos veces, una por el juego y otra por la app. Si después el juego avisa de que la palanca no tiene nada asignado, es correcto: déjalo así.
3. **Solo openOMSI:** las instalaciones nuevas empiezan con los plugins desactivados. La app lo detecta y muestra un botón **Activar** en el Panel (cierra antes openOMSI). A mano: launcher de openOMSI → *Settings → General → Online → Disable plugins* **desactivado**.
4. Inicia el juego y sube a un autobús. Un pequeño cuadro en la esquina dice *OpenStalk Bridge está activo*. En pantalla completa exclusiva puede no verse; se desactiva en Ajustes → OMSI 2.

**Qué se instala y qué hace**

Dos archivos pequeños van a la carpeta `plugins` del juego. No se modifica ningún archivo del juego ni de los autobuses.

| Archivo | Qué hace |
|---|---|
| `openstalk_omsi.dll` | El plugin que carga OMSI. No decide nada por sí mismo: informa a la app del estado de los interruptores, luces y puertas del autobús (20 veces por segundo) y pulsa las teclas que la app le pide. |
| `openstalk_omsi.opl` | Un archivo de texto: la lista de interruptores y teclas que el plugin puede usar. La app la escribe a partir de los autobuses que tienes instalados. |
| `openstalk_omsi.log` | Registro del plugin para informes de errores. **Exportar registros** en la app lo incluye. |

El plugin y la app solo se comunican dentro de tu PC (127.0.0.1). Para quitarlo, desactiva OMSI 2 en Ajustes (o desinstala la app) y borra estos tres archivos.

**Cómo encuentra el interruptor correcto en cada autobús**

OMSI no tiene una lista común de mandos: cada autobús nombra sus interruptores en sus propios scripts, en cualquier idioma. Por eso la app no se guía por la marca ni por el nombre:

1. **Lee los autobuses que tienes.** La app recorre los scripts de todos los autobuses instalados (solo lectura) y mantiene al día la lista del plugin por sí sola, también cuando añades un autobús más tarde.
2. **Prueba las teclas fuera del juego.** Al subir a un autobús, la app ejecuta sus scripts en segundo plano, en un pequeño motor propio. Allí pulsa cada tecla y mira qué pasa: qué luz se enciende, qué puerta se mueve, si el autobús se arrodilla, a qué velocidad va el limpiaparabrisas.
3. **En el juego pulsa solo la tecla correcta** y luego comprueba en el estado del autobús que el interruptor se ha movido de verdad. Así la palanca y el autobús van siempre a la par.

OMSI solo lee la lista del plugin al arrancar. Por eso, tras añadir un autobús, puede hacer falta reiniciar el juego una vez; la app te lo dice dentro del juego. Si los scripts de un autobús no se pueden leer, la app recurre a los nombres comunes que conoce de más de 1.000 archivos de script. Intermitentes, claxon y marchas usan siempre los nombres de tecla comunes de OMSI. No todos los autobuses serán perfectos: si algo no reacciona, rellena el [formulario para autobuses de OMSI 2](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml) con el nombre del autobús y los registros exportados.

¿Problemas o ideas? Abre un [issue](https://github.com/ageldev/OpenStalkBridge/issues) o escribe en [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions).

---
## Русский

Используйте **MOZA Multi-function Stalk** в **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive** и **OMSI 2** как настоящий подрулевой переключатель: поворотники выключаются сами, переключатель света всегда совпадает с игрой, есть дворники, селектор передач, круиз-контроль, ретардер и многое другое.

OpenStalk Bridge бесплатен, с открытым кодом и неофициальный. Работает в фоне из системного трея. Всё приложение переведено на русский. 🌐 **[Сайт на русском](https://ageldev.github.io/OpenStalkBridge/ru/)**

### Загрузка и установка

* Windows 10 / 11 (64-бит). Скачайте **OpenStalkBridge-Setup** на [странице релиза](https://github.com/ageldev/OpenStalkBridge/releases/latest).
* **ETS2 / ATS:** закройте игру, откройте приложение и нажмите **Установить** на панели. Запустите игру и нажмите **OK** в сообщении «Advanced SDK features».
* **MOZA Pit House:** выключите «Adaptive to ETS2/ATS» для переключателя и уберите его привязки в управлении игры.
* **P / R / N / D:** установите коробку передач в игре на **Автомат**.

### Возможности

* **Поворотники как у настоящего переключателя** – зафиксирован = горит до возврата в центр; короткое касание даёт комфортный сигнал на 3 мигания.
* **Свет всегда совпадает** – переключатель света, дальний свет и мигание фарами через прямые команды игры.
* **Селектор P / R / N / D**, **круиз-контроль** (в том числе по ограничению скорости), **дворники**, **ретардер**, **аварийка** и **маячок**. Правый переключатель и ползунок дворников можно сделать передачами, дворниками или ретардером.
* **Языки:** English, Türkçe, Deutsch, Español, Русский, 中文, 한국어.
* **Любое положение настраивается** – нажатие, касание, долгое нажатие, двойное касание и отпускание.
* **Живая панель** – показывает название машины и тип: грузовик, автобус, междугородний автобус или легковой автомобиль.

### Assetto Corsa EVO, BeamNG.drive и OMSI 2

* **AC EVO:** в **Assists** выключите *Automatic Headlights* и *Automatic Wipers*, а в **Controls** уберите переключатель со света, поворотников, дворников, аварийки и дождевого фонаря. **Клавиши OpenStalk назначает в AC EVO сам:** нажмите **Назначить клавиши** на панели, когда игра закрыта (если игра открыта, это произойдёт при её закрытии). Все клавиши на цифровом блоке (NumLock включён; если он выключен, приложение включит его само). Кольцо света = выкл. / ближний / дальний.
* **BeamNG.drive:** приложение само кладёт мод в папку `mods` BeamNG (если BeamNG уже запущен, перезапустите его один раз). Назначать клавиши не нужно. Правый переключатель = **P / R / N / D**. Подрулевой переключатель круиза управляет **круиз-контролем** BeamNG с шагом **5 км/ч**. У машин с механикой на панели номер передачи. У BeamNG своя раскладка на странице «Назначения».
* **OMSI 2 (Steam и openOMSI):** приложение само ставит свой небольшой плагин. Подрулевой переключатель круиза = переключатель дверей: кольцо = передняя дверь, вверх = **только двери, у которых пассажир нажал кнопку остановки**, вниз = книлинг, на себя = звуковой сигнал. Переключатель противотуманок: передние → передние + задние → выкл. Правый переключатель и ползунок могут быть дворниками, передачами или ретардером. Панель показывает двери, остановочный тормоз и красную надпись **ОСТАНОВКА**.

#### OMSI 2

**Переключатель круиза в OMSI 2**

| Положение | Функция | Что делает |
|---|---|---|
| ON (кольцо), 25 | Передняя дверь | Открывает / закрывает переднюю дверь. У некоторых автобусов она движется только с включённым остановочным тормозом; если это видно из скрипта автобуса, приложение сначала включает тормоз. |
| RES / + (вверх), 27 | Остановочный тормоз + запрошенные двери | Сначала включает остановочный тормоз, если он есть. Затем открывает **двери, у которых пассажир нажал кнопку остановки**. Если запросов нет, открываются все задние двери. Передняя остаётся закрытой (если она не единственная). Ещё раз: открытые двери закрываются, затем тормоз отпускается. |
| SET / – (вниз), 26 | Книлинг | Опускает / поднимает автобус. Если автобус приседает только с остановочным тормозом, приложение сначала включает его. |
| На себя, 28 | Звуковой сигнал | Звучит, пока вы держите. |

Числа – номера кнопок на панели. Любое положение можно изменить на странице «Назначение».

**Настройка**

1. Закройте OMSI и откройте OpenStalk Bridge. Приложение найдёт OMSI 2 (Steam) и openOMSI и само поставит плагин. Если игра в другой папке, нажмите **Выбрать папку игры…** на карточке панели или в Настройки → OMSI 2.
2. **Уберите переключатель MOZA из управления OMSI:** удалите в настройках контроллеров игры всё, что назначено на переключатель. Иначе каждое движение сработает дважды: от игры и от приложения. Если после этого игра сообщит, что переключателю ничего не назначено, так и должно быть.
3. **Только openOMSI:** в новых установках плагины отключены. Приложение замечает это и показывает на панели кнопку **Включить** (сначала закройте openOMSI). Вручную: лаунчер openOMSI → *Settings → General → Online → Disable plugins* **выкл.**
4. Запустите игру и сядьте в автобус. Небольшое окно в углу сообщит: *OpenStalk Bridge работает*. В монопольном полноэкранном режиме его может быть не видно; отключается в Настройки → OMSI 2.

**Что устанавливается и что это делает**

В папку `plugins` игры кладутся два небольших файла. Файлы игры и автобусов не изменяются.

| Файл | Что делает |
|---|---|
| `openstalk_omsi.dll` | Плагин, который загружает OMSI. Сам он ничего не решает: 20 раз в секунду сообщает приложению состояние переключателей, ламп и дверей автобуса и нажимает клавиши по просьбе приложения. |
| `openstalk_omsi.opl` | Обычный текстовый файл: список переключателей и клавиш, которыми может пользоваться плагин. Приложение составляет его по установленным у вас автобусам. |
| `openstalk_omsi.log` | Журнал плагина для отчётов об ошибках. **Экспорт журналов** в приложении добавляет и его. |

Плагин и приложение общаются только внутри вашего ПК (127.0.0.1). Чтобы удалить плагин, отключите OMSI 2 в настройках (или удалите приложение) и сотрите эти три файла.

**Как находится нужный переключатель в каждом автобусе**

В OMSI нет общего списка команд: каждый автобус называет свои переключатели в собственных скриптах, на любом языке. Поэтому приложение не смотрит на марку или название:

1. **Оно читает ваши автобусы.** Приложение просматривает скрипты всех установленных автобусов (только чтение) и само обновляет список плагина, в том числе когда вы добавляете автобус позже.
2. **Оно пробует клавиши вне игры.** Когда вы садитесь в автобус, приложение запускает его скрипты в фоне, в собственном небольшом движке. Там оно нажимает каждую клавишу и смотрит, что происходит: какая лампа загорается, какая дверь движется, приседает ли автобус, с какой скоростью ходит дворник.
3. **В игре оно нажимает только нужную клавишу**, а затем проверяет по состоянию автобуса, что переключатель действительно сдвинулся. Так переключатель и автобус не расходятся.

OMSI читает список плагина только при запуске. Поэтому после добавления автобуса игру, возможно, придётся один раз перезапустить; приложение скажет об этом прямо в игре. Если скрипты автобуса прочитать нельзя, используются распространённые названия, собранные из более чем 1000 файлов скриптов. Поворотники, звуковой сигнал и передачи всегда используют общие названия клавиш OMSI. Не каждый автобус будет работать идеально: если что-то не реагирует, заполните [форму для автобусов OMSI 2](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml): название автобуса и экспортированные журналы.

Проблемы или идеи? Откройте [issue](https://github.com/ageldev/OpenStalkBridge/issues) или напишите в [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions).

---
## 中文

让 **MOZA 多功能拨杆** 在 **欧洲卡车模拟 2**、**美国卡车模拟**、**Assetto Corsa EVO**、**BeamNG.drive** 和 **OMSI 2** 中像真车一样使用：会自动回位的转向灯、与游戏同步的灯光开关、雨刮、挡位选择、定速巡航、缓速器等等。

OpenStalk Bridge 免费、开源且非官方。它在系统托盘中静默运行，在你启动游戏之前就已准备就绪。

与其他方案的对比请见上方 **How it compares** 表格。

### 下载与要求

* 在 [Releases](../../releases) 页面下载 **OpenStalkBridge-Setup.exe**。
* Windows 10 或 11（64 位）。界面使用 Microsoft Edge WebView2，Windows 11 已自带。
* 通过 USB 连接的 MOZA 多功能拨杆。
* 至少其中一款：欧洲卡车模拟 2、美国卡车模拟（Steam 版或独立版）、Assetto Corsa EVO、BeamNG.drive、OMSI 2（Steam 版或 openOMSI）。
* 可选：[HidHide](https://github.com/nefarius/HidHide)，见下文。

安装程序没有数字签名。Windows SmartScreen 可能显示"Windows 已保护你的电脑"：请点击 **更多信息 → 仍要运行**。

### 功能

* **开箱即用** – 拨杆的 28 个按键全部有合理的默认功能。
* **完全可自定义** – 在"按键映射"页拨动任意拨杆位置，对应行会亮起；一键选择新功能。
* **每个位置可设多个功能** – 按下、短按、长按、双击或松开（例如：按下 = 喇叭，长按 = 气喇叭）。
* **像真拨杆一样的转向灯** – 拨杆锁定时转向灯一直亮，直到拨回中间位置；轻拨一下则 **三闪舒适转向灯**，适合变道。由于 MOZA 拨杆只会短暂触发转向按键，程序通过中间位置来区分轻拨与锁定。
* **灯光开关、远光灯与闪灯** – 闪灯可选按住常亮或按住 **爆闪**。可选 **欧式布局**（拉 = 闪灯，推 = 远光灯）。
* **P / R / N / D 挡位** – 每个锁定位置对应一个挡位，并像真实挡杆一样保持，变速箱不会自己跳回 N。P 挂空挡并拉起驻车制动，离开 P 时自动松开。最下方的弹簧位置用于开 / 关驻车制动。
* **一步到位** – 灯光、挡位、雨刮和缓速器使用游戏的直接控制项（例如 *近光灯*、*雨刮 2 挡*、*缓速器 3 级*），不再逐个循环切换，拨杆与游戏不会错位。
* **定速巡航** – ON、OFF、SET/– 和 RES/+ 与真车一样工作。**按限速巡航** 跟随导航限速，可设偏移。
* **右拨杆和滑动开关由你决定** – 右拨杆的四个挡位和雨刮滑动开关都可以分别作为 **挡位选择**、**雨刮** 或 **缓速器手柄**（设置 → 常规）。默认：拨杆 = 挡位，滑动开关 = 雨刮。
* **雨刮** MIST / OFF / INT / LO / HI、**危险警示灯**，以及后环上的 **警示灯（爆闪灯）**。
* **实时仪表板** – 速度、巡航、限速、灯光、挡位和缓速器一目了然；显示车辆名称，并识别卡车、公交车、大巴（如 Scania Touring、Volvo 9700）或轿车（ATS 中的 Ford 和 Dodge 车型）。
* **安全第一** – 拔下拨杆、关闭游戏或程序停止时，所有按住的输入都会被释放。
* **引导式安装** – 仪表板上的大卡片一键安装游戏插件，并在游戏中的插件过旧时提醒你。
* **检查游戏设置** – 游戏不认识某个控制名称，或变速箱设为 H 档时（P / R / N / D 需要 *自动*），会以红色提示。
* **托盘程序** – 可随 Windows 启动，关闭按钮会最小化到托盘。
* **更新提醒** – 有新版本时提示并提供下载链接。未经你点击不会安装任何内容，也可以关闭此功能。
* **语言** – English、Türkçe、Deutsch、Español、Русский、中文、한국어。深色与浅色主题。

### 它做什么，不做什么

OpenStalk Bridge 通过 Windows 读取拨杆按键，并按每款游戏允许的方式传给游戏：ETS2 / ATS 和 OMSI 2 使用游戏的 **官方插件接口**（ETS2 / ATS 会看到一个名为 *OpenStalk Bridge* 的虚拟控制器），BeamNG.drive 使用一个小 **模组**，没有插件输入接口的 Assetto Corsa EVO 则使用 **键盘按键**。

它不注入游戏内存，也不收集数据。只有在设置游戏时才会改动游戏文件：复制插件或模组文件，以及在 AC EVO 中点击“设置按键”时把缺少的按键写入控制文件（会保留备份）。唯一的联网行为是可关闭的更新检查。

### MOZA Pit House 与 HidHide

* 在 **MOZA Pit House** 中为拨杆 **关闭** "Adaptive to ETS2/ATS"。否则游戏会收到两次按键。
* 如果游戏仍直接响应拨杆（例如因为旧的按键绑定），请在游戏控制设置中删除拨杆的绑定，或用 **HidHide** 对游戏隐藏拨杆，并把 `OpenStalkBridge.exe` 加入 HidHide 的应用程序列表。

### 安装

1. 关闭游戏。
2. 运行 **OpenStalkBridge-Setup.exe**，选择语言并接受许可协议。
3. 可选：勾选 **开机时启动** 和 **创建桌面快捷方式**。
4. 打开 OpenStalk Bridge。**主页** 会列出找到的游戏：点击 **安装**（ETS2、ATS、BeamNG.drive、OMSI 2）或 **设置按键**（AC EVO）。找不到的游戏请用 **选择游戏文件夹…**。
5. ETS2 / ATS：启动游戏，确认关于 **SDK 插件 / 高级功能** 的提示。
6. 在游戏选项中把 **巡航步进设为 5**（按限速巡航需要），并使用 **自动变速箱**（P / R / N / D 需要）。
7. OpenStalk Bridge 顶部栏应显示 **拨杆：已连接** 和 **游戏：已连接**。

**更新：** 关闭游戏，在旧版本上运行新的安装程序，然后在主页卡片上点击 **更新**（游戏关闭时，BeamNG 和 OMSI 2 会自动更新）。

### 默认按键

**左拨杆**
| 拨杆位置 | 功能 |
|---|---|
| 末端灯光开关：OFF / 示廓灯 / 近光 | 关灯 / 示廓灯 / 近光灯 |
| 向前推 | 远光灯开 / 关 |
| 拉 | 闪灯（或爆闪，见设置） |
| 向下 / 向上 | 左 / 右转向灯（轻点 = 三闪舒适转向灯） |
| 中间开关（雾灯） | 开关打开时爆闪 |

**右拨杆**
| 拨杆位置 | 功能 |
|---|---|
| 拨杆位置从上到下：P / R / N / D | 挡位选择（P = 空挡 + 驻车制动） |
| 最下方（弹簧）位置 | 驻车制动开 / 关 |
| 洗涤按钮 | 喇叭 |
| 雨刮滑块 MIST / OFF / INT / LO / HI | 前雨刮 |
| REAR 环 OFF / ON | 警示灯关 / 开 |
| 后洗涤滑块 | 危险警示灯 |

**巡航拨杆**
| 拨杆位置 | 功能 |
|---|---|
| ON | 开启定速巡航 |
| 拉 | 关闭定速巡航 |
| SET / – | 关闭时：设定当前速度 · 开启时：减速（按住连续） |
| RES / + | 关闭时：恢复上次速度 · 开启时：加速（按住连续） |

按限速巡航可在仪表板中开关，也可映射到任意按键。

### Assetto Corsa EVO

![OpenStalk Bridge in Assetto Corsa EVO: car layout with signals, lights, rain light and wipers](docs/media/acevo.gif)

直接在 AC EVO 中绑定时，拨杆很快就会与车辆状态脱节：拨杆回中后转向灯仍亮，灯光和雨刷随意跳变。OpenStalk Bridge 从 AC EVO 的共享内存读取车辆状态，并像在 ETS2/ATS 中一样让它与拨杆保持一致。驾驶 AC EVO 时，应用会自动切换为轿车界面。

* 拨杆回中时转向灯自动熄灭；轻拨一下 = 闪三次的舒适转向灯
* 灯光旋钮的三个位置对应游戏的三个灯光档位：**关 / 近光 / 远光**。每个位置一个按键，因此灯光不会与拨杆脱节。超车灯在拉住时切换到远光（远光开启时切换到近光），松开后恢复原档位
* 右拨杆即雨刷拨杆，与真车一致（静止 = 关，向上依次为慢 / 中 / 快；向后拉住时持续刮刷）。想用 ETS2/ATS 那样的雨刷滑动开关？设置 → Assetto Corsa EVO → 雨刷
* 每拨一下雾灯开关即开 / 关车辆的雾灯或雨灯。主页只显示车辆真正具备的灯：后雾灯（黄色）、前雾灯（绿色，如 Abarth 695）或赛车的红色 **RAIN** 雨灯
* 显示当前车辆名称（过长的名称使用官方简称）；双闪
* 仅当 AC EVO 为前台窗口时才发送按键。若 AC EVO 以管理员身份运行，Windows 会阻止按键：应用会提示你，并可一键以管理员身份重新启动

**一次性设置：** 在 AC EVO 的 **Assists** 中关闭 *Automatic Headlights* 和 *Automatic Wipers*，并在 **Controls** 中移除灯光、转向灯、雨刷、双闪和雨灯上的拨杆绑定。**OpenStalk 会自动在 AC EVO 中绑定按键：** 在游戏关闭时点击主页上的 **设置按键**（若游戏正在运行，关闭游戏后会立即完成），并会保留游戏文件的备份。所有按键都在数字小键盘上（打开 NumLock）：Num 7 / Num 9 转向灯，Num 8 双闪，Num 5 Flashing Lights，Num 2 Rain Lights，Num 1 / Num 3 / Num 6 Light Stage 1 / 2 / 3，Num 0 / Num 4 / Num . / Num / Wipers Stage 1 / 2 / 4 / 5。

### BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

BeamNG.drive 使用一个小模组；应用在其中不模拟按键，而是由模组直接设置转向灯、双闪、灯光、雾灯、喇叭和挡位。拨杆回中时转向灯熄灭，灯光旋钮切换 **关 / 近光 / 远光**，右拨杆是 **P / R / N / D** 挡杆（BeamNG 有真正的 **P** 挡），雾灯开关可开关雾灯。定速巡航拨杆控制 BeamNG 自带的**定速巡航**：ON / OFF 保持当前车速，SET/– 和 RES/+ 每次 **5 km/h**，OFF 取消，RES 恢复上次车速。新生成或重置的车辆会挂入拨杆所在挡位；手动挡车辆在面板上显示挡位数字，拨杆不改动挡位。远光开着时拨杆闪光会短暂切到近光。

**设置：** 无需复制任何文件。OpenStalk Bridge 会自动把模组放入 BeamNG 的 `mods` 文件夹，并在 BeamNG 首次运行时在主页显示简短设置（如果 BeamNG 已在运行，请重启一次）。无需在 BeamNG 中绑定按键；如果之前在其中绑定过拨杆，请删除这些绑定。BeamNG 在“按键映射”页面有**独立的拨杆映射**，每个位置都可分配任意功能。

### OMSI 2

![OpenStalk Bridge 在 OMSI 2 中：按请求开门、停站制动、侧倾和红色停车请求灯](docs/media/omsi.gif)

OMSI 2 使用一个小插件（`openstalk_omsi.dll` + `.opl`）。拨杆通过 OMSI 的触发器系统操作你所驾驶巴士自己的开关，并读回巴士状态。支持 **OMSI 2（Steam）** 和 **openOMSI**，推荐使用 openOMSI。

* 拨杆回中时转向灯熄灭，巴士自行回位时也保持同步；轻拨一下闪烁 3 次
* 灯光旋钮 关 / 示廓灯 / 近光，远光和闪光与巴士的灯光开关一致
* **巡航拨杆 = 车门拨杆：** 旋钮开 / 关 **前门**，向上拉上停站制动并打开 **有乘客按了停车按钮的车门**（无人请求时打开所有后门；再推一次关闭），向下 = **侧倾（kneeling）**，向后拉 = 喇叭
* **雾灯开关：** 第一次前雾灯（如有），第二次前 + 后雾灯，第三次全部关闭
* **右拨杆和滑动开关：** 各自可作为 **雨刮**（向上推加速，拉 = 喷水）、**挡位**（D / N / R）或 **缓速器** 手柄。默认：右拨杆 = 雨刮，滑动开关 = 挡位。巴士没有缓速器时显示 *无缓速器*
* **巴士面板：** 前 / 后门、停站制动、侧倾、雾灯、挡位（手动变速箱也支持），以及像真实公交车那样的红色 **有人下车** 提示

**OMSI 2 中的巡航拨杆**

| 拨杆位置 | 功能 | 作用 |
|---|---|---|
| ON（旋钮），25 | 前门 | 打开 / 关闭前门。有些巴士只有拉上停站制动时前门才会动；如果巴士脚本表明如此，应用会先拉上制动。 |
| RES / +（向上），27 | 停站制动 + 请求的车门 | 如果巴士有停站制动，先拉上。然后打开**有乘客按了停车按钮的车门**。无人请求时打开所有后门。前门保持关闭（除非它是唯一的车门）。再推一次：打开的车门关闭，随后松开停站制动。 |
| SET / –（向下），26 | 侧倾（kneeling） | 降低 / 升高车身。如果巴士只有拉上停站制动时才能侧倾，应用会先拉上。 |
| 向后拉，28 | 喇叭 | 拉住时一直鸣响。 |

数字是仪表板上的按钮编号。每个位置都可以在 **按键映射** 页面更改。

**设置**

1. 关闭 OMSI，打开 OpenStalk Bridge。它会找到 OMSI 2（Steam）和 openOMSI 并自动安装插件。如果游戏在其他位置，请在主页卡片或 设置 → OMSI 2 中点击 **选择游戏文件夹…**。
2. **从 OMSI 自己的控制设置中移除 MOZA 拨杆：** 在游戏的控制器设置里清除分配给拨杆的所有功能。否则每个动作都会算两次，一次来自游戏，一次来自应用。之后如果游戏提示拨杆没有分配任何功能，这是正确的，保持这样即可。
3. **仅 openOMSI：** 新安装默认禁用插件。应用会发现并在主页显示 **开启** 按钮（请先关闭 openOMSI）。手动设置：openOMSI 启动器 → *Settings → General → Online → Disable plugins* **关闭**。
4. 启动游戏并上车。屏幕角落的小提示框会显示 *OpenStalk Bridge 已启用*。独占全屏下可能看不到；可在 设置 → OMSI 2 中关闭。

**会安装什么，有什么作用**

游戏的 `plugins` 文件夹中会放入两个小文件。不会修改任何游戏文件或巴士文件。

| 文件 | 作用 |
|---|---|
| `openstalk_omsi.dll` | OMSI 加载的插件。它自己不做任何决定：每秒 20 次向应用报告巴士开关、车灯和车门的状态，并按下应用要求的按键。 |
| `openstalk_omsi.opl` | 普通文本文件：插件可以使用的开关和按键列表。应用根据你安装的巴士写入。 |
| `openstalk_omsi.log` | 插件的日志，用于错误报告。应用中的 **导出日志** 会包含它。 |

插件和应用只在你的电脑内部通信（127.0.0.1）。要移除插件，请在设置中关闭 OMSI 2（或卸载应用），然后删除这三个文件。

**它如何在每辆巴士上找到正确的开关**

OMSI 没有统一的控制列表：每辆巴士都在自己的脚本里用任意语言给开关命名。因此应用不看品牌，也不看名称：

1. **读取你的巴士。** 应用会读取所有已安装巴士的脚本文件（只读），并自动更新插件的列表，之后添加巴士时也一样。
2. **在游戏之外试按键。** 你上车后，应用在后台用自己的小型脚本引擎运行这辆巴士的脚本，在那里逐个按键并观察结果：哪盏灯亮、哪扇门动、车身是否侧倾、雨刮以多快的速度摆动。
3. **在游戏中只按正确的键**，然后根据巴士状态确认开关真的动了。这样拨杆和巴士始终一致。

OMSI 只在启动时读取插件列表。因此添加新巴士后，可能需要重启一次游戏；需要时应用会在游戏中提示你。如果某辆巴士的脚本无法读取，应用会改用从 1000 多个脚本文件中整理出的常见名称。转向灯、喇叭和挡位始终使用 OMSI 的通用按键名。并非每辆巴士都完美：如果有功能没有反应，请填写 [OMSI 2 巴士表单](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml)，附上巴士名称和导出的日志。

### 故障排除

* **"游戏：未连接"** – 在游戏关闭时重新安装插件（设置 → 游戏插件），游戏启动时确认 SDK 提示。
* **"拨杆：等待中"** – 拨动一次拨杆。如果使用 HidHide，请把 `OpenStalkBridge.exe` 加入其应用程序列表。
* **某个功能没有反应** – 红色提示会显示缺少的游戏控制名称；也请查看 **日志** 页面。
* **重复输入** – 在 Pit House 中关闭 "Adaptive to ETS2/ATS"，并删除游戏中拨杆的绑定。

### 卸载

Windows 设置 → 应用 → **OpenStalk Bridge** → 卸载。如需同时删除游戏插件，请删除 `<游戏文件夹>\bin\win_x64\plugins` 中的 `openstalk_plugin.dll` 和 `openstalk_inputs.txt`。

### 支持

请提交 [issue](../../issues)，并附上日志文件（**日志 → 打开日志文件夹**，`openstalk.log`）、游戏及版本，以及你按下的位置。

OpenStalk Bridge 是独立的社区项目，并非由 MOZA Racing、SCS Software、Kunos Simulazioni、BeamNG 或 MR Software 制作、认可或支持。所有产品名称和商标均归其所有者所有。采用 [GNU GPL v3.0](LICENSE) 许可证：您可以自由使用、修改和分享，但修改后的版本必须以相同许可证继续开源。

**官方版本仅在本仓库的 [Releases](../../releases) 页面发布。** 如果您在其他地方看到 OpenStalk Bridge，它可能已被修改。

---

## 한국어

**MOZA Multi-function Stalk**를 **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO**, **BeamNG.drive**, **OMSI 2**에서 실제 차량처럼 사용하세요. 스스로 꺼지는 방향지시등, 게임과 항상 일치하는 라이트 스위치, 와이퍼, 기어 셀렉터, 크루즈 컨트롤, 리타더, 버스 문 등을 지원합니다.

OpenStalk Bridge는 무료 오픈 소스이며 MOZA의 공식 앱이 아닙니다. 시스템 트레이에서 조용히 실행됩니다. 앱 전체가 한국어로 번역되어 있습니다.

### 다운로드 및 설치

* Windows 10 / 11 (64비트). [릴리스 페이지](https://github.com/ageldev/OpenStalkBridge/releases/latest)에서 **OpenStalkBridge-Setup**을 다운로드하세요.
* **대시보드**에 찾은 게임이 표시됩니다. **설치**(ETS2, ATS, BeamNG.drive, OMSI 2) 또는 **키 설정**(AC EVO)을 누르세요.
* **ETS2 / ATS:** 게임을 시작하고 "Advanced SDK features" 메시지에서 **OK**를 누르세요.
* **MOZA Pit House:** 스톡의 "Adaptive to ETS2/ATS"를 끄고, 게임 컨트롤에서 스톡 바인딩을 제거하세요.
* **P / R / N / D:** 게임의 변속기를 **자동**으로 설정하세요.

### 기능

* **실제 스톡 같은 방향지시등** – 고정하면 가운데로 돌아올 때까지 켜져 있고, 짧게 톡 치면 3회 깜빡이는 컴포트 신호.
* **라이트가 항상 일치** – 라이트 스위치, 상향등, 패싱을 게임의 직접 컨트롤로 처리.
* **P / R / N / D 셀렉터**, **크루즈 컨트롤**(제한 속도 연동 포함), **와이퍼**, **리타더**, **비상등**, **경광등**. 오른쪽 스톡과 슬라이드 스위치를 각각 기어, 와이퍼 또는 리타더로 지정 가능.
* **모든 위치를 다시 지정 가능** – 누름, 톡, 길게 누름, 두 번 톡, 놓음.
* **실시간 대시보드** – 차량 이름과 종류(트럭, 버스, 장거리 버스, 승용차)를 표시.
* **언어:** English, Türkçe, Deutsch, Español, Русский, 中文, 한국어.

### Assetto Corsa EVO, BeamNG.drive, OMSI 2

* **AC EVO:** **Assists**에서 *Automatic Headlights*와 *Automatic Wipers*를 끄고, **Controls**에서 라이트, 방향지시등, 와이퍼, 비상등, 레인 라이트의 스톡 바인딩을 제거하세요. 게임이 닫혀 있을 때 대시보드에서 **키 설정**을 누르면 앱이 키를 직접 지정합니다(모두 숫자 키패드, NumLock 켜기, 꺼져 있으면 앱이 자동으로 켬).
* **BeamNG.drive:** 앱이 BeamNG의 `mods` 폴더에 모드를 직접 넣습니다(BeamNG가 이미 실행 중이었다면 한 번 재시작). 오른쪽 스톡 = **P / R / N / D**, 크루즈 스톡 = BeamNG 크루즈 컨트롤(**5 km/h** 단위).
* **OMSI 2 (Steam 및 openOMSI):** 앱이 작은 플러그인을 직접 설치합니다. 크루즈 스톡은 문 스톡이 됩니다. 링 = 앞문, 위로 = **승객이 하차 버튼을 누른 문만** 열기, 아래로 = 닐링, 당기기 = 경적. 안개등 스위치: 전방 → 전방 + 후방 → 끄기. 대시보드에 문, 정류장 브레이크, 빨간 **정차합니다** 표시가 나옵니다.

#### OMSI 2

**OMSI 2의 크루즈 스톡**

| 스톡 위치 | 기능 | 동작 |
|---|---|---|
| ON(링), 25 | 앞문 | 앞문을 열고 닫습니다. 일부 버스는 정류장 브레이크가 걸려 있을 때만 앞문이 움직입니다. 버스 스크립트에서 확인되면 앱이 먼저 브레이크를 겁니다. |
| RES / +(위로), 27 | 정류장 브레이크 + 요청된 문 | 버스에 정류장 브레이크가 있으면 먼저 겁니다. 그다음 **승객이 하차 버튼을 누른 문**을 엽니다. 요청이 없으면 뒷문을 모두 엽니다. 앞문은 닫힌 채로 둡니다(문이 앞문뿐인 버스는 제외). 다시 밀면 열린 문이 닫히고 정류장 브레이크가 풀립니다. |
| SET / –(아래로), 26 | 닐링 | 차체를 낮추고 올립니다. 정류장 브레이크가 걸려 있어야 닐링되는 버스라면 앱이 먼저 겁니다. |
| 당기기, 28 | 경적 | 당기고 있는 동안 울립니다. |

숫자는 대시보드의 버튼 번호입니다. 모든 위치는 **매핑** 페이지에서 바꿀 수 있습니다.

**설정**

1. OMSI를 닫고 OpenStalk Bridge를 여세요. OMSI 2(Steam)와 openOMSI를 찾아 플러그인을 직접 설치합니다. 게임이 다른 위치에 있으면 대시보드 카드나 설정 → OMSI 2에서 **게임 폴더 선택…**을 누르세요.
2. **OMSI 자체 컨트롤에서 MOZA 스톡을 제거하세요:** 게임의 컨트롤러 설정에서 스톡에 지정된 것을 모두 지우세요. 그러지 않으면 모든 동작이 게임과 앱에서 한 번씩, 두 번 처리됩니다. 이후 게임이 스톡에 지정된 것이 없다고 알려도 정상이니 그대로 두세요.
3. **openOMSI만 해당:** 새로 설치하면 플러그인이 꺼져 있습니다. 앱이 이를 알아채고 대시보드에 **켜기** 버튼을 표시합니다(먼저 openOMSI를 닫으세요). 직접 하려면: openOMSI 런처 → *Settings → General → Online → Disable plugins* **끄기**.
4. 게임을 시작하고 버스에 타세요. 모서리의 작은 상자에 *OpenStalk Bridge 작동 중*이 표시됩니다. 전체 화면 독점 모드에서는 보이지 않을 수 있으며, 설정 → OMSI 2에서 끌 수 있습니다.

**무엇이 설치되고 무엇을 하나요**

게임의 `plugins` 폴더에 작은 파일 두 개가 들어갑니다. 게임 파일이나 버스 파일은 바뀌지 않습니다.

| 파일 | 하는 일 |
|---|---|
| `openstalk_omsi.dll` | OMSI가 불러오는 플러그인입니다. 스스로 결정하는 것은 없습니다. 버스의 스위치, 램프, 문 상태를 초당 20번 앱에 알리고, 앱이 요청한 키를 누릅니다. |
| `openstalk_omsi.opl` | 일반 텍스트 파일로, 플러그인이 사용할 수 있는 스위치와 키의 목록입니다. 앱이 설치된 버스를 바탕으로 작성합니다. |
| `openstalk_omsi.log` | 버그 신고용 플러그인 로그입니다. 앱의 **로그 내보내기**에 포함됩니다. |

플러그인과 앱은 PC 안에서만 통신합니다(127.0.0.1). 제거하려면 설정에서 OMSI 2를 끄거나 앱을 제거한 뒤 이 세 파일을 삭제하세요.

**버스마다 맞는 스위치를 찾는 방법**

OMSI에는 공통 컨트롤 목록이 없습니다. 버스마다 자체 스크립트에서 원하는 언어로 스위치 이름을 정합니다. 그래서 앱은 제조사나 이름을 기준으로 삼지 않습니다:

1. **설치된 버스를 읽습니다.** 앱이 설치된 모든 버스의 스크립트 파일을 읽고(읽기 전용) 플러그인 목록을 스스로 최신으로 유지합니다. 나중에 버스를 추가해도 마찬가지입니다.
2. **게임 밖에서 키를 시험합니다.** 버스에 타면 앱이 자체 소형 스크립트 엔진으로 그 버스의 스크립트를 백그라운드에서 실행합니다. 거기서 키를 하나씩 누르고 어떤 램프가 켜지는지, 어떤 문이 움직이는지, 닐링이 되는지, 와이퍼가 얼마나 빨리 움직이는지 봅니다.
3. **게임에서는 맞는 키만 누르고**, 스위치가 정말 움직였는지 버스 상태로 확인합니다. 그래서 스톡과 버스가 항상 일치합니다.

OMSI는 시작할 때만 플러그인 목록을 읽습니다. 그래서 새 버스를 추가한 뒤에는 게임을 한 번 다시 시작해야 할 수 있으며, 필요하면 앱이 게임 안에서 알려 줍니다. 버스 스크립트를 읽을 수 없으면 스크립트 파일 1,000개 이상에서 모은 흔한 이름을 사용합니다. 방향지시등, 경적, 기어는 항상 OMSI의 공통 키 이름을 사용합니다. 모든 버스가 완벽하지는 않을 수 있습니다. 반응하지 않는 것이 있으면 [OMSI 2 버스 양식](https://github.com/ageldev/OpenStalkBridge/issues/new?template=omsi_bus.yml)에 버스 이름과 내보낸 로그를 첨부해 주세요.

문제나 아이디어가 있나요? [issue](https://github.com/ageldev/OpenStalkBridge/issues)를 열거나 [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions)에 글을 남겨 주세요.

---

## For developers

The project has these parts: `app/` (C# .NET 8, WinForms + WebView2 interface in `app/ui/index.html`), `plugin/` (C++ SCS SDK plugin for ETS2 / ATS, talks to the app over a named pipe), `plugin_omsi/` (32-bit C++ plugin for OMSI 2 / openOMSI, talks to the app over UDP on localhost) and `beamng/` (the BeamNG.drive mod, Lua). `installer/` holds the Inno Setup script.

Build on Windows with Visual Studio 2022 (C++ workload), CMake, .NET 8 SDK and Inno Setup 6: put the SCS SDK headers in `plugin/sdk/include` and run `build.ps1`. GitHub Actions builds the same on every push (set the `SCS_SDK_URL` repository variable instead of committing the SDK).
