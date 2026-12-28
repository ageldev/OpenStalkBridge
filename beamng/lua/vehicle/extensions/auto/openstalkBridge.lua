-- OpenStalk Bridge for BeamNG.drive (GPL-3.0) - https://github.com/ageldev/OpenStalkBridge
-- Runs in the car the player drives. Sends the car's state to the OpenStalk Bridge app (UDP 127.0.0.1:4445)
-- and carries out the app's commands, which come back to the same socket: turn signals, hazard, lights, high beam flash, fog, horn, light bar and
-- the P / R / N / D selector are set directly, so the car always matches the stalk.

local M = {}

local HOST, PORT_STATE, PORT_CMD = "127.0.0.1", 4445, 4446
local sock = nil           -- UDP socket, only while this is the player's car
local gearTimer = 0
local gearTarget, gearSteps, gearInv, gearLastPos = nil, 0, 1, nil
local name = nil
local openRetry = 0        -- real time of the next socket try after a failure
local lastSend = 0
local errLogged = {}

local function say(msg) log("I", "OPENSTALK", "OPENSTALK " .. msg) end

local function getSocketLib()
  local g = rawget(_G, "socket")
  if type(g) == "table" and g.udp then return g end
  for _, n in ipairs({ "socket", "socket.socket", "libs/luasocket/socket.socket" }) do
    local ok, s = pcall(require, n)
    if ok and type(s) == "table" and s.udp then return s end
  end
  return nil
end

-- Is this the player's car? The game side helper (lua/ge/extensions/openstalkBridgeGE.lua) says so once a second.
-- Without it, fall back to the car's own seat flag, but keep the car once it was the player's: that flag can
-- drop while the player is still driving (BeamNG 0.41), which used to cut the connection.
local playerFlag = nil      -- true / false from the game side helper, nil = not heard yet
local wasSeated = false
local function isPlayer()
  if playerFlag ~= nil then return playerFlag end
  if playerInfo and playerInfo.firstPlayerSeated then wasSeated = true end
  return wasSeated
end
local carYear = 0             -- model year from the game side helper (0 = unknown)
-- changes on every spawn / reset, so the app puts the car back into the stalk's gear (a new car starts in N)
local carSession = math.floor((os.clock() * 1000) % 100000) + 1
local function setYear(y) carYear = tonumber(y) or 0 end
-- the display name from the game side helper ("Gavril D-Series" instead of the folder name "pickup")
local function setName(n) if type(n) == "string" and n ~= "" then name = n end end

local function setPlayer(v)
  if playerFlag ~= v then say("player car: " .. tostring(v)) end
  playerFlag = v and true or false
end

-- real time in seconds: keeps running while the game is paused or in slow motion (dt does not)
local hp = nil
pcall(function() hp = HighPerfTimer() end)   -- BeamNG's wall clock timer (ms)
local function now()
  if hp then
    local ok, ms = pcall(function() return hp:stop() end)
    if ok and type(ms) == "number" then return ms / 1000 end
  end
  return (os and os.clock) and os.clock() or 0
end

local function openSocket()
  if sock or now() < openRetry then return end
  local lib = getSocketLib()
  if not lib then say("no UDP socket library - cannot talk to the app"); openRetry = now() + 30 return end
  local u = lib.udp()
  u:settimeout(0)
  -- a free port of its own: the app answers to the port the state comes from, so a hidden car
  -- (the walking-mode unicycle, a car left behind) can never catch the commands meant for this one
  local ok, e = u:setsockname(HOST, 0)
  if not ok then
    say("cannot open a UDP socket (" .. tostring(e) .. "), trying again")
    pcall(function() u:close() end)
    openRetry = now() + 2
    return
  end
  sock = u
  local _, port = pcall(function() local _, p = u:getsockname(); return p end)
  say("connected for " .. tostring(name) .. " (UDP " .. tostring(port) .. ")")
end

