using System;
using System.Collections.Generic;

namespace OpenStalkBridge
{
    // The bus stop button on buses whose files are known. Many articulated buses mix their doors: one opens with its own key,
    // the next one by itself once the stop brake is on and somebody pressed the button there. So every requested door is
    // looked after on its own: does it open? If not, its key; if that does nothing, the passengers' button at that door.
    // Somebody who asks for another door while the bus stands there gets it too.
    public sealed partial class OmsiLink
    {
        private readonly HashSet<int> _doorDone = new HashSet<int>(), _doorPressed = new HashSet<int>(), _doorAsked = new HashSet<int>();   // since the stop button (1 = second door)
        private readonly HashSet<int> _doorSelf = new HashSet<int>();                // opened without a key this time: they shut when the stop brake is off
        private readonly Dictionary<int, long> _doorDue = new Dictionary<int, long>();
        private readonly HashSet<int> _doorHand = new HashSet<int>();                // learnt: opens with its key
        private readonly HashSet<int> _doorAuto = new HashSet<int>();                // learnt: opens by itself when somebody asked

        private bool? _frontNeeds;
        private bool _rearDoorKnown;
        private readonly HashSet<string> _mapKeys = new HashSet<string>(StringComparer.Ordinal);      // keys whose doors are known from the script
        private readonly HashSet<int> _askedBefore = new HashSet<int>();             // asked for on the way here: some buses forget it as soon as the front door opens

        private bool FollowOn => _file != null && _file.ExitLeaf.Count > 0 && !Conecto && !ShortDoors && !London && !_noRearDoor && HasDoorVars1;
        private int DoorOfExit(int n)
        {
            if (_file != null && _file.ExitLeaf.TryGetValue(n, out int leaf)) return FrontLeaf(leaf) ? 0 : Math.Max(1, leaf / 2);
            return -1;
        }
        private readonly Dictionary<int, string> _mapRear = new Dictionary<int, string>();          // door -> its key, from the script
        private string? _mapFront;
        private int DoorOfKey(string key)
        {
            foreach (var kv in _mapRear) if (kv.Value == key) return kv.Key;
            return DoorByNumber(key);
        }
        private int DoorByNumber(string key) => key == "bus_dooraft" ? 2 : key.StartsWith("bus_doorfront", StringComparison.Ordinal) ? key[key.Length - 1] - '0' - (Split ? 1 : 0) : 0;
        private bool DoorHasLeaf(int d) => LeafHas(2 * d) || LeafHas(2 * d + 1) || (d == 1 && Leaf1Rear);
        private bool DoorShut(int d) => Leaf(2 * d) < 0.02 && Leaf(2 * d + 1) < 0.02 && !(d == 1 && Leaf1Rear && Leaf(1) >= 0.02);

