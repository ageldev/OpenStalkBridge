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

-- The car's display name ("Gavril D-Series"), from the same vehicle info. The car side only knows its folder
-- name ("pickup", "etk800"), which looked like code on the dashboard. Looked up once per car.
local nameOf = {}

local function str(x) return type(x) == "string" and x or "" end

local function carName(id)
  if nameOf[id] ~= nil then return nameOf[id] end
  local name = ""
  pcall(function()
    local d = core_vehicles and core_vehicles.getCurrentVehicleDetails and core_vehicles.getCurrentVehicleDetails()
    if type(d) ~= "table" then return end
    local m = type(d.model) == "table" and d.model or {}
    local brand, model = str(m.Brand), str(m.Name)
    if model == "" and type(d.configs) == "table" then model = str(d.configs.Name) end
    if brand ~= "" and model ~= "" and string.sub(model, 1, #brand) ~= brand then name = brand .. " " .. model
    else name = model ~= "" and model or brand end
  end)
  nameOf[id] = name
  return name
end

local function tellName(veh, name)
  if not veh or name == "" then return end
  pcall(function()
    veh:queueLuaCommand("local e = rawget(_G, 'openstalkBridge') or (extensions and extensions.openstalkBridge); if e and e.setName then e.setName(" .. string.format("%q", name) .. ") end")
  end)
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
    tellName(veh, carName(id))
  end
  lastId = id
end

-- a different car can be spawned under the same id
local function onVehicleReplaced(id) yearOf[id] = nil; nameOf[id] = nil end
local function onVehicleSpawned(id) yearOf[id] = nil; nameOf[id] = nil end
local function onVehicleDestroyed(id) yearOf[id] = nil; nameOf[id] = nil end

M.onUpdate = onUpdate
M.onVehicleReplaced = onVehicleReplaced
M.onVehicleSpawned = onVehicleSpawned
M.onVehicleDestroyed = onVehicleDestroyed
return M
