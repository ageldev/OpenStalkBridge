# A tour of OpenStalk Bridge

*Making the MOZA Multi-function Stalk feel like the real thing in Euro Truck Simulator 2, American Truck Simulator, Assetto Corsa EVO, BeamNG.drive and OMSI 2.*

[← Back to the README](../README.md)

---

A real stalk has latched positions: you flick the turn signal and it stays there, you turn the light ring and the lights follow. The game only sees buttons. Bind the stalk directly and things soon fall out of step: the signal is on in the cab but off on the stalk, the light switch says *low beam* while the truck is in *parking lights*, the gear lever says R while the gearbox sits in N.

OpenStalk Bridge sits between the two. It reads the stalk, knows what each position *means*, and tells the game exactly that.

> The animations below show the real app, recorded with simulated game data.

---

## 1. Set up in one click

![The setup card: every game found, each set up with one click](media/setup.gif)

Each game needs something small: a plugin in ETS2, ATS and OMSI 2, a mod in BeamNG.drive, a few keys in Assetto Corsa EVO. You should not have to dig through settings for that, so the first thing you see is a card on the Dashboard:

* it finds your games in your Steam libraries (and openOMSI in its own folder), or lets you pick the folder,
* shows for each game whether it is **missing**, **outdated** or **ready**,
* sets it up or updates it with one click,
* and disappears by itself once everything is ready.

After updating the app, the card reminds you to update the plugin in the game too, so the two always match.

---

## 2. A dashboard that shows what the vehicle is really doing

![Live dashboard: low beam, a latched signal, high beam, speed-limit cruise and hazard lights](media/dashboard.gif)

On the left you see every stalk button as you move it. On the right you see what the game reports back: speed, cruise control, the speed limit, lamps, the selected gear and the retarder. The title follows your vehicle (**Truck**, **Bus**, **Coach** or **Car**).

What happens in the animation:

1. The light ring goes from **parking lights** to **low beam**.
2. **A latched signal**: it stays on until the stalk goes back to the centre.
3. **High beam** pushed on (blue lamp) and off again.
4. **Cruise ON**, then **RES/+** up to the speed limit: **speed-limit cruise** keeps it there.
5. **Hazard lights**: both indicators blink, and so does the hazard switch lamp.

### Telling a tap from a latch

The MOZA stalk only gives a short pulse on its signal buttons, even when the lever latches. A naive bridge sees that pulse as a tap every time and switches the signal off after three blinks. OpenStalk Bridge watches the **centre position** instead: if the lever comes straight back to the centre it was a tap (three blinks for a lane change), and if it does not, the stalk is latched and the signal stays on.

### Right stalk and slide switch: your choice

The right stalk's four latched positions and the wiper slide switch can each be the **gear selector**, the **wipers** or a **retarder lever**. Settings → General has three buttons for each. In ETS2 / ATS the default is lever = gears, slide switch = wipers; in OMSI 2 it is the other way round, like in many city buses.

---

## 3. Assetto Corsa EVO

![Assetto Corsa EVO: car layout with comfort signal, flash, wiper stages and rain light](media/acevo.gif)

AC EVO has no input interface for add-ons, so OpenStalk Bridge reads the car's state from the game's shared memory and sends the game's own keys – but only the key for the exact position (*Light Stage 2*, *Wipers Stage 4*), never a "next" key, so the stalk and the car stay in step. The app switches to a car layout by itself: the right stalk becomes the wiper stalk, the fog switch the fog or rain light, and the dashboard shows only the lamps the car really has. **Set up keys** on the Dashboard writes the missing keys into AC EVO's controls file once (a backup is kept).

---

## 4. BeamNG.drive

![BeamNG.drive: P / R / N / D with a real P, fog lights, cruise control and a manual car](media/beamng.gif)

BeamNG.drive gets a small mod that the app puts into the game's `mods` folder. The mod sets the car's signals, lights, fog lights and gear directly and reports back, so no keys are pressed at all. The right stalk is a **P / R / N / D** lever with a real **P**, the cruise stalk drives BeamNG's own cruise control in 5 km/h steps, and in a manual car the dashboard shows the gear number while the lever leaves the gearbox alone.

---

## 5. OMSI 2: the stalk drives the bus

![OMSI 2: a passenger requests a stop, the stalk opens that door with the stop brake, kneels the bus and closes again](media/omsi.gif)

OMSI 2 (Steam and openOMSI) gets a small plugin of its own. It presses the bus's own switches through OMSI's trigger system and reads the bus's variables back – doors, stop brake, kneeling, fog lamps, gear and the passengers' stop requests.

