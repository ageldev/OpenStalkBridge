# OpenStalk Bridge

Use the **MOZA Multi-function Stalk** in **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO** and **BeamNG.drive** like the real thing: turn signals that cancel themselves, a light switch that matches the game, wipers, gear selector, cruise control, retarder and more.

OpenStalk Bridge is free, open source and unofficial. It runs quietly in the system tray and is ready before you start the game.

**English** · [Türkçe](#türkçe) · [Deutsch](#deutsch) · [Español](#español) · [Русский](#русский) · [中文](#中文)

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
| Ready-made layout for all stalk positions | ✅ | ✅ | ❌ |
| **Change any position to any function** | ✅ | ❌ fixed layout | ⚠️ in-game only, no logic |
| **Several functions per position** (tap, long press, double tap, release) | ✅ | ❌ | ❌ |
| **3-blink comfort turn signal** | ✅ | ❌ | ❌ |
| **EU light stalk layout** (pull = flash) | ✅ | ❌ | ⚠️ |
| Gear selector P / R / N / D with parking brake | ✅ | ✅ | ❌ |
| Cruise ON / OFF / SET– / RES+ | ✅ | ✅ | ⚠️ |
| Speed-limit cruise | ✅ with offset | ✅ | ❌ |
| **Retarder** (functions or whole right stalk as retarder lever) | ✅ | ❌ | ⚠️ |
| Any game control or keyboard key on a spare position | ✅ | ❌ | ⚠️ |
| Interface languages | **EN · TR · DE · ES · RU · 中文** | – | – |

¹ Based on its public README (checked September 2026). "–" = not stated there. If something has changed, please open an issue and we will correct the table.
² Binding the stalk's buttons directly in the game's controls. Latched positions (light switch, wiper slider, shift lever) act as single key presses, so the stalk and the vehicle easily get out of step. ⚠️ = partly possible.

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
* **Fully customizable** – press any stalk position and its row lights up on the Mapping page; pick a new function in one click.
* **Several functions per position** – Press, Tap, Long press, Double tap or Release (e.g. press = horn, long press = air horn).
* **Turn signals that behave like a real stalk** – a latched stalk keeps the signal on until you bring it back to the centre; a short tap gives the **3-blink comfort signal** for lane changes. The app tells a tap from a latch by watching the centre position, because the MOZA stalk only pulses its signal buttons.
* **Light switch, high beam and headlight flash** – flash while held, or **strobe** while held. Optional **EU layout** (pull = flash, push = high beam).
* **Gear selector P / R / N / D** – each latched lever position is a gear, held like a real selector, so the gearbox cannot jump back to N. P selects neutral and applies the parking brake; leaving P releases it. The spring position at the bottom toggles the parking brake.
* **Exact positions in one step** – lights, gear, wipers and retarder use the game's direct controls (e.g. *low beam*, *wipers position 2*, *retarder stage 3*) instead of cycling through modes, so nothing gets out of step.
* **Cruise control** – ON, OFF, SET/– and RES/+ work like on a real truck. **Speed-limit cruise** follows the navigation speed limit, with an optional offset.
* **Retarder** – single functions, or turn the right stalk into a retarder lever with one switch.
* **Wipers** MIST / OFF / INT / LO / HI, **hazard lights** and **beacon** on the rear ring.
* **Live dashboard** – speed, cruise, speed limit, lamps, gear and retarder at a glance. Shows the vehicle's name and whether it is a truck, a city bus, a coach (e.g. Scania Touring, Volvo 9700) or a car (the Ford and Dodge cars in ATS).
* **Safety first** – every held input is released if the stalk is unplugged, the game closes or the app stops.
* **Guided setup** – a large card on the Dashboard installs the game plugin in one click and tells you when the plugin in the game is outdated.
* **Checks your game settings** – warns in red if the game does not know a control name, or if the transmission is set to H-shifter (P / R / N / D needs *Automatic*).
* **Tray app** – starts with Windows if you want, close button hides to the tray.
* **Update notifications** – tells you when a new version is out, with a direct download link. Nothing is installed without your click, and you can turn it off.
* **Languages** – English, Türkçe, Deutsch, Español, Русский, 中文. Dark and light theme.

## What it does – and what it doesn't

OpenStalk Bridge reads the stalk's buttons through Windows and hands them to the game through the game's **official plugin interface**, the same way other telemetry and input tools do. The game sees a virtual controller called *OpenStalk Bridge*.

It does **not** change game files, inject into the game's memory, simulate key presses (unless you choose a keyboard key yourself), collect data or use the internet.

## MOZA Pit House and HidHide

* In **MOZA Pit House**, turn **off** "Adaptive to ETS2/ATS" for the stalk. Otherwise the game receives every press twice.
* If the game still reacts to the stalk directly (for example because of old bindings), either remove the stalk's bindings in the game's controls, or hide the stalk from the game with **HidHide** and add `OpenStalkBridge.exe` to HidHide's application list.

## Installation

1. Close ETS2 / ATS.
2. Run **OpenStalkBridge-Setup.exe**, choose your language and accept the license.
3. Optional: check **Start with Windows** and **Desktop shortcut**.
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
| Down / up | Left / right turn signal (short tap = 3-blink comfort signal) |
| Switch in the middle (fog lights) | Strobe while switched on |

### Right stalk
| Stalk position | Function |
|---|---|
| Lever positions from top: P / R / N / D | Gear selector (P = neutral + parking brake) |
| Lowest position (spring) | Parking brake on / off |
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

## Assetto Corsa EVO

![OpenStalk Bridge in Assetto Corsa EVO: car layout with signals, lights, rain light and wipers](docs/media/acevo.gif)

Bound directly in AC EVO, the stalk falls out of step with the car at once: a signal stays on after the stalk is back in the middle, the lights and wipers jump. OpenStalk Bridge reads the car's state from AC EVO's shared memory and keeps it in step with the stalk, just like in ETS2/ATS. The app switches to a car layout by itself when you drive AC EVO.

* Turn signals cancel when the stalk returns to the middle; a short tap gives the 3-blink comfort signal
* The light ring's three positions are the game's three light stages: **off / low beam / high beam**. One key per position, so the lights cannot get out of step. The headlight flash goes to high beam while pulled (to low beam if the high beam is on) and back to where it was
* Right stalk = wiper stalk, like in a real car (rest = off, then slow / medium / fast; pulling it wipes while held). Prefer the wiper slide switch, as in ETS2/ATS? Settings → Assetto Corsa EVO → Wipers
* The fog switch turns the car's fog / rain light on and off with each flick. The dashboard only shows the lamps the car really has: rear fog (amber), front fog (green, e.g. Abarth 695) or the red **RAIN** light of race cars
* Shows the car you drive, long names in a short official form, plus hazard lights
* Keys are only sent while AC EVO is the window in front. If AC EVO runs as administrator, Windows blocks them: the app tells you and restarts itself as administrator with one click

**One-time setup:** in AC EVO **Assists** turn off *Automatic Headlights* and *Automatic Wipers*, and in **Controls** remove the stalk from the light, signal, wiper, hazard and rain light controls. **OpenStalk binds its keys in AC EVO by itself:** click **Set up keys** on the Dashboard while the game is closed (if it is open, the keys are set as soon as you close it). A backup of the game's file is kept. The keys, all on the number pad (NumLock on):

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

## Troubleshooting

* **"Game: not connected"** – install the plugin again (Settings → Game plugin) with the game closed, then confirm the SDK message when the game starts.
* **"Stalk: waiting"** – move the stalk once. If you use HidHide, add `OpenStalkBridge.exe` to its application list.
* **A function does nothing** – a red message names the game control that is missing; also check the **Log** page.
* **Double inputs** – turn off "Adaptive to ETS2/ATS" in Pit House and remove the stalk's bindings in the game.

## Uninstall

Windows Settings → Apps → **OpenStalk Bridge** → Uninstall. To remove the game plugin as well, delete `openstalk_plugin.dll` and `openstalk_inputs.txt` from `<game folder>\bin\win_x64\plugins`.

## Support

Open an [issue](../../issues) and attach the log file (**Log → Open log folder**, `openstalk.log`), your game and version, and what you pressed.

OpenStalk Bridge is an independent community project. It is not made, endorsed or supported by MOZA Racing or SCS Software. All product names and trademarks belong to their owners. Licensed under the [GNU GPL v3.0](LICENSE): you may use, change and share it freely, but changed versions must stay open source under the same license.

**Official releases are published only on this repository's [Releases](../../releases) page.** If you find OpenStalk Bridge somewhere else, it may be modified.

---

## Türkçe

**MOZA Multi-function Stalk**'u **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO** ve **BeamNG.drive**'da gerçek bir araçtaki gibi kullanmanı sağlar. Sinyaller kendiliğinden söner, far anahtarı oyunla hep aynı konumda kalır. Silecek, vites kolu, hız sabitleyici, retarder ve daha fazlası hazır gelir.

OpenStalk Bridge ücretsiz ve açık kaynaklıdır, resmi bir MOZA uygulaması değildir. Arka planda, saatin yanındaki simgede sessizce çalışır. Oyunu açtığında zaten hazır olur.

Diğer seçeneklerle farkını görmek için yukarıdaki **How it compares** tablosuna göz at. Animasyonlu tanıtım için: **[makale (İngilizce)](docs/ARTICLE.md)**.

### İndirme ve gereksinimler

* **OpenStalkBridge-Setup.exe**'yi [Releases](../../releases) sayfasından indir.
* Windows 10 ya da 11 (64 bit). Arayüz için Microsoft Edge WebView2 gerekir. Windows 11'de zaten yüklü gelir.
* USB'ye takılı bir MOZA Multi-function Stalk.
* Euro Truck Simulator 2 ve/veya American Truck Simulator (Steam ya da Steam dışı sürüm, fark etmez).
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
* **Retarder.** Tek tek tuşlara atayabilir ya da tek bir ayarla sağ kolu komple retarder koluna çevirebilirsin.
* **Silecekler** (MIST / OFF / INT / LO / HI), **dörtlüler** ve arka halkada **tepe lambası**.
* **Canlı panel.** Hız, hız sabitleyici, hız sınırı, lambalar, vites ve retarder tek ekranda. Aracın adını gösterir; tır mı, şehir otobüsü mü, şehirlerarası otobüs mü (ör. Scania Touring, Volvo 9700) yoksa araba mı (ATS'deki Ford ve Dodge'lar) kullandığını da kendisi anlar.
* **Güvenli.** Kol çıkarılırsa, oyun kapanırsa ya da uygulama durursa basılı kalan her şeyi bırakır. Korna çalar halde kalmaz, selektör yanık kalmaz.
* **Kolay kurulum.** Panel'deki büyük kart oyun eklentisini tek tıkla kurar, oyundaki eklenti eskiyse de haber verir.
* **Oyun ayarlarını kontrol eder.** Oyun bir kontrol adını tanımazsa ya da şanzıman H-shifter'da kalmışsa (P / R / N / D için *Otomatik* gerekir) kırmızı uyarı verir.
* **Arka planda çalışır.** İstersen Windows'la birlikte açılır. Pencereyi kapatınca uygulama kapanmaz, saatin yanına küçülür.
* **Güncelleme bildirimi.** Yeni sürüm çıkınca haber verir, tek tıkla indirirsin. Sen tıklamadan hiçbir şey kurulmaz, istersen kapatabilirsin.
* **Dil ve tema.** Türkçe, English, Deutsch, Español, Русский, 中文. Koyu ve açık tema.

### Ne yapar, ne yapmaz?

OpenStalk Bridge kolun butonlarını Windows üzerinden okur ve oyunun **resmi eklenti arayüzü** üzerinden oyuna aktarır. Telemetri ve direksiyon araçlarının çoğu da aynı yolu kullanır. Oyun bunu *OpenStalk Bridge* adında sanal bir kontrolcü olarak görür.

Oyun dosyalarına **dokunmaz**, oyunun belleğine müdahale etmez, veri toplamaz, internete bağlanmaz. Klavye tuşuna basma taklidi de yapmaz. Bunu yalnızca bir konuma kendin klavye tuşu atarsan yapar.

### MOZA Pit House ve HidHide

* **MOZA Pit House**'ta kolun "Adaptive to ETS2/ATS" seçeneğini **kapat**. Açık kalırsa oyun her basışı iki kere algılar.
* Oyun hâlâ kola doğrudan tepki veriyorsa (genelde eski tuş atamalarından olur), iki yolun var. Ya oyunun kontrol ayarlarından kola ait atamaları sil, ya da kolu **HidHide** ile oyundan gizle ve `OpenStalkBridge.exe`'yi HidHide'ın uygulama listesine ekle.

### Kurulum

1. ETS2 / ATS açıksa kapat.
2. **OpenStalkBridge-Setup.exe**'yi çalıştır, dilini seç ve lisans sözleşmesini kabul et.
3. İstersen **Windows açılınca başlat** ve **Masaüstü kısayolu** kutularını işaretle.
4. OpenStalk Bridge'i aç, **Ayarlar → Oyun plugini → ETS2'ye kur**'a bas (ATS de oynuyorsan onu da kur).
5. Oyunu aç. Açılışta çıkan **SDK eklentileri / gelişmiş özellikler** uyarısını onayla.
6. Oyunun ayarlarında **hız sabitleyici adımını 5** yap (hız limitine göre cruise bunu ister) ve **otomatik şanzımana** geç (P / R / N / D bunu ister).
7. OpenStalk Bridge'in üst çubuğunda **Stalk: bağlı** ve **Oyun: bağlı** yazıyorsa her şey hazır.

**Güncelleme:** Oyunu kapat, yeni Setup'ı eskisinin üzerine kur, sonra **ETS2'ye kur / ATS'ye kur**'a bir kez daha bas.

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

**Bir kerelik kurulum:** AC EVO'da **Assists** bölümünde *Automatic Headlights* ve *Automatic Wipers*'ı kapat, **Controls**'ta far, sinyal, silecek, dörtlü ve yağmur lambası kontrollerinden kolu kaldır. **Tuşları OpenStalk kendisi atar:** oyun kapalıyken Panel'deki **Tuşları ata**'ya tıkla (oyun açıksa kapattığın anda atanır). Oyunun dosyasının yedeği alınır. Tuşların hepsi Numpad'de (NumLock açık): Num 7 / Num 9 sinyaller, Num 8 dörtlüler, Num 5 Flashing Lights, Num 2 Rain Lights, Num 1 / Num 3 / Num 6 Light Stage 1 / 2 / 3, Num 0 / Num 4 / Num . / Num / Wipers Stage 1 / 2 / 4 / 5.

### BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

BeamNG.drive için küçük bir mod var; uygulama orada tuşa basmaz, mod sinyalleri, dörtlüleri, farları, sis farlarını, kornayı ve vitesi doğrudan ayarlar. Sinyaller kol ortaya gelince söner (kısa dokunuşta 3 yanıp sönme varsayılan olarak 2005 ve sonrası araçlarda, gerçekteki gibi), far ringi **kapalı / kısa / uzun** far, sağ kol **P / R / N / D** (BeamNG'de gerçek bir **P** var), sis düğmesi sis farlarını açıp kapatır. Hız sabitleyici kolu BeamNG'nin kendi **hız sabitleyicisini** kullanır: ON / OFF o anki hızı tutar, SET/– ve RES/+ **5 km/s** adımlarla değiştirir (basılı tutunca devam eder), OFF iptal eder, RES son hızı geri getirir. Yeni ya da resetlenen araba kolun bulunduğu vitese geçer; manuel arabalarda panelde vites numarası görünür ve kol vitese dokunmaz. Uzunlar açıkken selektör, çekili tuttuğun sürece kısaya düşer (birçok gerçek araçtaki gibi).

**Kurulum:** bir şey kopyalaman gerekmez. OpenStalk Bridge modunu BeamNG'nin `mods` klasörüne kendisi koyar, BeamNG ilk açıldığında panelde kısa bir kurulum gösterir (BeamNG zaten açıksa bir kez yeniden başlat). BeamNG'de tuş ataması gerekmez; daha önce kolu orada atadıysan o atamaları kaldır. BeamNG'nin Atamalar sayfasında **kendi kol düzeni** var, her konuma istediğin işlevi atayabilirsin.

### Sorun mu var?

* **"Oyun: bağlı değil"** yazıyor: Oyun kapalıyken eklentiyi tekrar kur (Ayarlar → Oyun plugini). Oyun açılınca SDK uyarısını onaylamayı unutma.
* **"Stalk: bekleniyor"** yazıyor: Kolu bir kere oynat. HidHide kullanıyorsan `OpenStalkBridge.exe`'yi uygulama listesine eklediğinden emin ol.
* **Bir tuş hiçbir şey yapmıyor:** Ekranda kırmızı bir uyarı çıkar ve hangi oyun kontrolünün eksik olduğunu yazar. **Kayıt** sayfasına da bir bak.
* **Her basış iki kere algılanıyor:** Pit House'ta "Adaptive to ETS2/ATS"yi kapat ve oyundaki kol atamalarını sil.

### Kaldırma

Windows Ayarları → Uygulamalar → **OpenStalk Bridge** → Kaldır. Oyun eklentisini de silmek istersen `<oyun klasörü>\bin\win_x64\plugins` içindeki `openstalk_plugin.dll` ve `openstalk_inputs.txt` dosyalarını sil.

### Destek

Bir [issue](../../issues) aç. Kayıt dosyasını (**Kayıt → Kayıt klasörünü aç**, `openstalk.log`) ekle, hangi oyunu ve sürümü oynadığını, neye bastığını ve ne olduğunu yaz.

OpenStalk Bridge bağımsız bir topluluk projesidir. MOZA Racing ya da SCS Software ile bir bağlantısı yoktur, onlar tarafından yapılmamış veya onaylanmamıştır. Bütün ürün adları ve markalar sahiplerine aittir. [GNU GPL v3.0](LICENSE) lisansıyla dağıtılır: istediğin gibi kullanabilir, değiştirebilir ve paylaşabilirsin, ama değiştirilmiş sürümler de aynı lisansla açık kaynak olmak zorunda.

**Resmi sürümler yalnızca bu reponun [Releases](../../releases) sayfasında yayınlanır.** OpenStalk Bridge'i başka bir yerde görürsen değiştirilmiş olabilir.

---

## Deutsch

Nutze den **MOZA-Multifunktionshebel** in **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO** und **BeamNG.drive** wie im echten Fahrzeug: Blinker, die sich selbst zurückstellen, ein Lichtschalter passend zum Spiel, Scheibenwischer, Wählhebel, Tempomat, Retarder und mehr.

OpenStalk Bridge ist kostenlos, quelloffen und inoffiziell. Es läuft unauffällig im Infobereich und ist bereit, bevor du das Spiel startest.

Einen Vergleich mit anderen Lösungen zeigt die Tabelle **How it compares** oben.

### Download und Voraussetzungen

* **OpenStalkBridge-Setup.exe** auf der Seite [Releases](../../releases) herunterladen.
* Windows 10 oder 11 (64 Bit). Die Oberfläche nutzt Microsoft Edge WebView2, das in Windows 11 enthalten ist.
* MOZA-Multifunktionshebel, per USB angeschlossen.
* Euro Truck Simulator 2 und/oder American Truck Simulator (Steam oder eigenständig).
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
* **Retarder** – einzelne Funktionen, oder mit einem Schalter den ganzen rechten Hebel zum Retarderhebel machen.
* **Scheibenwischer** MIST / OFF / INT / LO / HI, **Warnblinker** und **Rundumleuchte** am hinteren Ring.
* **Live-Übersicht** – Geschwindigkeit, Tempomat, Tempolimit, Leuchten, Gang und Retarder auf einen Blick. Zeigt den Namen des Fahrzeugs und erkennt Lkw, Stadtbus, Reisebus (z. B. Scania Touring, Volvo 9700) oder Auto (die Ford- und Dodge-Autos in ATS).
* **Sicherheit zuerst** – alle gehaltenen Eingaben werden gelöst, wenn der Hebel abgesteckt wird, das Spiel schließt oder die App stoppt.
* **Geführte Einrichtung** – eine große Karte in der Übersicht installiert das Spiel-Plugin mit einem Klick und meldet, wenn das Plugin im Spiel veraltet ist.
* **Prüft Ihre Spieleinstellungen** – warnt rot, wenn das Spiel einen Steuerungsnamen nicht kennt oder das Getriebe auf H-Schaltung steht (P / R / N / D braucht *Automatik*).
* **Infobereich-App** – startet auf Wunsch mit Windows, die Schließen-Taste minimiert in den Infobereich.
* **Update-Hinweis** – meldet neue Versionen mit direktem Download-Link. Ohne Ihren Klick wird nichts installiert, und der Hinweis lässt sich abschalten.
* **Sprachen** – English, Türkçe, Deutsch, Español, Русский, 中文. Dunkles und helles Design.

### Was es macht – und was nicht

OpenStalk Bridge liest die Tasten des Hebels über Windows und übergibt sie über die **offizielle Plugin-Schnittstelle** des Spiels, wie andere Telemetrie- und Eingabe-Tools auch. Das Spiel sieht einen virtuellen Controller namens *OpenStalk Bridge*.

Es verändert **keine** Spieldateien, greift nicht in den Speicher des Spiels ein, simuliert keine Tastendrücke (außer du wählst selbst eine Tastaturtaste), sammelt keine Daten und nutzt kein Internet.

### MOZA Pit House und HidHide

* In **MOZA Pit House** für den Hebel "Adaptive to ETS2/ATS" **ausschalten**. Sonst erhält das Spiel jeden Druck doppelt.
* Reagiert das Spiel weiterhin direkt auf den Hebel (z. B. wegen alter Belegungen), entweder die Belegungen des Hebels in den Spiel-Steuerungen löschen oder den Hebel mit **HidHide** vor dem Spiel verstecken und `OpenStalkBridge.exe` in die Anwendungsliste von HidHide aufnehmen.

### Installation

1. ETS2 / ATS schließen.
2. **OpenStalkBridge-Setup.exe** ausführen, Sprache wählen und die Lizenz akzeptieren.
3. Optional: **Mit Windows starten** und **Desktop-Verknüpfung** ankreuzen.
4. OpenStalk Bridge öffnen → **Einstellungen → Spiel-Plugin → Für ETS2 installieren** (und/oder ATS).
5. Spiel starten und den Hinweis zu **SDK-Plugins / erweiterten Funktionen** bestätigen.
6. In den Spieloptionen die **Tempomat-Schrittweite auf 5** stellen (für den Tempolimit-Tempomat) und ein **Automatikgetriebe** nutzen (für P / R / N / D).
7. Die obere Leiste von OpenStalk Bridge zeigt **Hebel: verbunden** und **Spiel: verbunden**.

**Aktualisieren:** Spiel schließen, das neue Setup über die alte Version installieren und danach **Für ETS2 / ATS installieren** noch einmal drücken.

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

**Einmalige Einrichtung:** In AC EVO unter **Assists** *Automatic Headlights* und *Automatic Wipers* ausschalten und unter **Controls** den Hebel bei Licht, Blinkern, Wischern, Warnblinker und Regenlicht entfernen. **Die Tasten belegt OpenStalk selbst:** bei geschlossenem Spiel auf der Übersicht **Tasten belegen** klicken (läuft das Spiel, passiert es, sobald du es schließt). Eine Sicherung der Spieldatei wird angelegt. Alle Tasten liegen auf dem Ziffernblock (NumLock an): Num 7 / Num 9 Blinker, Num 8 Warnblinker, Num 5 Flashing Lights, Num 2 Rain Lights, Num 1 / Num 3 / Num 6 Light Stage 1 / 2 / 3, Num 0 / Num 4 / Num , / Num / Wipers Stage 1 / 2 / 4 / 5.

### BeamNG.drive

![OpenStalk Bridge in BeamNG.drive: gear lever, lights, cruise control and a manual car](docs/media/beamng.gif)

Für BeamNG.drive gibt es einen kleinen Mod; die App drückt dort keine Tasten, der Mod setzt Blinker, Warnblinker, Licht, Nebelscheinwerfer, Hupe und Gang direkt. Blinker stellen sich in der Mitte zurück, der Lichtring schaltet **aus / Abblendlicht / Fernlicht**, der rechte Hebel ist der Wählhebel **P / R / N / D** (BeamNG hat ein echtes **P**), der Nebelschalter schaltet die Nebelscheinwerfer. Der Tempomathebel steuert den **Tempomat** von BeamNG: ON / OFF hält die aktuelle Geschwindigkeit, SET/– und RES/+ ändern sie in **5-km/h**-Schritten (halten für mehr), OFF bricht ab und RES holt die letzte Geschwindigkeit zurück. Ein neues oder zurückgesetztes Auto kommt in die Stufe des Hebels; bei Schaltwagen zeigt die Übersicht den Gang, und der Hebel lässt die Gänge in Ruhe. Lichthupe geht auch bei Fernlicht (es wird kurz abgeblendet).

**Einrichtung:** nichts zu kopieren. OpenStalk Bridge legt seinen Mod selbst in den `mods`-Ordner von BeamNG und zeigt beim ersten Start von BeamNG eine kurze Einrichtung auf der Übersicht (lief BeamNG schon, einmal neu starten). Keine Tastenbelegung in BeamNG nötig; falls du den Hebel dort belegt hast, diese Belegungen entfernen. BeamNG hat auf der Seite Belegung **eine eigene Hebelbelegung**, jede Stellung lässt sich frei belegen.

### Fehlerbehebung

* **"Spiel: nicht verbunden"** – Plugin bei geschlossenem Spiel erneut installieren (Einstellungen → Spiel-Plugin) und beim Spielstart den SDK-Hinweis bestätigen.
* **"Hebel: wartet"** – den Hebel einmal bewegen. Bei HidHide `OpenStalkBridge.exe` in die Anwendungsliste aufnehmen.
* **Eine Funktion reagiert nicht** – eine rote Meldung nennt die fehlende Spielsteuerung; außerdem die Seite **Protokoll** prüfen.
* **Doppelte Eingaben** – in Pit House "Adaptive to ETS2/ATS" ausschalten und die Hebel-Belegungen im Spiel löschen.

### Deinstallation

Windows-Einstellungen → Apps → **OpenStalk Bridge** → Deinstallieren. Um auch das Spiel-Plugin zu entfernen, `openstalk_plugin.dll` und `openstalk_inputs.txt` aus `<Spielordner>\bin\win_x64\plugins` löschen.

### Support

Ein [Issue](../../issues) eröffnen und die Protokolldatei (**Protokoll → Protokollordner öffnen**, `openstalk.log`), Spiel und Version sowie die gedrückte Position angeben.

OpenStalk Bridge ist ein unabhängiges Community-Projekt. Es wird nicht von MOZA Racing oder SCS Software hergestellt, unterstützt oder empfohlen. Alle Produktnamen und Marken gehören ihren Eigentümern. Lizenz: [GNU GPL v3.0](LICENSE). Sie dürfen die Software frei nutzen, verändern und weitergeben, veränderte Versionen müssen aber unter derselben Lizenz Open Source bleiben.

**Offizielle Versionen erscheinen nur auf der [Releases](../../releases)-Seite dieses Repositorys.** Wenn Sie OpenStalk Bridge woanders finden, ist es möglicherweise verändert.

---

## Español

Usa la **MOZA Multi-function Stalk** en **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO** y **BeamNG.drive** como una palanca de verdad: intermitentes que se apagan solos, un mando de luces que siempre coincide con el juego, limpiaparabrisas, selector de marchas, control de crucero, retardador y más.

OpenStalk Bridge es gratis, de código abierto y no oficial. Funciona en segundo plano desde la bandeja del sistema. Toda la app está en español. 🌐 **[Página web en español](https://ageldev.github.io/OpenStalkBridge/es/)**

### Descarga e instalación

* Windows 10 / 11 (64 bits). Descarga **OpenStalkBridge-Setup** desde la [página de la versión](https://github.com/ageldev/OpenStalkBridge/releases/latest).
* **ETS2 / ATS:** cierra el juego, abre la app y pulsa **Instalar** en el Panel. Inicia el juego y pulsa **OK** en el mensaje “Advanced SDK features”.
* **MOZA Pit House:** desactiva “Adaptive to ETS2/ATS” para la palanca y quita las asignaciones de la palanca en los controles del juego.
* **P / R / N / D:** pon la transmisión del juego en **Automática**.

### Funciones

* **Intermitentes como una palanca real** – fijada, sigue encendido hasta volver al centro; un toque corto da el intermitente de confort de 3 destellos.
* **Las luces siempre coinciden** – mando de luces, luz larga y ráfaga con los controles directos del juego.
* **Selector P / R / N / D**, **control de crucero** (también según el límite de velocidad), **limpias**, **retardador**, **emergencia** y **rotativo**.
* **Cada posición se puede reasignar** – pulsar, toque, pulsación larga, doble toque y soltar.
* **Panel en directo** – muestra el nombre del vehículo y si es un camión, un autobús, un autocar o un coche.

### Assetto Corsa EVO y BeamNG.drive

* **AC EVO:** en **Assists** desactiva *Automatic Headlights* y *Automatic Wipers*, y en **Controls** quita la palanca de luces, intermitentes, limpias, emergencia y luz de lluvia. **OpenStalk asigna sus teclas en AC EVO por sí solo:** pulsa **Asignar teclas** en el Panel con el juego cerrado (si está abierto, se hace al cerrarlo). Todas en el teclado numérico (NumLock activado). El anillo de luces = apagadas / cortas / largas.
* **BeamNG.drive:** la app coloca su mod en la carpeta `mods` de BeamNG por sí sola (si BeamNG ya estaba abierto, reinícialo una vez). No hace falta asignar teclas. Derecha = **P / R / N / D**. La palanca de crucero maneja el **control de crucero** de BeamNG en pasos de **5 km/h**. En coches manuales el panel muestra la marcha. BeamNG tiene su propio esquema de palanca en la página Asignación.

¿Problemas o ideas? Abre un [issue](https://github.com/ageldev/OpenStalkBridge/issues) o escribe en [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions).

---
## Русский

Используйте **MOZA Multi-function Stalk** в **Euro Truck Simulator 2**, **American Truck Simulator**, **Assetto Corsa EVO** и **BeamNG.drive** как настоящий подрулевой переключатель: поворотники выключаются сами, переключатель света всегда совпадает с игрой, есть дворники, селектор передач, круиз-контроль, ретардер и многое другое.

OpenStalk Bridge бесплатен, с открытым кодом и неофициальный. Работает в фоне из системного трея. Всё приложение переведено на русский. 🌐 **[Сайт на русском](https://ageldev.github.io/OpenStalkBridge/ru/)**

### Загрузка и установка

* Windows 10 / 11 (64-бит). Скачайте **OpenStalkBridge-Setup** на [странице релиза](https://github.com/ageldev/OpenStalkBridge/releases/latest).
* **ETS2 / ATS:** закройте игру, откройте приложение и нажмите **Установить** на панели. Запустите игру и нажмите **OK** в сообщении «Advanced SDK features».
* **MOZA Pit House:** выключите «Adaptive to ETS2/ATS» для переключателя и уберите его привязки в управлении игры.
* **P / R / N / D:** установите коробку передач в игре на **Автомат**.

### Возможности

* **Поворотники как у настоящего переключателя** – зафиксирован = горит до возврата в центр; короткое касание даёт комфортный сигнал на 3 мигания.
* **Свет всегда совпадает** – переключатель света, дальний свет и мигание фарами через прямые команды игры.
* **Селектор P / R / N / D**, **круиз-контроль** (в том числе по ограничению скорости), **дворники**, **ретардер**, **аварийка** и **маячок**.
* **Любое положение настраивается** – нажатие, касание, долгое нажатие, двойное касание и отпускание.
* **Живая панель** – показывает название машины и тип: грузовик, автобус, междугородний автобус или легковой автомобиль.

### Assetto Corsa EVO и BeamNG.drive

* **AC EVO:** в **Assists** выключите *Automatic Headlights* и *Automatic Wipers*, а в **Controls** уберите переключатель со света, поворотников, дворников, аварийки и дождевого фонаря. **Клавиши OpenStalk назначает в AC EVO сам:** нажмите **Назначить клавиши** на панели, когда игра закрыта (если игра открыта, это произойдёт при её закрытии). Все клавиши на цифровом блоке (NumLock включён). Кольцо света = выкл. / ближний / дальний.
* **BeamNG.drive:** приложение само кладёт мод в папку `mods` BeamNG (если BeamNG уже запущен, перезапустите его один раз). Назначать клавиши не нужно. Правый переключатель = **P / R / N / D**. Подрулевой переключатель круиза управляет **круиз-контролем** BeamNG с шагом **5 км/ч**. У машин с механикой на панели номер передачи. У BeamNG своя раскладка на странице «Назначения».

Проблемы или идеи? Откройте [issue](https://github.com/ageldev/OpenStalkBridge/issues) или напишите в [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions).

---
## 中文

让 **MOZA 多功能拨杆** 在 **欧洲卡车模拟 2**、**美国卡车模拟**、**Assetto Corsa EVO** 和 **BeamNG.drive** 中像真车一样使用：会自动回位的转向灯、与游戏同步的灯光开关、雨刮、挡位选择、定速巡航、缓速器等等。

OpenStalk Bridge 免费、开源且非官方。它在系统托盘中静默运行，在你启动游戏之前就已准备就绪。

与其他方案的对比请见上方 **How it compares** 表格。

### 下载与要求

* 在 [Releases](../../releases) 页面下载 **OpenStalkBridge-Setup.exe**。
* Windows 10 或 11（64 位）。界面使用 Microsoft Edge WebView2，Windows 11 已自带。
* 通过 USB 连接的 MOZA 多功能拨杆。
* 欧洲卡车模拟 2 和/或美国卡车模拟（Steam 版或独立版）。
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
* **缓速器** – 单独功能，或一键把整个右拨杆变成缓速器手柄。
* **雨刮** MIST / OFF / INT / LO / HI、**危险警示灯**，以及后环上的 **警示灯（爆闪灯）**。
* **实时仪表板** – 速度、巡航、限速、灯光、挡位和缓速器一目了然；显示车辆名称，并识别卡车、公交车、大巴（如 Scania Touring、Volvo 9700）或轿车（ATS 中的 Ford 和 Dodge 车型）。
* **安全第一** – 拔下拨杆、关闭游戏或程序停止时，所有按住的输入都会被释放。
* **引导式安装** – 仪表板上的大卡片一键安装游戏插件，并在游戏中的插件过旧时提醒你。
* **检查游戏设置** – 游戏不认识某个控制名称，或变速箱设为 H 档时（P / R / N / D 需要 *自动*），会以红色提示。
* **托盘程序** – 可随 Windows 启动，关闭按钮会最小化到托盘。
* **更新提醒** – 有新版本时提示并提供下载链接。未经你点击不会安装任何内容，也可以关闭此功能。
* **语言** – English、Türkçe、Deutsch、Español、Русский、中文。深色与浅色主题。

### 它做什么，不做什么

OpenStalk Bridge 通过 Windows 读取拨杆按键，并通过游戏的 **官方插件接口** 传给游戏，与其他遥测和输入工具的方式相同。游戏会看到一个名为 *OpenStalk Bridge* 的虚拟控制器。

它 **不会** 修改游戏文件、不注入游戏内存、不模拟键盘按键（除非你自己选择了键盘按键）、不收集数据，也不使用互联网。

### MOZA Pit House 与 HidHide

* 在 **MOZA Pit House** 中为拨杆 **关闭** "Adaptive to ETS2/ATS"。否则游戏会收到两次按键。
* 如果游戏仍直接响应拨杆（例如因为旧的按键绑定），请在游戏控制设置中删除拨杆的绑定，或用 **HidHide** 对游戏隐藏拨杆，并把 `OpenStalkBridge.exe` 加入 HidHide 的应用程序列表。

### 安装

1. 关闭 ETS2 / ATS。
2. 运行 **OpenStalkBridge-Setup.exe**，选择语言并接受许可协议。
3. 可选：勾选 **开机时启动** 和 **创建桌面快捷方式**。
4. 打开 OpenStalk Bridge → **设置 → 游戏插件 → 安装到 ETS2**（和/或 ATS）。
5. 启动游戏，确认关于 **SDK 插件 / 高级功能** 的提示。
6. 在游戏选项中把 **巡航步进设为 5**（按限速巡航需要），并使用 **自动变速箱**（P / R / N / D 需要）。
7. OpenStalk Bridge 顶部栏应显示 **拨杆：已连接** 和 **游戏：已连接**。

**更新：** 关闭游戏，在旧版本上运行新的安装程序，然后再按一次 **安装到 ETS2 / ATS**。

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

### 故障排除

* **"游戏：未连接"** – 在游戏关闭时重新安装插件（设置 → 游戏插件），游戏启动时确认 SDK 提示。
* **"拨杆：等待中"** – 拨动一次拨杆。如果使用 HidHide，请把 `OpenStalkBridge.exe` 加入其应用程序列表。
* **某个功能没有反应** – 红色提示会显示缺少的游戏控制名称；也请查看 **日志** 页面。
* **重复输入** – 在 Pit House 中关闭 "Adaptive to ETS2/ATS"，并删除游戏中拨杆的绑定。

### 卸载

Windows 设置 → 应用 → **OpenStalk Bridge** → 卸载。如需同时删除游戏插件，请删除 `<游戏文件夹>\bin\win_x64\plugins` 中的 `openstalk_plugin.dll` 和 `openstalk_inputs.txt`。

### 支持

请提交 [issue](../../issues)，并附上日志文件（**日志 → 打开日志文件夹**，`openstalk.log`）、游戏及版本，以及你按下的位置。

OpenStalk Bridge 是独立的社区项目，并非由 MOZA Racing 或 SCS Software 制作、认可或支持。所有产品名称和商标均归其所有者所有。采用 [GNU GPL v3.0](LICENSE) 许可证：您可以自由使用、修改和分享，但修改后的版本必须以相同许可证继续开源。

**官方版本仅在本仓库的 [Releases](../../releases) 页面发布。** 如果您在其他地方看到 OpenStalk Bridge，它可能已被修改。

---

## For developers

The project has two parts: `app/` (C# .NET 8, WinForms + WebView2 interface in `app/ui/index.html`) and `plugin/` (C++ game plugin, talks to the app over a named pipe). `installer/` holds the Inno Setup script.

Build on Windows with Visual Studio 2022 (C++ workload), CMake, .NET 8 SDK and Inno Setup 6: put the SCS SDK headers in `plugin/sdk/include` and run `build.ps1`. GitHub Actions builds the same on every push (set the `SCS_SDK_URL` repository variable instead of committing the SDK).
