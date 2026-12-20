-- OpenStalk Bridge (GPL-3.0) - game side helper.
-- The car's own "player seated" flag can drop while the player is still driving, which cut the connection.
-- The game itself knows the player's car for sure, so this tells every car once a second whether it is the one.

local M = {}
local timer, lastId = 0, nil

local function tell(veh, isPlayer)
  if not veh then return end
  pcall(function()
    veh:queueLuaCommand("local e = rawget(_G, 'openstalkBridge') or (extensions and extensions.openstalkBridge); if e and e.setPlayer then e.setPlayer(" .. tostring(isPlayer) .. ") end")
  end)
end

-- The car's model year (from BeamNG's vehicle info, "Years"), so the app can leave the 3-blink lane change
-- signal out on cars older than the feature. Looked up once per car.
local yearOf = {}

local function yearsFrom(t)
  if type(t) ~= "table" then return nil end
  local y = t.Years or t.years
  if type(y) == "table" then return tonumber(y.min) or tonumber(y[1]), tonumber(y.max) or tonumber(y[2]) end
  if tonumber(y) then return tonumber(y), tonumber(y) end
  return nil
end

local function carYear(id)
  if yearOf[id] ~= nil then return yearOf[id] end
  local year = 0
  pcall(function()
    local d = core_vehicles and core_vehicles.getCurrentVehicleDetails and core_vehicles.getCurrentVehicleDetails()
    if type(d) ~= "table" then return end
    local lo, hi = yearsFrom(d.configs)
    if not lo then lo, hi = yearsFrom(d.model) end
    if lo then year = math.floor(hi or lo) end    -- the newest year of the configuration
    log("I", "OPENSTALK", "OPENSTALK car year: " .. tostring(year) .. " (" .. tostring(lo) .. "-" .. tostring(hi) .. ")")
  end)
  yearOf[id] = year
  return year
end

local function tellYear(veh, year)
  if not veh then return end
  pcall(function()
    veh:queueLuaCommand("local e = rawget(_G, 'openstalkBridge') or (extensions and extensions.openstalkBridge); if e and e.setYear then e.setYear(" .. tostring(year) .. ") end")
  end)
end

local function onUpdate(dtReal)
  timer = timer + (dtReal or 0)
  if timer < 1 then return end
  timer = 0
  local id = -1
  pcall(function() id = be:getPlayerVehicleID(0) end)
  if lastId and lastId ~= id and lastId >= 0 then tell(be:getObjectByID(lastId), false) end
  if id and id >= 0 then
    local veh = be:getObjectByID(id)
    tell(veh, true)   -- again every second: covers resets and reloads
    tellYear(veh, carYear(id))
  end
  lastId = id
end

-- a different car can be spawned under the same id
local function onVehicleReplaced(id) yearOf[id] = nil end
local function onVehicleSpawned(id) yearOf[id] = nil end
local function onVehicleDestroyed(id) yearOf[id] = nil end

M.onUpdate = onUpdate
M.onVehicleReplaced = onVehicleReplaced
M.onVehicleSpawned = onVehicleSpawned
M.onVehicleDestroyed = onVehicleDestroyed
return M