The cruise stalk becomes a **door stalk**: the ring works the front door, pull = horn, push down = kneeling, and push up applies the stop brake and opens **exactly the doors where a passenger pressed the stop button** – on the rear door, only the rear door. Push again and they close. The animation shows a stop: the red **STOP REQUESTED** lamp comes on (in Turkish it reads **DURACAK**, in German **WAGEN HÄLT**, as in real buses), the bus stops, the stalk opens the requested door with the stop brake, kneels the bus, closes again and drives on.

**How it was built.** OMSI has no common list of controls: every bus defines its triggers in its own scripts, and add-on makers name them as they like, in their own language. The first version went by names: more than **1,000 script files** were scanned – about 30 add-on buses and every DLC up to 2023 – and the names most buses share were used. That worked for many buses, but every new add-on brought new names.

So the app now asks the bus itself. It reads the script files of the buses you have installed (it changes nothing in them) and, when you get into one, runs that bus's scripts in the background in a small script engine of its own. There it presses each key and watches what happens: which lamp comes on, which door moves, whether the bus kneels, how fast the wiper blade moves. In the game it then presses only the right key and checks that the switch really moved. The names no longer matter, and neither does the brand.

**What it puts on your PC:** two small files in the game's `plugins` folder – a DLL that reports the bus's switches and presses keys, and a text file with the list of switches it may use – plus a log. No game or bus file is changed, and plugin and app talk to each other only inside your PC.

**One thing to do yourself:** remove everything assigned to the MOZA stalk in OMSI's controller settings, otherwise every movement counts twice.

---

## 6. Make every position yours

![Mapping: the row of the position you move lights up and scrolls into view](media/mapping.gif)

Every position works out of the box, and every position can be changed. Each game has its own layout (ETS2 / ATS, AC EVO, BeamNG, OMSI 2). On the **Mapping** page, move the stalk and the matching row lights up and scrolls into view. Pick a new function from the list and you are done.

One position can do more than one thing:

| Trigger | Fires when… | Example |
|---|---|---|
| Press | the position is reached | Horn |
| Tap | a short press ends | Toggle the beacon |
| Long press | held longer than the long-press time | Air horn |
| Double tap | pressed twice quickly | Hazard lights |
| Release | the position is left | Release the parking brake when leaving P |

---

## 7. Your language, your look

![Dark and light theme in seven languages](media/themes.gif)

Dark or light theme, or follow Windows. **English, Türkçe, Deutsch, Español, Русский, 中文 and 한국어**, also in the installer and the license text. The app starts hidden in the tray with Windows if you want, and the close button keeps it running in the background.

---

## Under the hood

A few design decisions that make the difference on the road:

* **Exact positions instead of cycling.** Many game controls are toggles: *lights* cycles off → parking → low beam, *wipers* steps through its speeds. If one press is missed, everything is off by one from then on. Where the game offers a direct control (*low beam*, *wipers position 2*, *retarder stage 3*, *drive*, *reverse*, *neutral*), OpenStalk Bridge uses it, so one move always lands on the right position.
* **Positions are held, like real ones.** A latched signal holds the game's *hold* blinker; a gear position holds *drive* or *reverse* for as long as the lever stays there. The game cannot drift away from the stalk.
* **Presses the game can see.** Above 300 fps a three-frame press lasts about 10 ms, and some controls ignore that. Every press lasts at least 70 ms.
* **Settling before shifting.** Moving the gear lever from P to D passes R and N on the way. The app waits until the lever stops and sends only the final gear.
* **It checks your setup.** If the game does not know one of the control names, you get a red warning that names it, and only that control is skipped. If the game's transmission is set to H-shifter, the app tells you that P / R / N / D needs *Automatic*.
* **Safe by default.** If the stalk is unplugged, the game closes or the app stops, every held input is released. No horn stuck on, no headlight flash left on.

---

## Try it

Download **OpenStalkBridge-Setup.exe** from the [Releases](../../../releases) page. Installation takes about a minute; the [README](../README.md) has the step-by-step guide in English, Türkçe, Deutsch and 中文, and short guides in Español, Русский and 한국어.

Found a bug or have an idea? Open an [issue](../../../issues), and attach your log file (**Log → Open log folder**).

OpenStalk Bridge is free and open source under the [GNU GPL v3.0](../LICENSE). It is an independent community project and is not affiliated with or endorsed by MOZA Racing, SCS Software, Kunos Simulazioni, BeamNG or MR Software.
