-- OpenStalk Bridge for BeamNG.drive (GPL-3.0) - https://github.com/ageldev/OpenStalkBridge
-- Runs in the car the player drives. Sends the car's state to the OpenStalk Bridge app (UDP 127.0.0.1:4445)
-- and carries out the app's commands (UDP 4446): turn signals, hazard, lights, high beam flash, fog, horn, light bar and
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
  -- the previous car (after a reset or a car change) may still hold the port for a moment
  pcall(function() u:setoption("reuseaddr", true) end)
  local ok, e = u:setsockname(HOST, PORT_CMD)
  if not ok then
    say("cannot listen on port " .. PORT_CMD .. " (" .. tostring(e) .. "), trying again")
    pcall(function() u:close() end)
    openRetry = now() + 2
    return
  end
  sock = u
  say("connected for " .. tostring(name))
  -- one-time report for the retarder support (trucks). BeamNG trucks call it a compression (engine) brake.
  local ok, err = pcall(function()
    local found = {}
    for k, v in pairs(electrics.values or {}) do
      if type(k) == "string" then
        local lk = string.lower(k)
        if string.find(lk, "retard") or string.find(lk, "compression") or string.find(lk, "enginebrake") or string.find(lk, "exhaustbrake") then
          found[#found + 1] = "electrics." .. k .. "=" .. tostring(v)
        end
      end
    end
    for _, cname in ipairs({ "compressionBrake", "retarder", "exhaustBrake", "engineBrake" }) do
      local c = nil
      pcall(function() c = controller.getController(cname) end)
      if type(c) == "table" then
        local fns = {}
        for fk, fv in pairs(c) do fns[#fns + 1] = tostring(fk) .. (type(fv) == "function" and "()" or "=" .. tostring(fv)) end
        table.sort(fns)
        found[#found + 1] = "controller " .. cname .. ": " .. table.concat(fns, ", ")
      end
    end
    say("retarder: " .. (#found > 0 and table.concat(found, " | ") or "none"))
  end)
  if not ok then say("retarder report failed: " .. tostring(err)) end
  local okf, found = pcall(findBrakeCtl)
  rt = okf and found or nil
  say("retarder control: " .. (rt and (rt.kind .. " " .. rt.setLevel .. "/" .. rt.toggle .. " via " .. tostring(rt.prefix)) or "none"))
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

-- ---------------------------------------------------------------- retarder / engine brake (trucks)
-- BeamNG trucks have a retarder and / or a compression (engine) brake: a controller with a "set...Level" and a
-- "toggle...State" function, and electrics "<prefix>_isEnabled" / "<prefix>_levelIndex". Found once per car.
local rt = nil   -- { ctl, setLevel, toggle, prefix, kind }

local function findBrakeCtl()
  local cands = {}
  pcall(function()
    for _, c in pairs(controller.getAllControllers and controller.getAllControllers() or {}) do cands[#cands + 1] = c end
  end)
  pcall(function() local c = controller.getController("compressionBrake"); if c then cands[#cands + 1] = c end end)
  local best = nil
  for _, c in ipairs(cands) do
    if type(c) == "table" then
      local setL, tog, kind = nil, nil, nil
      for k, f in pairs(c) do
        if type(f) == "function" and type(k) == "string" then
          if string.find(k, "^set%a*Level$") and (string.find(k, "etarder") or string.find(k, "ompressionBrake")) then setL = k end
          if string.find(k, "^toggle%a*State$") and (string.find(k, "etarder") or string.find(k, "ompressionBrake")) then tog = k end
          if string.find(k, "etarder") then kind = "retarder" elseif string.find(k, "ompressionBrake") and not kind then kind = "compressionBrake" end
        end
      end
      if setL and tog then
        local cand = { ctl = c, setLevel = setL, toggle = tog, kind = kind }
        if kind == "retarder" or not best then best = cand end   -- a real retarder wins over the engine brake
      end
    end
  end
  if not best then return nil end
  -- matching electrics prefix: "retarder" or "<engine>_compressionBrake"
  for k, _ in pairs(electrics.values or {}) do
    if type(k) == "string" then
      local p = string.match(k, "^(.-)_isEnabled$")
      if p and ((best.kind == "retarder" and string.find(p, "retarder")) or (best.kind ~= "retarder" and string.find(p, "ompressionBrake"))) then best.prefix = p end
    end
  end
  return best
end

local function rtState()
  if not rt or not rt.prefix then return 0 end
  local ev = electrics.values
  local on = ev[rt.prefix .. "_isEnabled"]
  if not (on == true or (tonumber(on) or 0) > 0) then return 0 end
  return math.floor((tonumber(ev[rt.prefix .. "_levelIndex"]) or 1) + 0.5)
end

local function rtCall(fn, ...)
  local f = rt and rt.ctl[fn]
  if type(f) ~= "function" then return end
  local ok, e = pcall(f, ...)
  if not ok then say("retarder " .. fn .. " failed: " .. tostring(e)) end
end

local function rtSet(level)
  if not rt then return end
  local cur = rtState()
  if level <= 0 then
    if cur > 0 then rtCall(rt.toggle) end
    return
  end
  rtCall(rt.setLevel, level)
  if cur == 0 then rtCall(rt.toggle) end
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
  elseif key == "LS" then call("setLightsState", tonumber(val) or 0)
  elseif key == "HBT" then call("toggle_highbeams")
  elseif key == "FL" then call("light_flash_highbeams", on)
  elseif key == "FOGT" then call("toggle_fog_lights")
  elseif key == "HORN" then call("horn", on)
  elseif key == "LB" then
    -- light bar / beacon: 0 = off, 1 = lights, 2 = lights + siren
    call("set_lightbar_signal", tonumber(val) or 0)
  elseif key == "RT" then rtSet(tonumber(val) or 0)          -- retarder / engine brake stage, 0 = off
  elseif key == "RTU" then rtSet(rtState() + 1)
  elseif key == "RTD" then rtSet(math.max(0, rtState() - 1))
  elseif key == "G" then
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
    "L=" .. b(ev.signal_left_input), "R=" .. b(ev.signal_right_input),
    "Ll=" .. b(ev.signal_L), "Rl=" .. b(ev.signal_R),
    "hz=" .. b(ev.hazard_enabled),
    "ls=" .. tostring(math.floor((tonumber(ev.lights_state) or 0) + 0.5)),
    "fog=" .. b(ev.fog),
    "lb=" .. tostring(math.floor((tonumber(ev.lightbar) or 0) + 0.5)),
    "pb=" .. b((tonumber(ev.parkingbrake) or 0) > 0.5),
    "g=" .. gearLetter(),
    "spd=" .. string.format("%.2f", tonumber(ev.wheelspeed) or tonumber(ev.airspeed) or 0),
    "eng=" .. b(ev.engineRunning),
    "rt=" .. tostring(rtState()),
    "rth=" .. (rt and "1" or "0"),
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
local function onReset() gearTarget = nil end

M.updateGFX = updateGFX
M.onExtensionUnloaded = onExtensionUnloaded
M.onReset = onReset
M.setPlayer = setPlayer

return M