        /// <summary>What the bus's own script does with the door keys, found out beforehand.</summary>
        private void LearnFrom(OmsiDoors m)
        {
            HashSet<int> Of(string key) => m.Keys.TryGetValue(key, out var x) ? x : new HashSet<int>();
            var k0 = Of("bus_doorfront0"); var k1 = Of("bus_doorfront1");
            if (!Conecto && Leaf1Front)
            {
                if (k0.Contains(0) && k0.Contains(1)) { _frontTogether = true; _frontSplit = false; }
                else if (k0.Contains(0) && k1.Count == 1 && k1.Contains(1)) { _frontSplit = true; _frontTogether = false; }
            }
            _frontNeeds = m.FrontNeedsBrake;
            foreach (int l in k1) if (l >= 2) _rearDoorKnown = true;      // no London bus: Num * is not the close button of the front door
            foreach (int l in m.Auto) if (l >= 2) _rearDoorKnown = true;
            _mapKeys.Clear();
            foreach (var kv in m.Keys) if (kv.Value.Count > 0) { _mapKeys.Add(kv.Key); _keyLeaves[kv.Key] = new HashSet<int>(kv.Value); }
            _mapRear.Clear(); _mapFront = null;
            if (!Conecto && k0.Count > 0 && !k0.Contains(0) && !k0.Contains(1))
                foreach (var kv in m.Keys) if (kv.Value.Count > 0 && new List<int>(kv.Value).TrueForAll(l => l < 2)) { _mapFront = kv.Key; break; }
            for (int d = 1; d < 4 && !Conecto; d++)
                foreach (var kv in m.Keys)
                    // the key that moves this door and no other (some buses have one for all doors as well)
                    if (!_mapRear.ContainsKey(d) && kv.Value.Count > 0 && new List<int>(kv.Value).TrueForAll(l => l == 2 * d || l == 2 * d + 1 || (d == 1 && l == 1 && Leaf1Rear))) _mapRear[d] = kv.Key;
            _doorHand.Clear(); _doorAuto.Clear();
            bool all = true, any = false;
            for (int d = 1; d < 4; d++)
            {
                bool key = Of(RearKey(d)).Overlaps(new[] { 2 * d, 2 * d + 1 }) || (d == 1 && Leaf1Rear && Of(RearKey(1)).Contains(1)), self = m.Auto.Contains(2 * d) || m.Auto.Contains(2 * d + 1);
                if (key && !self) _doorHand.Add(d);
                else if (self && !key) { _doorAuto.Add(d); any = true; }
                if (key) all = false;
            }
            if (any && all) { _rearAuto = true; _rearAutoSeen = false; }
            var t = new List<string>();
            foreach (var kv in m.Keys) if (kv.Value.Count > 0) t.Add(kv.Key + " = " + string.Join("+", kv.Value));
            Log.Write("OMSI: doors worked out from the bus's script: " + string.Join(", ", t) + (m.Auto.Count > 0 ? "; by themselves on request: " + string.Join("+", m.Auto) : ""));
        }

        private void FollowStart()
        {
            _doorDone.Clear(); _doorPressed.Clear(); _doorAsked.Clear(); _doorSelf.Clear(); _doorDue.Clear();
        }
        /// <summary>The keys to press at once: doors not known to need their key get a moment to open by themselves.</summary>
        private List<string> FollowKeys(List<string> rear, bool wait)
        {
            if (!FollowOn) return rear;
            return rear.FindAll(k => _doorHand.Contains(DoorOfKey(k)) || (!wait && !(_doorAuto.Contains(DoorOfKey(k)) && _file!.Triggers.Contains(Ask(DoorOfKey(k))))));
        }

        private bool LiveRequest(int d) { foreach (var kv in _file!.StopVars) if (kv.Value == d && Raw(kv.Key) > 0.5) return true; return false; }
        /// <summary>The passengers' button at a door.</summary>
        private static string Ask(int d) => d >= 1 && d <= OmsiBuses.DoorAsk.Length ? OmsiBuses.DoorAsk[d - 1] : "";