-- an error in one part must never stop the state messages (the app would see BeamNG as disconnected)
local function safe(tag, f, ...)
  local ok, e = pcall(f, ...)
  if not ok and not errLogged[tag] then errLogged[tag] = true; say(tag .. " error: " .. tostring(e)) end
end

local function closeSocket()
  if sock then pcall(function() sock:close() end) end
  sock = nil
end

local function carName()
  local ok, n = pcall(function()
    local info = v and v.data and v.data.information
    if info then
      local b = type(info.brand) == "string" and info.brand or ""
      local nm = type(info.name) == "string" and info.name or (type(info.Name) == "string" and info.Name or "")
      if nm ~= "" then return (b ~= "" and (b .. " ") or "") .. nm end
    end
    local dir = v and v.vehicleDirectory or ""
    return (string.match(dir, "/vehicles/([^/]+)/") or dir)
  end)
  return (ok and n) or ""
end

-- ---------------------------------------------------------------- gear selector (P R N D)
local ORDER = { P = 1, R = 2, N = 3, D = 4 }

local function gearLetter()
  local ev = electrics.values
  local g = ev.gear
  if type(g) == "string" and g ~= "" then return string.upper(string.sub(g, 1, 1)) end
  local gi = tonumber(ev.gearIndex) or 0
  if gi < 0 then return "R" elseif gi == 0 then return "N" else return "D" end
end

-- Manual (and sequential) gearboxes have no P / R / N / D selector: the stalk leaves their gears alone and the
-- app shows the gear number instead of the selector.
local manualBox = nil
local function isManual()
  if manualBox ~= nil then return manualBox end
  local man, kind = false, "?"
  pcall(function()
    local gbs = powertrain and powertrain.getDevicesByCategory and powertrain.getDevicesByCategory("gearbox")
    local gb = gbs and gbs[1]
    if gb and type(gb.type) == "string" then
      kind = gb.type
      local t = string.lower(gb.type)
      man = string.find(t, "manual", 1, true) ~= nil or string.find(t, "sequential", 1, true) ~= nil
    end
  end)
  manualBox = man
  say("gearbox: " .. tostring(kind) .. (man and " (manual: no P R N D)" or ""))
  return man
end

-- the gear the car shows, for manual cars (1, 2, ... N, R)
local function gearText()
  local ev = electrics.values
  local g = ev.gear
  if type(g) == "string" and g ~= "" then return string.upper(g) end
  local gi = tonumber(ev.gearIndex) or 0
  if gi < 0 then return "R" elseif gi == 0 then return "N" else return tostring(math.floor(gi)) end
end

local function gearPos(l) return ORDER[l] or 5 end   -- S, L, 1, 2, M ... sit after D

local function shift(towardsD)
  local mc = controller and controller.mainController
  if not mc then return end
  local up = (towardsD and gearInv == 1) or (not towardsD and gearInv == -1)
  if up then pcall(mc.shiftUpOnDown); pcall(mc.shiftUpOnUp)
  else pcall(mc.shiftDownOnDown); pcall(mc.shiftDownOnUp) end
end

local function gearTick(dt)
  if not gearTarget then return end
  gearTimer = gearTimer + dt
  if gearTimer < 0.22 then return end
  gearTimer = 0
  local cur = gearPos(gearLetter())
  local want = gearPos(gearTarget)
  if cur == want then gearTarget = nil return end
  -- learn which way "shift up" goes in this car: if the last step moved away from the target, flip
  if gearLastPos and gearLastPos ~= cur and math.abs(want - cur) > math.abs(want - gearLastPos) then
    gearInv = -gearInv
  end
  if gearSteps >= 10 then
    say("gear: could not reach " .. gearTarget .. " (now " .. gearLetter() .. ")")
    gearTarget = nil
    return
  end
  gearLastPos = cur
  gearSteps = gearSteps + 1
  shift(want > cur)
end

-- ---------------------------------------------------------------- commands from the app
local function call(fn, ...)
  local f = electrics[fn]
  if type(f) ~= "function" then return false end
  local ok, e = pcall(f, ...)
  if not ok then say(fn .. " failed: " .. tostring(e)) end
  return ok
