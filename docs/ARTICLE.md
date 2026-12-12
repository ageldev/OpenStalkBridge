# A tour of OpenStalk Bridge

*Making the MOZA Multi-function Stalk feel like the real thing in Euro Truck Simulator 2 and American Truck Simulator.*

[← Back to the README](../README.md)

---

A real truck stalk has latched positions: you flick the turn signal and it stays there, you turn the light ring and the lights follow. The game only sees buttons. Bind the stalk directly and things soon fall out of step: the signal is on in the cab but off on the stalk, the light switch says *low beam* while the truck is in *parking lights*, the gear lever says R while the gearbox sits in N.

OpenStalk Bridge sits between the two. It reads the stalk, knows what each position *means*, and tells the game exactly that.

> The animations below show the real app, recorded with simulated game data.

---

## 1. Set up in one click

![The setup card: install the plugin, then start the game](media/setup.gif)

The app talks to the game through a small plugin. You should not have to dig through settings to find that, so the first thing you see is a large card on the Dashboard:

* it finds ETS2 and ATS in your Steam libraries (or lets you pick the folder),
* shows for each game whether the plugin is **missing**, **outdated** or **installed**,
* installs or updates it with one click,
* and disappears by itself as soon as the game connects.

After updating the app, the card reminds you to update the plugin in the game too, so the two always match.

---

## 2. A dashboard that shows what the truck is really doing

![Live dashboard: tap = three blinks, latched = stays on, flash, high beam, hazard lights, cruise at the speed limit](media/dashboard.gif)

On the left you see every stalk button as you move it. On the right you see what the game reports back: speed, cruise control, the speed limit, lamps, the selected gear and the retarder. The title follows your vehicle (**Truck**, **Bus** or **Coach**).

What happens in the animation:

1. **A short tap** on the signal: three blinks, then off. That is the comfort signal for lane changes.
2. **A latched signal**: it stays on until the stalk goes back to the centre.
3. **Headlight flash** while the stalk is pulled.
4. **High beam** switched on (blue lamp) and off again.
5. **Hazard lights**: both indicators blink, and so does the hazard switch lamp.
6. Throughout, **speed-limit cruise** holds the cruise control at the navigation's speed limit.

### Telling a tap from a latch

The MOZA stalk only gives a short pulse on its signal buttons, even when the lever latches. A naive bridge sees that pulse as a tap every time and switches the signal off after three blinks. OpenStalk Bridge watches the **centre position** instead: if the lever comes straight back to the centre it was a tap, and if it does not, the stalk is latched and the signal stays on.

---

## 3. Make every position yours

![Mapping: the row of the position you move lights up and scrolls into view](media/mapping.gif)

Every position works out of the box, and every position can be changed. On the **Mapping** page, move the stalk and the matching row lights up and scrolls into view. Pick a new function from the list and you are done.

One position can do more than one thing:

| Trigger | Fires when… | Example |
|---|---|---|
| Press | the position is reached | Horn |
| Tap | a short press ends | Toggle the beacon |
| Long press | held longer than the long-press time | Air horn |
| Double tap | pressed twice quickly | Hazard lights |
| Release | the position is left | Release the parking brake when leaving P |

---

## 4. Your language, your look

![Dark and light theme, English, Türkçe, Deutsch and 中文](media/themes.gif)

Dark or light theme, or follow Windows. English, Türkçe, Deutsch and 中文, also in the installer and the license text. The app starts hidden in the tray with Windows if you want, and the close button keeps it running in the background.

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

Download **OpenStalkBridge-Setup.exe** from the [Releases](../../../releases) page. Installation takes about a minute; the [README](../README.md) has the step-by-step guide in English, Türkçe, Deutsch and 中文.

Found a bug or have an idea? Open an [issue](../../../issues), and attach your log file (**Log → Open log folder**).

OpenStalk Bridge is free and open source under the [GNU GPL v3.0](../LICENSE). It is an independent community project and is not affiliated with or endorsed by MOZA Racing or SCS Software.
