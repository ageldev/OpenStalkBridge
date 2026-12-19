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

local function onUpdate(dtReal)
  timer = timer + (dtReal or 0)
  if timer < 1 then return end
  timer = 0
  local id = -1
  pcall(function() id = be:getPlayerVehicleID(0) end)
  if lastId and lastId ~= id and lastId >= 0 then tell(be:getObjectByID(lastId), false) end
  if id and id >= 0 then tell(be:getObjectByID(id), true) end   -- again every second: covers resets and reloads
  lastId = id
end

M.onUpdate = onUpdate
return M