end

-- ---------------------------------------------------------------- headlight flash
-- With the high beam already on, a flash shows nothing in BeamNG, so the flash dips to low beam for its length
-- (as many real cars do). The app keeps seeing "high" during the dip, so it does not fight the ring.
local flashDip = false

local function flash(on)
  local ls = math.floor((tonumber(electrics.values.lights_state) or 0) + 0.5)
  if on then
    if ls >= 2 then flashDip = true; call("setLightsState", 1)
    else call("light_flash_highbeams", true) end
  else
    if flashDip then flashDip = false; call("setLightsState", 2)
    else call("light_flash_highbeams", false) end
  end
end

-- ---------------------------------------------------------------- cruise control (BeamNG's own cruise control)
-- on / off (on = hold the current speed), resume the last set speed, +/- 5 km/h
local CC_STEP = 5 / 3.6
local ccLast = nil          -- last set speed (m/s), for resume
local ccReported = false

local ccMod, ccTried = nil, false
local function ccModule()
  if ccMod then return ccMod end
  if ccTried then return nil end
  ccTried = true
  local m = extensions and rawget(extensions, "cruiseControl") or nil
  if type(m) ~= "table" then m = rawget(_G, "cruiseControl") end
  if type(m) ~= "table" and extensions and extensions.load then
    pcall(extensions.load, "cruiseControl")
    m = rawget(extensions, "cruiseControl") or rawget(_G, "cruiseControl")
  end
  if type(m) ~= "table" then
    pcall(function() m = extensions.cruiseControl end)
  end
  if not ccReported then
    ccReported = true
    if type(m) == "table" then
      local fns = {}
      for k, v in pairs(m) do if type(v) == "function" then fns[#fns + 1] = k end end
      table.sort(fns)
      say("cruise control: " .. table.concat(fns, ", "))
    else
      say("cruise control: not available")
    end
  end
  ccMod = type(m) == "table" and m or nil
  return ccMod
end

local function ccState()
  local m = ccModule()
  if not m then return false, 0 end
  local ok, c = pcall(function() return m.getConfiguration and m.getConfiguration() end)
  if ok and type(c) == "table" then
    local on = c.isEnabled == true
    return on, tonumber(c.targetSpeed) or 0
  end
  return false, 0
end

local function ccCall(fn, ...)
  local m = ccModule()
  if not m or type(m[fn]) ~= "function" then say("cruise control: no " .. fn); return false end
  local ok, e = pcall(m[fn], ...)
  if not ok then say("cruise control " .. fn .. " failed: " .. tostring(e)) end
  return ok
end

local function ccSet(speed)
  ccCall("setSpeed", speed)
  ccCall("setEnabled", true)
  ccLast = speed
end

local function cruise(cmd)
  if not ccMod then ccTried = false end
  local on, target = ccState()
  if cmd == "CCT" then
    if on then ccLast = target; ccCall("setEnabled", false)
    else
      local v = tonumber(electrics.values.wheelspeed) or tonumber(electrics.values.airspeed) or 0
      if not ccCall("holdCurrentSpeed") then ccSet(v) else ccCall("setEnabled", true) end
      local _, t2 = ccState(); ccLast = (t2 and t2 > 0) and t2 or v
    end
  elseif cmd == "CCR" then
    if not on and ccLast and ccLast > 0 then ccSet(ccLast) end
  elseif cmd == "CCI" or cmd == "CCD" then
    if not on then return end
    local nv = math.max(0, target + (cmd == "CCI" and CC_STEP or -CC_STEP))
    if not ccCall("changeSpeed", cmd == "CCI" and CC_STEP or -CC_STEP) then ccCall("setSpeed", nv) end
    ccLast = nv
  end
end

local function handle(cmd)
  local key, val = string.match(cmd, "^(%a+)=?(.*)$")
  if not key then return end
  local on = (val == "1")
  if key == "L" then
    if on then call("set_left_signal", true)
    elseif not call("set_left_signal", false) then call("stop_turn_signal") end
  elseif key == "R" then
    if on then call("set_right_signal", true)
    elseif not call("set_right_signal", false) then call("stop_turn_signal") end
  elseif key == "HZ" then call("set_warn_signal", on)
  elseif key == "HZT" then call("toggle_warn_signal")
  elseif key == "LS" then flashDip = false; call("setLightsState", tonumber(val) or 0)
  elseif key == "HBT" then call("toggle_highbeams")
  elseif key == "FL" then flash(on)
  elseif key == "CCT" or key == "CCR" or key == "CCI" or key == "CCD" then cruise(key)
  elseif key == "FOGT" then call("toggle_fog_lights")
  elseif key == "HORN" then call("horn", on)
  elseif key == "LB" then
    -- light bar / beacon: 0 = off, 1 = lights, 2 = lights + siren
    call("set_lightbar_signal", tonumber(val) or 0)
  elseif key == "G" then
    if isManual() then return end   -- no selector to move: the driver shifts himself
    gearTarget, gearSteps, gearLastPos, gearTimer = string.upper(val), 0, nil, 1
  end
end

local function receive()
  if not sock then return end
  for _ = 1, 20 do
    local data = sock:receive()
    if not data then break end
    for cmd in string.gmatch(data, "[^;]+") do handle(cmd) end
  end
end

-- ---------------------------------------------------------------- state to the app
local function b(x) return (x and x ~= 0 and x ~= false) and "1" or "0" end

local function sendState()
  if not sock then return end
  local ev = electrics.values
  local msg = table.concat({
    "OSB1",
    "name=" .. string.gsub(name or "", "[;=]", " "),
    "yr=" .. tostring(carYear),
    "vs=" .. tostring(carSession),
    "L=" .. b(ev.signal_left_input), "R=" .. b(ev.signal_right_input),
    "Ll=" .. b(ev.signal_L), "Rl=" .. b(ev.signal_R),
    "hz=" .. b(ev.hazard_enabled),
    "ls=" .. (flashDip and "2" or tostring(math.floor((tonumber(ev.lights_state) or 0) + 0.5))),
    "cc=" .. string.format("%.2f", (function() local on, tg = ccState(); return on and tg or 0 end)()),
    "fog=" .. b(ev.fog),
    "lb=" .. tostring(math.floor((tonumber(ev.lightbar) or 0) + 0.5)),
    "pb=" .. b((tonumber(ev.parkingbrake) or 0) > 0.5),
    "g=" .. gearLetter(),
    "man=" .. (isManual() and "1" or "0"),
    "gx=" .. string.gsub(gearText(), "[;=]", ""),
    "spd=" .. string.format("%.2f", tonumber(ev.wheelspeed) or tonumber(ev.airspeed) or 0),
    "eng=" .. b(ev.engineRunning),
  }, ";")
  pcall(function() sock:sendto(msg, HOST, PORT_STATE) end)
end

local function updateGFX(dt)
  if not isPlayer() then
    if sock then closeSocket() end
    return
  end
  if not sock then
    name = name or carName()
    openSocket()
    if not sock then return end
  end
  -- state first, on real time, so pauses and errors elsewhere do not cut the connection
  local t = now()
  if t - lastSend >= 0.05 or t < lastSend then
    lastSend = t
    safe("state", sendState)
  end
  safe("command", receive)
  safe("gear", gearTick, dt)
end

local function onExtensionUnloaded() closeSocket() end
-- car reset (R) or reload: start clean, the selector move in progress is dropped
local function onReset() gearTarget = nil; carSession = carSession % 1000000 + 1 end

M.updateGFX = updateGFX
M.onExtensionUnloaded = onExtensionUnloaded
M.onReset = onReset
M.setPlayer = setPlayer
M.setYear = setYear
M.setName = setName

return M