        private void FollowStop(long now)
        {
            if (_file != null && _file.StopVars.Count > 0)
            {
                foreach (var kv in _file.StopVars)
                    if (Raw(kv.Key) > 0.5) _askedBefore.Add(kv.Value);
                    else if (Math.Abs(Raw("Velocity")) > 15) _askedBefore.Remove(kv.Value);
                _askedBefore.RemoveWhere(d => !DoorShut(d));
            }
            if (!_stopOpen || _autoCheckAt != 0 || !FollowOn || Math.Abs(Raw("Velocity")) > 1) return;
            var doors = new List<int>();
            foreach (int n in RequestedExits()) { int d = DoorOfExit(n); if (d > 0 && !doors.Contains(d)) doors.Add(d); }
            if (_stopExits.Count == 0)      // the button was pressed without a request: all rear doors
                foreach (string k in AllRearKeys()) { int d = DoorOfKey(k); if (d > 0 && !doors.Contains(d)) doors.Add(d); }
            foreach (int d in doors)
            {
                if (_doorDone.Contains(d) || d > 3 || !DoorHasLeaf(d)) continue;
                if (!DoorShut(d))
                {
                    _doorDone.Add(d);
                    if (_doorPressed.Contains(d) && !_doorAsked.Contains(d)) _doorHand.Add(d); else { _doorSelf.Add(d); if (!_doorHand.Contains(d)) _doorAuto.Add(d); }
                    continue;
                }
                if (!_doorDue.TryGetValue(d, out long due))
                {
                    _doorDue[d] = now + (_doorPressed.Contains(d) ? 2500 : _doorHand.Contains(d) ? 0 : _doorAuto.Contains(d) && (_stopExits.Count == 0 || (_askedBefore.Contains(d) && !LiveRequest(d))) ? 500 : 1900);
                    continue;
                }
                if (now < due) continue;
                string ask = Ask(d);
                bool canAsk = !_doorAsked.Contains(d) && ask.Length > 0 && _file!.Triggers.Contains(ask) && (StopSwitchOn || !StopBrakeLive);
                // nobody asked, and this bus is known to open its rear doors by itself: ask for them first
                bool askFirst = canAsk && !_doorHand.Contains(d) && (_doorAuto.Contains(d) || (_rearAuto == true && _stopExits.Count == 0));
                string key = RearKey(d);
                for (int e = d - 1; e > 0 && !HasKey(key); e--) key = RearKey(e);
                if (!_doorPressed.Contains(d) && !askFirst)
                {
                    _doorPressed.Add(d); _doorDue[d] = now + 2500;
                    if (DoorOfKey(key) != d && (_doorPressed.Contains(DoorOfKey(key))               // one key for both, pressed already
                                                || (_mapKeys.Contains(key) && _keyLeaves.TryGetValue(key, out var kl) && !kl.Contains(2 * d) && !kl.Contains(2 * d + 1)))) continue;   // or another door's
                    if (!_stopKeys.Contains(key)) _stopKeys.Add(key);
                    Log.Write("OMSI: bus stop - door " + (d + 1) + " did not open by itself, pressing " + key);
                    DoorKey(key, now, watch: false);
                    continue;
                }
                if (canAsk)
                {
                    _doorAsked.Add(d); _doorDue[d] = now + 2500;
                    Log.Write("OMSI: bus stop - door " + (d + 1) + " has no key, asking for it like a passenger");
                    Press(ask);
                    continue;
                }
                _doorDone.Add(d);
            }
        }

        /// <summary>The doors opened, let everybody off and shut by themselves again: the button only takes the stop brake off.</summary>
        private bool FollowServed(long now)
        {
            if (!FollowOn || !_stopOpen || !StopSwitchOn || _autoCheckAt != 0) return false;
            bool opened = _rearAuto == true || _doorSelf.Count > 0;
            if (!opened || _doorDone.Count == 0) return false;
            for (int d = 1; d < 4; d++) if (!DoorShut(d)) return false;
            foreach (int n in RequestedExits()) if (DoorOfExit(n) > 0) return false;      // somebody else wants to get off
            _stopOpen = false; _brakeByUs = false; _stopReleaseUntil = 0; _rearCheckAt = 0;
            BrakeOff(now);
            Log.Write("OMSI: bus stop - the doors have shut by themselves, releasing the stop brake");
            return true;
        }

        /// <summary>Closing on a bus where some of the doors opened by themselves: the others with their keys, those with the stop brake.</summary>
        private bool FollowClose(long now)
        {
            if (!FollowOn || _doorSelf.Count == 0) return false;
            var keys = new List<string>();
            foreach (int d in _doorPressed)
                if (!_doorSelf.Contains(d) && !DoorShut(d)) foreach (string k in _stopKeys) if (DoorOfKey(k) == d && !keys.Contains(k)) keys.Add(k);
            if (keys.Count == 0 && _rearAuto == true) return false;      // all of them did: as before
            int step = 0;
            foreach (string k in keys) DoorKey(k, now + 60 * step++, watch: false);
            long after = Math.Max(now + 60 * step, FrontToo(now));
            if (StopSwitchOn && StopBrakeLive) BrakeOff(after);
            _stopOpen = false; _rearCheckAt = 0; _brakeByUs = false; _stopReleaseUntil = 0; _closeCheckAt = 0;
            Log.Write("OMSI: bus stop - closing " + (keys.Count > 0 ? string.Join(", ", keys) + ", " : "") + "the others close by themselves");
            return true;
        }
    }
}
