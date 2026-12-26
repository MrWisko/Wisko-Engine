-- Wisko's generated API (Lua & GUI Expansion V1).
--
-- Trusted setup code, run once per Lua runtime by the sandbox prelude (LuaSandbox.Prelude), after the gameplay prelude.
-- It gets the prelude's helpers and a description of every C# member the binder bound (LuaApiBinder.PushSpec), builds
-- the Lua side of each (a small wrapper around hostApi(index, ...) that raises the host's refusal at the script's line),
-- defines the value types that are faster in Lua than through the host (Vector2, Vector4, Quaternion, Matrix4, Color,
-- Dim2) and the math additions, and returns:
--   extendEnvironment(env, wrapObject, wrapElement) -> elementMember, objectMember
--     adds the API globals to one script's environment; the two functions resolve GuiElement / ScriptObject members the
--     sandbox itself does not have (key, elementType / id) for that script's wrappers;
--   exports: what the host keeps references to (value metatables, handle metatables, weak tables).
--
-- Rules, as for the rest of the sandbox: values scripts get are their own (every value type is a fresh table; module
-- tables are locked and shared), wrong arguments are errors at the script's line, and nothing here ever calls a
-- script's function except where the API documents it.

local internals, spec = ...
local hostApi, FAIL = internals.hostApi, internals.fail
local vectorParts, newVector3, isFinite, invalidMember = internals.vectorParts, internals.newVector3, internals.isFinite, internals.invalidMember
local newConnection, objectIds, elementIds = internals.newConnection, internals.objectIds, internals.elementIds

local error, type, select, next, ipairs, tostring, tonumber = error, type, select, next, ipairs, tostring, tonumber
local setmetatable, getmetatable, rawequal, rawget, rawset, rawlen = setmetatable, getmetatable, rawequal, rawget, rawset, rawlen
local floor, sqrt, abs, min, max, huge = math.floor, math.sqrt, math.abs, math.min, math.max, math.huge
local sin, cos, atan, asin, acos, pi = math.sin, math.cos, math.atan, math.asin, math.acos, math.pi
local format, sub, byte, upper, find, gmatch = string.format, string.sub, string.byte, string.upper, string.find, string.gmatch
local pack, unpack, concat = table.pack, table.unpack, table.concat
local mathType, sort = math.type, table.sort
local maxFloat = 3.4028234663852886e38
local degToRad, radToDeg = pi / 180, 180 / pi

-- ---------------------------------------------------------------------------------------------------------------------
-- Shared helpers

-- A locked library table: members are read-only, unknown members are errors.
-- The metatable of a read-only module table. Each script environment gets its own empty table with it (see
-- extendEnvironment), so rawset on a module changes only the script that did it, never another script's.
local function lockedMeta(name, members, values)
  return {
    __index = function(_, key)
      local member = members[key]
      if member ~= nil then
        return member
      end
      if values ~= nil then
        local value = values[key]
        if value ~= nil then
          return value()
        end
      end
      invalidMember(name, key)
    end,
    __newindex = function()
      error(name .. " is read-only", 2)
    end,
    __tostring = function()
      return name
    end,
    __metatable = name,
  }
end

local function isNumber(value)
  return type(value) == "number"
end

-- Level 3: the script that called the function that called this.
local function needNumber(functionName, position, value)
  if type(value) ~= "number" then
    error(format("%s expects a number as argument #%d, got a %s value", functionName, position, type(value)), 3)
  end
  return value
end

-- ---------------------------------------------------------------------------------------------------------------------
-- Vector2: plain tables {x, y} with arithmetic (as Vector3 values are).

local vector2Metatable
local function newVector2(x, y)
  return setmetatable({ x = x, y = y }, vector2Metatable)
end

local function vector2Parts(value)
  if type(value) ~= "table" then
    return nil
  end
  local x, y = rawget(value, "x"), rawget(value, "y")
  if type(x) == "number" and type(y) == "number" then
    return x, y
  end
  return nil
end

local function operand2(value, operation)
  local x, y = vector2Parts(value)
  if x == nil then
    error("attempt to perform arithmetic (" .. operation .. ") on a Vector2 and a " .. type(value) .. " value", 3)
  end
  return x, y
end

local function checkVector2(functionName, position, value)
  local x, y = vector2Parts(value)
  if x == nil then
    error(format("Vector2.%s expects a Vector2 as argument #%d (numbers x, y), got a %s value", functionName, position, type(value)), 3)
  end
  return x, y
end

local function setField(typeName, fields)
  return function(value, key, item)
    if not fields[key] then
      invalidMember(typeName, key)
    end
    if type(item) ~= "number" then
      error(typeName .. "." .. key .. " must be a number", 2)
    end
    rawset(value, key, item)
  end
end

vector2Metatable = {
  __index = function(_, key)
    invalidMember("Vector2", key)
  end,
  __newindex = setField("Vector2", { x = true, y = true }),
  __add = function(a, b)
    local ax, ay = operand2(a, "+")
    local bx, by = operand2(b, "+")
    return newVector2(ax + bx, ay + by)
  end,
  __sub = function(a, b)
    local ax, ay = operand2(a, "-")
    local bx, by = operand2(b, "-")
    return newVector2(ax - bx, ay - by)
  end,
  __mul = function(a, b)
    if type(a) == "number" then
      local x, y = operand2(b, "*")
      return newVector2(a * x, a * y)
    end
    local ax, ay = operand2(a, "*")
    if type(b) == "number" then
      return newVector2(ax * b, ay * b)
    end
    local bx, by = operand2(b, "*")
    return newVector2(ax * bx, ay * by)
  end,
  __div = function(a, b)
    local ax, ay = operand2(a, "/")
    if type(b) == "number" then
      return newVector2(ax / b, ay / b)
    end
    local bx, by = operand2(b, "/")
    return newVector2(ax / bx, ay / by)
  end,
  __unm = function(a)
    local x, y = operand2(a, "-")
    return newVector2(-x, -y)
  end,
  __eq = function(a, b)
    local ax, ay = vector2Parts(a)
    local bx, by = vector2Parts(b)
    return ax ~= nil and bx ~= nil and ax == bx and ay == by
  end,
  __tostring = function(v)
    return format("Vector2(%g, %g)", rawget(v, "x"), rawget(v, "y"))
  end,
  __metatable = "Vector2",
}

local vector2 = {
  new = function(x, y)
    if x == nil and y == nil then
      return newVector2(0, 0)
    end
    if type(x) ~= "number" or type(y) ~= "number" then
      error("Vector2.new expects two numbers (x, y), or none for (0, 0)", 2)
    end
    return newVector2(x, y)
  end,
  add = function(a, b)
    local ax, ay = checkVector2("add", 1, a)
    local bx, by = checkVector2("add", 2, b)
    return newVector2(ax + bx, ay + by)
  end,
  sub = function(a, b)
    local ax, ay = checkVector2("sub", 1, a)
    local bx, by = checkVector2("sub", 2, b)
    return newVector2(ax - bx, ay - by)
  end,
  mul = function(a, s)
    if type(a) == "number" then
      a, s = s, a
    end
    local x, y = checkVector2("mul", 1, a)
    needNumber("Vector2.mul", 2, s)
    return newVector2(x * s, y * s)
  end,
  dot = function(a, b)
    local ax, ay = checkVector2("dot", 1, a)
    local bx, by = checkVector2("dot", 2, b)
    return ax * bx + ay * by
  end,
  -- The z of the 3D cross product: positive when b is counter-clockwise from a.
  cross = function(a, b)
    local ax, ay = checkVector2("cross", 1, a)
    local bx, by = checkVector2("cross", 2, b)
    return ax * by - ay * bx
  end,
  magnitude = function(v)
    local x, y = checkVector2("magnitude", 1, v)
    return sqrt(x * x + y * y)
  end,
  sqrMagnitude = function(v)
    local x, y = checkVector2("sqrMagnitude", 1, v)
    return x * x + y * y
  end,
  normalize = function(v)
    local x, y = checkVector2("normalize", 1, v)
    local length = sqrt(x * x + y * y)
    if length < 1e-12 then
      return newVector2(0, 0)
    end
    return newVector2(x / length, y / length)
  end,
  distance = function(a, b)
    local ax, ay = checkVector2("distance", 1, a)
    local bx, by = checkVector2("distance", 2, b)
    local dx, dy = ax - bx, ay - by
    return sqrt(dx * dx + dy * dy)
  end,
  lerp = function(a, b, t)
    local ax, ay = checkVector2("lerp", 1, a)
    local bx, by = checkVector2("lerp", 2, b)
    needNumber("Vector2.lerp", 3, t)
    return newVector2(ax + (bx - ax) * t, ay + (by - ay) * t)
  end,
  -- Degrees from a to b, -180 to 180 (counter-clockwise positive, y up).
  angle = function(a, b)
    local ax, ay = checkVector2("angle", 1, a)
    local bx, by = checkVector2("angle", 2, b)
    return atan(ax * by - ay * bx, ax * bx + ay * by) * radToDeg
  end,
  rotate = function(v, degrees)
    local x, y = checkVector2("rotate", 1, v)
    needNumber("Vector2.rotate", 2, degrees)
    local r = degrees * degToRad
    local c, s = cos(r), sin(r)
    return newVector2(x * c - y * s, x * s + y * c)
  end,
  perpendicular = function(v)
    local x, y = checkVector2("perpendicular", 1, v)
    return newVector2(-y, x)
  end,
  fromAngle = function(degrees)
    needNumber("Vector2.fromAngle", 1, degrees)
    local r = degrees * degToRad
    return newVector2(cos(r), sin(r))
  end,
  min = function(a, b)
    local ax, ay = checkVector2("min", 1, a)
    local bx, by = checkVector2("min", 2, b)
    return newVector2(min(ax, bx), min(ay, by))
  end,
  max = function(a, b)
    local ax, ay = checkVector2("max", 1, a)
    local bx, by = checkVector2("max", 2, b)
    return newVector2(max(ax, bx), max(ay, by))
  end,
  clampMagnitude = function(v, maxLength)
    local x, y = checkVector2("clampMagnitude", 1, v)
    needNumber("Vector2.clampMagnitude", 2, maxLength)
    local length = sqrt(x * x + y * y)
    if length > maxLength and length > 0 then
      local s = maxLength / length
      return newVector2(x * s, y * s)
    end
    return newVector2(x, y)
  end,
  moveTowards = function(current, target, maxDelta)
    local cx, cy = checkVector2("moveTowards", 1, current)
    local tx, ty = checkVector2("moveTowards", 2, target)
    needNumber("Vector2.moveTowards", 3, maxDelta)
    local dx, dy = tx - cx, ty - cy
    local distance = sqrt(dx * dx + dy * dy)
    if distance <= maxDelta or distance == 0 then
      return newVector2(tx, ty)
    end
    return newVector2(cx + dx / distance * maxDelta, cy + dy / distance * maxDelta)
  end,
  reflect = function(v, normal)
    local x, y = checkVector2("reflect", 1, v)
    local nx, ny = checkVector2("reflect", 2, normal)
    local d = 2 * (x * nx + y * ny)
    return newVector2(x - d * nx, y - d * ny)
  end,
}
local vector2Constants = {
  zero = function() return newVector2(0, 0) end,
  one = function() return newVector2(1, 1) end,
  up = function() return newVector2(0, 1) end,
  down = function() return newVector2(0, -1) end,
  left = function() return newVector2(-1, 0) end,
  right = function() return newVector2(1, 0) end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Vector4

local vector4Metatable
local function newVector4(x, y, z, w)
  return setmetatable({ x = x, y = y, z = z, w = w }, vector4Metatable)
end

local function vector4Parts(value)
  if type(value) ~= "table" then
    return nil
  end
  local x, y, z, w = rawget(value, "x"), rawget(value, "y"), rawget(value, "z"), rawget(value, "w")
  if type(x) == "number" and type(y) == "number" and type(z) == "number" and type(w) == "number" then
    return x, y, z, w
  end
  return nil
end

local function operand4(value, operation)
  local x, y, z, w = vector4Parts(value)
  if x == nil then
    error("attempt to perform arithmetic (" .. operation .. ") on a Vector4 and a " .. type(value) .. " value", 3)
  end
  return x, y, z, w
end

local function checkVector4(functionName, position, value)
  local x, y, z, w = vector4Parts(value)
  if x == nil then
    error(format("Vector4.%s expects a Vector4 as argument #%d (numbers x, y, z, w), got a %s value", functionName, position, type(value)), 3)
  end
  return x, y, z, w
end

vector4Metatable = {
  __index = function(_, key)
    invalidMember("Vector4", key)
  end,
  __newindex = setField("Vector4", { x = true, y = true, z = true, w = true }),
  __add = function(a, b)
    local ax, ay, az, aw = operand4(a, "+")
    local bx, by, bz, bw = operand4(b, "+")
    return newVector4(ax + bx, ay + by, az + bz, aw + bw)
  end,
  __sub = function(a, b)
    local ax, ay, az, aw = operand4(a, "-")
    local bx, by, bz, bw = operand4(b, "-")
    return newVector4(ax - bx, ay - by, az - bz, aw - bw)
  end,
  __mul = function(a, b)
    if type(a) == "number" then
      local x, y, z, w = operand4(b, "*")
      return newVector4(a * x, a * y, a * z, a * w)
    end
    local ax, ay, az, aw = operand4(a, "*")
    if type(b) == "number" then
      return newVector4(ax * b, ay * b, az * b, aw * b)
    end
    local bx, by, bz, bw = operand4(b, "*")
    return newVector4(ax * bx, ay * by, az * bz, aw * bw)
  end,
  __div = function(a, b)
    local ax, ay, az, aw = operand4(a, "/")
    if type(b) == "number" then
      return newVector4(ax / b, ay / b, az / b, aw / b)
    end
    local bx, by, bz, bw = operand4(b, "/")
    return newVector4(ax / bx, ay / by, az / bz, aw / bw)
  end,
  __unm = function(a)
    local x, y, z, w = operand4(a, "-")
    return newVector4(-x, -y, -z, -w)
  end,
  __eq = function(a, b)
    local ax, ay, az, aw = vector4Parts(a)
    local bx, by, bz, bw = vector4Parts(b)
    return ax ~= nil and bx ~= nil and ax == bx and ay == by and az == bz and aw == bw
  end,
  __tostring = function(v)
    return format("Vector4(%g, %g, %g, %g)", rawget(v, "x"), rawget(v, "y"), rawget(v, "z"), rawget(v, "w"))
  end,
  __metatable = "Vector4",
}

local vector4 = {
  new = function(x, y, z, w)
    if x == nil and y == nil and z == nil and w == nil then
      return newVector4(0, 0, 0, 0)
    end
    if type(x) ~= "number" or type(y) ~= "number" or type(z) ~= "number" or type(w) ~= "number" then
      error("Vector4.new expects four numbers (x, y, z, w), or none for (0, 0, 0, 0)", 2)
    end
    return newVector4(x, y, z, w)
  end,
  dot = function(a, b)
    local ax, ay, az, aw = checkVector4("dot", 1, a)
    local bx, by, bz, bw = checkVector4("dot", 2, b)
    return ax * bx + ay * by + az * bz + aw * bw
  end,
  magnitude = function(v)
    local x, y, z, w = checkVector4("magnitude", 1, v)
    return sqrt(x * x + y * y + z * z + w * w)
  end,
  normalize = function(v)
    local x, y, z, w = checkVector4("normalize", 1, v)
    local length = sqrt(x * x + y * y + z * z + w * w)
    if length < 1e-12 then
      return newVector4(0, 0, 0, 0)
    end
    return newVector4(x / length, y / length, z / length, w / length)
  end,
  lerp = function(a, b, t)
    local ax, ay, az, aw = checkVector4("lerp", 1, a)
    local bx, by, bz, bw = checkVector4("lerp", 2, b)
    needNumber("Vector4.lerp", 3, t)
    return newVector4(ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t, aw + (bw - aw) * t)
  end,
  distance = function(a, b)
    local ax, ay, az, aw = checkVector4("distance", 1, a)
    local bx, by, bz, bw = checkVector4("distance", 2, b)
    local dx, dy, dz, dw = ax - bx, ay - by, az - bz, aw - bw
    return sqrt(dx * dx + dy * dy + dz * dz + dw * dw)
  end,
}
local vector4Constants = {
  zero = function() return newVector4(0, 0, 0, 0) end,
  one = function() return newVector4(1, 1, 1, 1) end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Quaternion (x, y, z, w). Euler angles are degrees in the engine's convention (the one object Rotation uses): the
-- orientation is a turn of Y about the vertical, then of -X about the right axis, then of -Z about the forward axis
-- (PhysicsMath.EulerDegreesToQuaternion), so Quaternion.fromEuler(object.Rotation) is the object's orientation.

local quaternionMetatable
local function newQuaternion(x, y, z, w)
  return setmetatable({ x = x, y = y, z = z, w = w }, quaternionMetatable)
end

local function checkQuaternion(functionName, position, value)
  local x, y, z, w = vector4Parts(value)
  if x == nil then
    error(format("Quaternion.%s expects a Quaternion as argument #%d (numbers x, y, z, w), got a %s value", functionName, position, type(value)), 3)
  end
  return x, y, z, w
end

local function checkVector3(functionName, position, value)
  local x, y, z = vectorParts(value)
  if x == nil then
    error(format("%s expects a Vector3 as argument #%d (numbers x, y, z), got a %s value", functionName, position, type(value)), 3)
  end
  return x, y, z
end

local function qmul(ax, ay, az, aw, bx, by, bz, bw)
  return aw * bx + ax * bw + ay * bz - az * by,
    aw * by - ax * bz + ay * bw + az * bx,
    aw * bz + ax * by - ay * bx + az * bw,
    aw * bw - ax * bx - ay * by - az * bz
end

local function qnormalize(x, y, z, w)
  local length = sqrt(x * x + y * y + z * z + w * w)
  if length < 1e-12 then
    return 0, 0, 0, 1
  end
  return x / length, y / length, z / length, w / length
end

-- v rotated by the unit quaternion.
local function qrotate(qx, qy, qz, qw, vx, vy, vz)
  local tx = 2 * (qy * vz - qz * vy)
  local ty = 2 * (qz * vx - qx * vz)
  local tz = 2 * (qx * vy - qy * vx)
  return vx + qw * tx + (qy * tz - qz * ty),
    vy + qw * ty + (qz * tx - qx * tz),
    vz + qw * tz + (qx * ty - qy * tx)
end

local function axisAngle(ax, ay, az, radians)
  local length = sqrt(ax * ax + ay * ay + az * az)
  if length < 1e-12 then
    return 0, 0, 0, 1
  end
  local s = sin(radians * 0.5) / length
  return ax * s, ay * s, az * s, cos(radians * 0.5)
end

local function fromEuler(xDegrees, yDegrees, zDegrees)
  local yx, yy, yz, yw = axisAngle(0, 1, 0, yDegrees * degToRad)
  local xx, xy, xz, xw = axisAngle(1, 0, 0, -xDegrees * degToRad)
  local zx, zy, zz, zw = axisAngle(0, 0, 1, -zDegrees * degToRad)
  local px, py, pz, pw = qmul(yx, yy, yz, yw, xx, xy, xz, xw)
  return qnormalize(qmul(px, py, pz, pw, zx, zy, zz, zw))
end

local function normalizeDegrees(degrees)
  degrees = degrees % 360
  if degrees > 180 then
    degrees = degrees - 360
  end
  return degrees
end

-- The Rotation (degrees, each in (-180, 180]) that draws with exactly this orientation (PhysicsMath.QuaternionToEulerDegrees).
local function toEuler(x, y, z, w)
  x, y, z, w = qnormalize(x, y, z, w)
  local xx, yy, zz = x * x, y * y, z * z
  local xy, xz, yz = x * y, x * z, y * z
  local wx, wy, wz = w * x, w * y, w * z
  local m00 = 1 - 2 * (yy + zz)
  local m02 = 2 * (xz + wy)
  local m10 = 2 * (xy + wz)
  local m11 = 1 - 2 * (xx + zz)
  local m12 = 2 * (yz - wx)
  local m20 = 2 * (xz - wy)
  local m22 = 1 - 2 * (xx + yy)
  local sinA = max(-1, min(1, -m12))
  local a, yAngle, c
  if abs(sinA) < 0.99999 then
    a = asin(sinA)
    yAngle = atan(m02, m22)
    c = atan(m10, m11)
  else
    a = sinA > 0 and pi * 0.5 or -pi * 0.5
    yAngle = atan(-m20, m00)
    c = 0
  end
  return normalizeDegrees(-a * radToDeg), normalizeDegrees(yAngle * radToDeg), normalizeDegrees(-c * radToDeg)
end

quaternionMetatable = {
  __index = function(_, key)
    invalidMember("Quaternion", key)
  end,
  __newindex = setField("Quaternion", { x = true, y = true, z = true, w = true }),
  -- q * q: both turns (the right one first); q * v: v turned.
  __mul = function(a, b)
    local ax, ay, az, aw = vector4Parts(a)
    if ax == nil then
      error("attempt to perform arithmetic (*) on a Quaternion and a " .. type(a) .. " value", 2)
    end
    local bx, by, bz, bw = vector4Parts(b)
    if bx ~= nil then
      return newQuaternion(qmul(ax, ay, az, aw, bx, by, bz, bw))
    end
    local vx, vy, vz = vectorParts(b)
    if vx == nil then
      error("a Quaternion can only be multiplied by a Quaternion or a Vector3, got a " .. type(b) .. " value", 2)
    end
    return newVector3(qrotate(ax, ay, az, aw, vx, vy, vz))
  end,
  __eq = function(a, b)
    local ax, ay, az, aw = vector4Parts(a)
    local bx, by, bz, bw = vector4Parts(b)
    return ax ~= nil and bx ~= nil and ax == bx and ay == by and az == bz and aw == bw
  end,
  __tostring = function(q)
    return format("Quaternion(%g, %g, %g, %g)", rawget(q, "x"), rawget(q, "y"), rawget(q, "z"), rawget(q, "w"))
  end,
  __metatable = "Quaternion",
}

local quaternion = {
  new = function(x, y, z, w)
    if x == nil and y == nil and z == nil and w == nil then
      return newQuaternion(0, 0, 0, 1)
    end
    if type(x) ~= "number" or type(y) ~= "number" or type(z) ~= "number" or type(w) ~= "number" then
      error("Quaternion.new expects four numbers (x, y, z, w), or none for the identity", 2)
    end
    return newQuaternion(x, y, z, w)
  end,
  fromEuler = function(x, y, z)
    if type(x) == "table" then
      x, y, z = checkVector3("Quaternion.fromEuler", 1, x)
    else
      needNumber("Quaternion.fromEuler", 1, x)
      needNumber("Quaternion.fromEuler", 2, y)
      needNumber("Quaternion.fromEuler", 3, z)
    end
    return newQuaternion(fromEuler(x, y, z))
  end,
  toEuler = function(q)
    local x, y, z, w = checkQuaternion("toEuler", 1, q)
    return newVector3(toEuler(x, y, z, w))
  end,
  fromAxisAngle = function(axis, degrees)
    local ax, ay, az = checkVector3("Quaternion.fromAxisAngle", 1, axis)
    needNumber("Quaternion.fromAxisAngle", 2, degrees)
    return newQuaternion(axisAngle(ax, ay, az, degrees * degToRad))
  end,
  -- The rotation whose forward (0, 0, -1, as objects' Forward) points along direction, with up as close to up as possible.
  lookRotation = function(direction, up)
    local fx, fy, fz = checkVector3("Quaternion.lookRotation", 1, direction)
    local ux, uy, uz = 0, 1, 0
    if up ~= nil then
      ux, uy, uz = checkVector3("Quaternion.lookRotation", 2, up)
    end
    local length = sqrt(fx * fx + fy * fy + fz * fz)
    if length < 1e-12 then
      return newQuaternion(0, 0, 0, 1)
    end
    -- Basis: back = -forward (+Z of the object), right = up x back, up' = back x right.
    local bx, by, bz = -fx / length, -fy / length, -fz / length
    local rx, ry, rz = uy * bz - uz * by, uz * bx - ux * bz, ux * by - uy * bx
    local rl = sqrt(rx * rx + ry * ry + rz * rz)
    if rl < 1e-9 then
      -- Looking straight along up: any right will do.
      rx, ry, rz = 1, 0, 0
      if abs(bx) > 0.9 then
        rx, ry, rz = 0, 0, 1
      end
      local d = rx * bx + ry * by + rz * bz
      rx, ry, rz = rx - bx * d, ry - by * d, rz - bz * d
      rl = sqrt(rx * rx + ry * ry + rz * rz)
    end
    rx, ry, rz = rx / rl, ry / rl, rz / rl
    local vx, vy, vz = by * rz - bz * ry, bz * rx - bx * rz, bx * ry - by * rx
    -- Rotation matrix columns (right, up', back) to a quaternion.
    local m00, m01, m02 = rx, vx, bx
    local m10, m11, m12 = ry, vy, by
    local m20, m21, m22 = rz, vz, bz
    local trace = m00 + m11 + m22
    local x, y, z, w
    if trace > 0 then
      local s = sqrt(trace + 1) * 2
      w, x, y, z = 0.25 * s, (m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s
    elseif m00 > m11 and m00 > m22 then
      local s = sqrt(1 + m00 - m11 - m22) * 2
      w, x, y, z = (m21 - m12) / s, 0.25 * s, (m01 + m10) / s, (m02 + m20) / s
    elseif m11 > m22 then
      local s = sqrt(1 + m11 - m00 - m22) * 2
      w, x, y, z = (m02 - m20) / s, (m01 + m10) / s, 0.25 * s, (m12 + m21) / s
    else
      local s = sqrt(1 + m22 - m00 - m11) * 2
      w, x, y, z = (m10 - m01) / s, (m02 + m20) / s, (m12 + m21) / s, 0.25 * s
    end
    return newQuaternion(qnormalize(x, y, z, w))
  end,
  mul = function(a, b)
    local ax, ay, az, aw = checkQuaternion("mul", 1, a)
    local bx, by, bz, bw = checkQuaternion("mul", 2, b)
    return newQuaternion(qmul(ax, ay, az, aw, bx, by, bz, bw))
  end,
  rotate = function(q, v)
    local qx, qy, qz, qw = checkQuaternion("rotate", 1, q)
    local vx, vy, vz = checkVector3("Quaternion.rotate", 2, v)
    return newVector3(qrotate(qx, qy, qz, qw, vx, vy, vz))
  end,
  inverse = function(q)
    local x, y, z, w = checkQuaternion("inverse", 1, q)
    local n = x * x + y * y + z * z + w * w
    if n < 1e-24 then
      return newQuaternion(0, 0, 0, 1)
    end
    return newQuaternion(-x / n, -y / n, -z / n, w / n)
  end,
  normalize = function(q)
    return newQuaternion(qnormalize(checkQuaternion("normalize", 1, q)))
  end,
  dot = function(a, b)
    local ax, ay, az, aw = checkQuaternion("dot", 1, a)
    local bx, by, bz, bw = checkQuaternion("dot", 2, b)
    return ax * bx + ay * by + az * bz + aw * bw
  end,
  -- Degrees between two orientations (0 to 180).
  angle = function(a, b)
    local ax, ay, az, aw = checkQuaternion("angle", 1, a)
    local bx, by, bz, bw = checkQuaternion("angle", 2, b)
    local d = abs(ax * bx + ay * by + az * bz + aw * bw)
    return 2 * acos(min(1, d)) * radToDeg
  end,
  slerp = function(a, b, t)
    local ax, ay, az, aw = checkQuaternion("slerp", 1, a)
    local bx, by, bz, bw = checkQuaternion("slerp", 2, b)
    needNumber("Quaternion.slerp", 3, t)
    local d = ax * bx + ay * by + az * bz + aw * bw
    if d < 0 then
      bx, by, bz, bw, d = -bx, -by, -bz, -bw, -d
    end
    if d > 0.9995 then
      return newQuaternion(qnormalize(ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t, aw + (bw - aw) * t))
    end
    local theta = acos(d)
    local s = sin(theta)
    local wa, wb = sin((1 - t) * theta) / s, sin(t * theta) / s
    return newQuaternion(ax * wa + bx * wb, ay * wa + by * wb, az * wa + bz * wb, aw * wa + bw * wb)
  end,
}
local quaternionConstants = {
  identity = function() return newQuaternion(0, 0, 0, 1) end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Matrix4: 16 numbers m[1]..m[16], row-major (m[1..4] the first row), for column vectors: p' = M * p.

local matrixMetatable
local function newMatrix(...)
  return setmetatable({ ... }, matrixMetatable)
end

local function checkMatrix(functionName, position, value)
  if type(value) ~= "table" or getmetatable(value) ~= "Matrix4" then
    error(format("Matrix4.%s expects a Matrix4 as argument #%d, got a %s value", functionName, position, type(value)), 3)
  end
  return value
end

local function matmul(a, b)
  local r = {}
  for row = 0, 3 do
    for column = 1, 4 do
      local sum = 0
      for k = 1, 4 do
        sum = sum + a[row * 4 + k] * b[(k - 1) * 4 + column]
      end
      r[row * 4 + column] = sum
    end
  end
  return setmetatable(r, matrixMetatable)
end

matrixMetatable = {
  __index = function(_, key)
    invalidMember("Matrix4", key)
  end,
  __newindex = function(m, key, value)
    if mathType(key) ~= "integer" or key < 1 or key > 16 then
      invalidMember("Matrix4", key)
    end
    if type(value) ~= "number" then
      error("Matrix4 entries must be numbers", 2)
    end
    rawset(m, key, value)
  end,
  __mul = function(a, b)
    if type(a) ~= "table" or getmetatable(a) ~= "Matrix4" then
      error("attempt to perform arithmetic (*) on a " .. type(a) .. " value and a Matrix4", 2)
    end
    if type(b) == "table" and getmetatable(b) == "Matrix4" then
      return matmul(a, b)
    end
    local x, y, z = vectorParts(b)
    if x == nil then
      error("a Matrix4 can only be multiplied by a Matrix4 or a Vector3 (a point), got a " .. type(b) .. " value", 2)
    end
    return newVector3(a[1] * x + a[2] * y + a[3] * z + a[4], a[5] * x + a[6] * y + a[7] * z + a[8], a[9] * x + a[10] * y + a[11] * z + a[12])
  end,
  __tostring = function(m)
    return format("Matrix4(%g, %g, %g, %g | %g, %g, %g, %g | %g, %g, %g, %g | %g, %g, %g, %g)", m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8],
      m[9], m[10], m[11], m[12], m[13], m[14], m[15], m[16])
  end,
  __metatable = "Matrix4",
}

local function rotationMatrix(qx, qy, qz, qw)
  local xx, yy, zz = qx * qx, qy * qy, qz * qz
  local xy, xz, yz = qx * qy, qx * qz, qy * qz
  local wx, wy, wz = qw * qx, qw * qy, qw * qz
  return 1 - 2 * (yy + zz), 2 * (xy - wz), 2 * (xz + wy),
    2 * (xy + wz), 1 - 2 * (xx + zz), 2 * (yz - wx),
    2 * (xz - wy), 2 * (yz + wx), 1 - 2 * (xx + yy)
end

local matrix4 = {
  identity = function()
    return newMatrix(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)
  end,
  -- Sixteen numbers, row by row.
  new = function(...)
    if select("#", ...) ~= 16 then
      error("Matrix4.new expects sixteen numbers (row by row)", 2)
    end
    for i = 1, 16 do
      if type((select(i, ...))) ~= "number" then
        error("Matrix4.new expects sixteen numbers (row by row)", 2)
      end
    end
    return newMatrix(...)
  end,
  translation = function(position)
    local x, y, z = checkVector3("Matrix4.translation", 1, position)
    return newMatrix(1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z, 0, 0, 0, 1)
  end,
  scale = function(scale)
    local x, y, z = checkVector3("Matrix4.scale", 1, scale)
    return newMatrix(x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 0, 0, 0, 0, 1)
  end,
  -- A rotation from a Quaternion, or from Euler degrees (a Vector3, as object Rotation).
  rotation = function(rotation)
    local qx, qy, qz, qw = vector4Parts(rotation)
    if qx == nil then
      local x, y, z = checkVector3("Matrix4.rotation", 1, rotation)
      qx, qy, qz, qw = fromEuler(x, y, z)
    end
    local a, b, c, d, e, f, g, h, i = rotationMatrix(qx, qy, qz, qw)
    return newMatrix(a, b, c, 0, d, e, f, 0, g, h, i, 0, 0, 0, 0, 1)
  end,
  -- Translation * rotation * scale (rotation a Quaternion or Euler degrees).
  fromTRS = function(position, rotation, scale)
    local px, py, pz = checkVector3("Matrix4.fromTRS", 1, position)
    local qx, qy, qz, qw = vector4Parts(rotation)
    if qx == nil then
      local x, y, z = checkVector3("Matrix4.fromTRS", 2, rotation)
      qx, qy, qz, qw = fromEuler(x, y, z)
    end
    local sx, sy, sz = checkVector3("Matrix4.fromTRS", 3, scale)
    local a, b, c, d, e, f, g, h, i = rotationMatrix(qx, qy, qz, qw)
    return newMatrix(a * sx, b * sy, c * sz, px, d * sx, e * sy, f * sz, py, g * sx, h * sy, i * sz, pz, 0, 0, 0, 1)
  end,
  mul = function(a, b)
    return matmul(checkMatrix("mul", 1, a), checkMatrix("mul", 2, b))
  end,
  transformPoint = function(m, point)
    checkMatrix("transformPoint", 1, m)
    local x, y, z = checkVector3("Matrix4.transformPoint", 2, point)
    local w = m[13] * x + m[14] * y + m[15] * z + m[16]
    if w == 0 then
      w = 1
    end
    return newVector3((m[1] * x + m[2] * y + m[3] * z + m[4]) / w, (m[5] * x + m[6] * y + m[7] * z + m[8]) / w, (m[9] * x + m[10] * y + m[11] * z + m[12]) / w)
  end,
  transformDirection = function(m, direction)
    checkMatrix("transformDirection", 1, m)
    local x, y, z = checkVector3("Matrix4.transformDirection", 2, direction)
    return newVector3(m[1] * x + m[2] * y + m[3] * z, m[5] * x + m[6] * y + m[7] * z, m[9] * x + m[10] * y + m[11] * z)
  end,
  transpose = function(m)
    checkMatrix("transpose", 1, m)
    return newMatrix(m[1], m[5], m[9], m[13], m[2], m[6], m[10], m[14], m[3], m[7], m[11], m[15], m[4], m[8], m[12], m[16])
  end,
  -- The inverse (nil when the matrix cannot be inverted).
  inverse = function(m)
    checkMatrix("inverse", 1, m)
    local a = {}
    for i = 1, 16 do
      a[i] = m[i]
    end
    local inv = {}
    inv[1] = a[6] * a[11] * a[16] - a[6] * a[12] * a[15] - a[10] * a[7] * a[16] + a[10] * a[8] * a[15] + a[14] * a[7] * a[12] - a[14] * a[8] * a[11]
    inv[5] = -a[5] * a[11] * a[16] + a[5] * a[12] * a[15] + a[9] * a[7] * a[16] - a[9] * a[8] * a[15] - a[13] * a[7] * a[12] + a[13] * a[8] * a[11]
    inv[9] = a[5] * a[10] * a[16] - a[5] * a[12] * a[14] - a[9] * a[6] * a[16] + a[9] * a[8] * a[14] + a[13] * a[6] * a[12] - a[13] * a[8] * a[10]
    inv[13] = -a[5] * a[10] * a[15] + a[5] * a[11] * a[14] + a[9] * a[6] * a[15] - a[9] * a[7] * a[14] - a[13] * a[6] * a[11] + a[13] * a[7] * a[10]
    inv[2] = -a[2] * a[11] * a[16] + a[2] * a[12] * a[15] + a[10] * a[3] * a[16] - a[10] * a[4] * a[15] - a[14] * a[3] * a[12] + a[14] * a[4] * a[11]
    inv[6] = a[1] * a[11] * a[16] - a[1] * a[12] * a[15] - a[9] * a[3] * a[16] + a[9] * a[4] * a[15] + a[13] * a[3] * a[12] - a[13] * a[4] * a[11]
    inv[10] = -a[1] * a[10] * a[16] + a[1] * a[12] * a[14] + a[9] * a[2] * a[16] - a[9] * a[4] * a[14] - a[13] * a[2] * a[12] + a[13] * a[4] * a[10]
    inv[14] = a[1] * a[10] * a[15] - a[1] * a[11] * a[14] - a[9] * a[2] * a[15] + a[9] * a[3] * a[14] + a[13] * a[2] * a[11] - a[13] * a[3] * a[10]
    inv[3] = a[2] * a[7] * a[16] - a[2] * a[8] * a[15] - a[6] * a[3] * a[16] + a[6] * a[4] * a[15] + a[14] * a[3] * a[8] - a[14] * a[4] * a[7]
    inv[7] = -a[1] * a[7] * a[16] + a[1] * a[8] * a[15] + a[5] * a[3] * a[16] - a[5] * a[4] * a[15] - a[13] * a[3] * a[8] + a[13] * a[4] * a[7]
    inv[11] = a[1] * a[6] * a[16] - a[1] * a[8] * a[14] - a[5] * a[2] * a[16] + a[5] * a[4] * a[14] + a[13] * a[2] * a[8] - a[13] * a[4] * a[6]
    inv[15] = -a[1] * a[6] * a[15] + a[1] * a[7] * a[14] + a[5] * a[2] * a[15] - a[5] * a[3] * a[14] - a[13] * a[2] * a[7] + a[13] * a[3] * a[6]
    inv[4] = -a[2] * a[7] * a[12] + a[2] * a[8] * a[11] + a[6] * a[3] * a[12] - a[6] * a[4] * a[11] - a[10] * a[3] * a[8] + a[10] * a[4] * a[7]
    inv[8] = a[1] * a[7] * a[12] - a[1] * a[8] * a[11] - a[5] * a[3] * a[12] + a[5] * a[4] * a[11] + a[9] * a[3] * a[8] - a[9] * a[4] * a[7]
    inv[12] = -a[1] * a[6] * a[12] + a[1] * a[8] * a[10] + a[5] * a[2] * a[12] - a[5] * a[4] * a[10] - a[9] * a[2] * a[8] + a[9] * a[4] * a[6]
    inv[16] = a[1] * a[6] * a[11] - a[1] * a[7] * a[10] - a[5] * a[2] * a[11] + a[5] * a[3] * a[10] + a[9] * a[2] * a[7] - a[9] * a[3] * a[6]
    local det = a[1] * inv[1] + a[2] * inv[5] + a[3] * inv[9] + a[4] * inv[13]
    if abs(det) < 1e-14 then
      return nil
    end
    for i = 1, 16 do
      inv[i] = inv[i] / det
    end
    return setmetatable(inv, matrixMetatable)
  end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Color: r, g, b, a from 0 to 1 (not clamped while computing; the engine clamps where it stores a colour).

local colorMetatable
local function newColor(r, g, b, a)
  return setmetatable({ r = r, g = g, b = b, a = a }, colorMetatable)
end

local function colorParts(value)
  if type(value) == "string" then
    return nil
  end
  if type(value) ~= "table" then
    return nil
  end
  local r, g, b, a = rawget(value, "r"), rawget(value, "g"), rawget(value, "b"), rawget(value, "a")
  if type(r) == "number" and type(g) == "number" and type(b) == "number" then
    return r, g, b, type(a) == "number" and a or 1
  end
  return nil
end

local function hexDigit(c)
  local n = tonumber(c, 16)
  return n
end

-- "#RGB", "#RRGGBB" or "#RRGGBBAA" (# optional) to r, g, b, a (0..1); nil when it is not one.
local function parseHex(text)
  if type(text) ~= "string" then
    return nil
  end
  if sub(text, 1, 1) == "#" then
    text = sub(text, 2)
  end
  local n = #text
  if n == 3 then
    local r, g, b = hexDigit(sub(text, 1, 1)), hexDigit(sub(text, 2, 2)), hexDigit(sub(text, 3, 3))
    if r and g and b then
      return r * 17 / 255, g * 17 / 255, b * 17 / 255, 1
    end
    return nil
  end
  if n ~= 6 and n ~= 8 then
    return nil
  end
  local r, g, b = hexDigit(sub(text, 1, 2)), hexDigit(sub(text, 3, 4)), hexDigit(sub(text, 5, 6))
  local a = n == 8 and hexDigit(sub(text, 7, 8)) or 255
  if r and g and b and a then
    return r / 255, g / 255, b / 255, a / 255
  end
  return nil
end

local function checkColor(functionName, position, value)
  local r, g, b, a = colorParts(value)
  if r == nil then
    r, g, b, a = parseHex(value)
  end
  if r == nil then
    error(format("Color.%s expects a Color (or \"#RRGGBB\") as argument #%d, got a %s value", functionName, position, type(value)), 3)
  end
  return r, g, b, a
end

local function byteOf(channel)
  return floor(max(0, min(1, channel)) * 255 + 0.5)
end

local function toHex(r, g, b, a)
  if byteOf(a) == 255 then
    return format("#%02X%02X%02X", byteOf(r), byteOf(g), byteOf(b))
  end
  return format("#%02X%02X%02X%02X", byteOf(r), byteOf(g), byteOf(b), byteOf(a))
end

local function hsvToRgb(h, s, v)
  h = (h % 360) / 60
  local i = floor(h)
  local f = h - i
  local p, q, t = v * (1 - s), v * (1 - s * f), v * (1 - s * (1 - f))
  if i == 0 then
    return v, t, p
  elseif i == 1 then
    return q, v, p
  elseif i == 2 then
    return p, v, t
  elseif i == 3 then
    return p, q, v
  elseif i == 4 then
    return t, p, v
  end
  return v, p, q
end

colorMetatable = {
  __index = function(_, key)
    invalidMember("Color", key)
  end,
  __newindex = setField("Color", { r = true, g = true, b = true, a = true }),
  __add = function(a, b)
    local ar, ag, ab, aa = colorParts(a)
    local br, bg, bb, ba = colorParts(b)
    if ar == nil or br == nil then
      error("attempt to perform arithmetic (+) on a Color and a non-Color value", 2)
    end
    return newColor(ar + br, ag + bg, ab + bb, aa + ba)
  end,
  __mul = function(a, b)
    if type(a) == "number" then
      a, b = b, a
    end
    local ar, ag, ab, aa = colorParts(a)
    if ar == nil then
      error("attempt to perform arithmetic (*) on a Color and a " .. type(a) .. " value", 2)
    end
    if type(b) == "number" then
      return newColor(ar * b, ag * b, ab * b, aa)
    end
    local br, bg, bb, ba = colorParts(b)
    if br == nil then
      error("attempt to perform arithmetic (*) on a Color and a " .. type(b) .. " value", 2)
    end
    return newColor(ar * br, ag * bg, ab * bb, aa * ba)
  end,
  __eq = function(a, b)
    local ar, ag, ab, aa = colorParts(a)
    local br, bg, bb, ba = colorParts(b)
    return ar ~= nil and br ~= nil and ar == br and ag == bg and ab == bb and aa == ba
  end,
  __tostring = function(c)
    return format("Color(%g, %g, %g, %g)", rawget(c, "r"), rawget(c, "g"), rawget(c, "b"), rawget(c, "a"))
  end,
  __metatable = "Color",
}

local color = {
  new = function(r, g, b, a)
    if type(r) ~= "number" or type(g) ~= "number" or type(b) ~= "number" or (a ~= nil and type(a) ~= "number") then
      error("Color.new expects three or four numbers (r, g, b[, a]), each 0 to 1", 2)
    end
    return newColor(r, g, b, a or 1)
  end,
  -- 0 to 255 per channel (alpha 0 to 1, default 1).
  fromRGB = function(r, g, b, a)
    if type(r) ~= "number" or type(g) ~= "number" or type(b) ~= "number" or (a ~= nil and type(a) ~= "number") then
      error("Color.fromRGB expects three numbers 0 to 255 (and an optional alpha 0 to 1)", 2)
    end
    return newColor(r / 255, g / 255, b / 255, a or 1)
  end,
  fromHex = function(text)
    local r, g, b, a = parseHex(text)
    if r == nil then
      error("Color.fromHex expects \"#RGB\", \"#RRGGBB\" or \"#RRGGBBAA\", got " .. (type(text) == "string" and ("\"" .. text .. "\"") or ("a " .. type(text) .. " value")), 2)
    end
    return newColor(r, g, b, a)
  end,
  -- Hue in degrees (0 to 360), saturation and value 0 to 1.
  fromHSV = function(h, s, v, a)
    if type(h) ~= "number" or type(s) ~= "number" or type(v) ~= "number" or (a ~= nil and type(a) ~= "number") then
      error("Color.fromHSV expects hue (degrees), saturation and value (0 to 1) and an optional alpha", 2)
    end
    local r, g, b = hsvToRgb(h, max(0, min(1, s)), max(0, min(1, v)))
    return newColor(r, g, b, a or 1)
  end,
  -- Returns hue (degrees), saturation, value.
  toHSV = function(c)
    local r, g, b = checkColor("toHSV", 1, c)
    local high, low = max(r, g, b), min(r, g, b)
    local delta = high - low
    local h = 0
    if delta > 0 then
      if high == r then
        h = 60 * (((g - b) / delta) % 6)
      elseif high == g then
        h = 60 * ((b - r) / delta + 2)
      else
        h = 60 * ((r - g) / delta + 4)
      end
    end
    return h, high > 0 and delta / high or 0, high
  end,
  toHex = function(c)
    return toHex(checkColor("toHex", 1, c))
  end,
  lerp = function(a, b, t)
    local ar, ag, ab, aa = checkColor("lerp", 1, a)
    local br, bg, bb, ba = checkColor("lerp", 2, b)
    needNumber("Color.lerp", 3, t)
    return newColor(ar + (br - ar) * t, ag + (bg - ag) * t, ab + (bb - ab) * t, aa + (ba - aa) * t)
  end,
  withAlpha = function(c, a)
    local r, g, b = checkColor("withAlpha", 1, c)
    needNumber("Color.withAlpha", 2, a)
    return newColor(r, g, b, a)
  end,
  -- Lighter (amount > 0) or darker (amount < 0), -1 to 1.
  brighten = function(c, amount)
    local r, g, b, a = checkColor("brighten", 1, c)
    needNumber("Color.brighten", 2, amount)
    if amount >= 0 then
      return newColor(r + (1 - r) * amount, g + (1 - g) * amount, b + (1 - b) * amount, a)
    end
    return newColor(r * (1 + amount), g * (1 + amount), b * (1 + amount), a)
  end,
}
local function constantColor(r, g, b, a)
  return function()
    return newColor(r, g, b, a or 1)
  end
end
local colorConstants = {
  white = constantColor(1, 1, 1), black = constantColor(0, 0, 0), red = constantColor(1, 0, 0), green = constantColor(0, 1, 0),
  blue = constantColor(0, 0, 1), yellow = constantColor(1, 1, 0), cyan = constantColor(0, 1, 1), magenta = constantColor(1, 0, 1),
  gray = constantColor(0.5, 0.5, 0.5), orange = constantColor(1, 0.5, 0), clear = constantColor(0, 0, 0, 0),
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Dim2: a GUI position or size, a fraction of the parent plus pixels per axis.

local dim2Metatable
local function newDim2(xs, xo, ys, yo)
  return setmetatable({ xScale = xs, xOffset = xo, yScale = ys, yOffset = yo }, dim2Metatable)
end

local function dim2Parts(value)
  if type(value) ~= "table" then
    return nil
  end
  local a, b, c, d = rawget(value, "xScale"), rawget(value, "xOffset"), rawget(value, "yScale"), rawget(value, "yOffset")
  if type(a) == "number" and type(b) == "number" and type(c) == "number" and type(d) == "number" then
    return a, b, c, d
  end
  return nil
end

local function operandDim2(value, operation)
  local a, b, c, d = dim2Parts(value)
  if a == nil then
    error("attempt to perform arithmetic (" .. operation .. ") on a Dim2 and a " .. type(value) .. " value", 3)
  end
  return a, b, c, d
end

dim2Metatable = {
  __index = function(_, key)
    invalidMember("Dim2", key)
  end,
  __newindex = setField("Dim2", { xScale = true, xOffset = true, yScale = true, yOffset = true }),
  __add = function(p, q)
    local a, b, c, d = operandDim2(p, "+")
    local e, f, g, h = operandDim2(q, "+")
    return newDim2(a + e, b + f, c + g, d + h)
  end,
  __sub = function(p, q)
    local a, b, c, d = operandDim2(p, "-")
    local e, f, g, h = operandDim2(q, "-")
    return newDim2(a - e, b - f, c - g, d - h)
  end,
  __eq = function(p, q)
    local a, b, c, d = dim2Parts(p)
    local e, f, g, h = dim2Parts(q)
    return a ~= nil and e ~= nil and a == e and b == f and c == g and d == h
  end,
  __tostring = function(v)
    return format("Dim2(%g, %g, %g, %g)", rawget(v, "xScale"), rawget(v, "xOffset"), rawget(v, "yScale"), rawget(v, "yOffset"))
  end,
  __metatable = "Dim2",
}

local dim2 = {
  new = function(xs, xo, ys, yo)
    if xs == nil and xo == nil and ys == nil and yo == nil then
      return newDim2(0, 0, 0, 0)
    end
    if type(xs) ~= "number" or type(xo) ~= "number" or type(ys) ~= "number" or type(yo) ~= "number" then
      error("Dim2.new expects four numbers (xScale, xOffset, yScale, yOffset)", 2)
    end
    return newDim2(xs, xo, ys, yo)
  end,
  -- Pixels only: Dim2.fromOffset(200, 50).
  fromOffset = function(x, y)
    if type(x) ~= "number" or type(y) ~= "number" then
      error("Dim2.fromOffset expects two numbers (x, y pixels)", 2)
    end
    return newDim2(0, x, 0, y)
  end,
  -- Fractions of the parent only: Dim2.fromScale(0.5, 0.5).
  fromScale = function(x, y)
    if type(x) ~= "number" or type(y) ~= "number" then
      error("Dim2.fromScale expects two numbers (fractions of the parent)", 2)
    end
    return newDim2(x, 0, y, 0)
  end,
  lerp = function(p, q, t)
    local a, b, c, d = dim2Parts(p)
    local e, f, g, h = dim2Parts(q)
    if a == nil or e == nil or type(t) ~= "number" then
      error("Dim2.lerp expects two Dim2 values and a number", 2)
    end
    return newDim2(a + (e - a) * t, b + (f - b) * t, c + (g - c) * t, d + (h - d) * t)
  end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Easing: the curves Tween and scripts use. Each maps t (0 to 1) to the eased fraction.

local function bounceOut(t)
  if t < 1 / 2.75 then
    return 7.5625 * t * t
  elseif t < 2 / 2.75 then
    t = t - 1.5 / 2.75
    return 7.5625 * t * t + 0.75
  elseif t < 2.5 / 2.75 then
    t = t - 2.25 / 2.75
    return 7.5625 * t * t + 0.9375
  end
  t = t - 2.625 / 2.75
  return 7.5625 * t * t + 0.984375
end

local easings = {
  Linear = function(t) return t end,
  QuadIn = function(t) return t * t end,
  QuadOut = function(t) return 1 - (1 - t) * (1 - t) end,
  QuadInOut = function(t) return t < 0.5 and 2 * t * t or 1 - (-2 * t + 2) ^ 2 / 2 end,
  CubicIn = function(t) return t * t * t end,
  CubicOut = function(t) return 1 - (1 - t) ^ 3 end,
  CubicInOut = function(t) return t < 0.5 and 4 * t * t * t or 1 - (-2 * t + 2) ^ 3 / 2 end,
  QuartIn = function(t) return t ^ 4 end,
  QuartOut = function(t) return 1 - (1 - t) ^ 4 end,
  QuartInOut = function(t) return t < 0.5 and 8 * t ^ 4 or 1 - (-2 * t + 2) ^ 4 / 2 end,
  SineIn = function(t) return 1 - cos(t * pi / 2) end,
  SineOut = function(t) return sin(t * pi / 2) end,
  SineInOut = function(t) return -(cos(pi * t) - 1) / 2 end,
  ExpoIn = function(t) return t == 0 and 0 or 2 ^ (10 * t - 10) end,
  ExpoOut = function(t) return t == 1 and 1 or 1 - 2 ^ (-10 * t) end,
  ExpoInOut = function(t)
    if t == 0 or t == 1 then
      return t
    end
    return t < 0.5 and 2 ^ (20 * t - 10) / 2 or (2 - 2 ^ (-20 * t + 10)) / 2
  end,
  BackIn = function(t) return 2.70158 * t * t * t - 1.70158 * t * t end,
  BackOut = function(t) return 1 + 2.70158 * (t - 1) ^ 3 + 1.70158 * (t - 1) ^ 2 end,
  BackInOut = function(t)
    local c = 1.70158 * 1.525
    return t < 0.5 and ((2 * t) ^ 2 * ((c + 1) * 2 * t - c)) / 2 or ((2 * t - 2) ^ 2 * ((c + 1) * (t * 2 - 2) + c) + 2) / 2
  end,
  ElasticOut = function(t)
    if t == 0 or t == 1 then
      return t
    end
    return 2 ^ (-10 * t) * sin((t * 10 - 0.75) * (2 * pi / 3)) + 1
  end,
  ElasticIn = function(t)
    if t == 0 or t == 1 then
      return t
    end
    return -(2 ^ (10 * t - 10)) * sin((t * 10 - 10.75) * (2 * pi / 3))
  end,
  BounceOut = bounceOut,
  BounceIn = function(t) return 1 - bounceOut(1 - t) end,
}
local easingNames = {}
for name in next, easings do
  easingNames[#easingNames + 1] = name
end
sort(easingNames)

local easing = {
  -- The eased fraction for t (clamped to 0..1) along the named curve.
  evaluate = function(name, t)
    local curve = easings[name]
    if curve == nil then
      error("Easing.evaluate: unknown easing \"" .. tostring(name) .. "\" (see Easing.names())", 2)
    end
    needNumber("Easing.evaluate", 2, t)
    return curve(max(0.0, min(1.0, t + 0.0)))
  end,
  names = function()
    local copy = {}
    for i = 1, #easingNames do
      copy[i] = easingNames[i]
    end
    return copy
  end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- math additions (added to each script's own math copy).

local mathAdditions = {
  inverseLerp = function(a, b, value)
    needNumber("math.inverseLerp", 1, a)
    needNumber("math.inverseLerp", 2, b)
    needNumber("math.inverseLerp", 3, value)
    if a == b then
      return 0
    end
    return (value - a) / (b - a)
  end,
  remap = function(value, fromMin, fromMax, toMin, toMax)
    needNumber("math.remap", 1, value)
    needNumber("math.remap", 2, fromMin)
    needNumber("math.remap", 3, fromMax)
    needNumber("math.remap", 4, toMin)
    needNumber("math.remap", 5, toMax)
    if fromMin == fromMax then
      return toMin
    end
    return toMin + (value - fromMin) / (fromMax - fromMin) * (toMax - toMin)
  end,
  smoothstep = function(edge0, edge1, x)
    needNumber("math.smoothstep", 1, edge0)
    needNumber("math.smoothstep", 2, edge1)
    needNumber("math.smoothstep", 3, x)
    if edge0 == edge1 then
      return x < edge0 and 0 or 1
    end
    local t = max(0, min(1, (x - edge0) / (edge1 - edge0)))
    return t * t * (3 - 2 * t)
  end,
  moveTowards = function(current, target, maxDelta)
    needNumber("math.moveTowards", 1, current)
    needNumber("math.moveTowards", 2, target)
    needNumber("math.moveTowards", 3, maxDelta)
    if abs(target - current) <= maxDelta then
      return target
    end
    return current + (target > current and maxDelta or -maxDelta)
  end,
  approximately = function(a, b, epsilon)
    needNumber("math.approximately", 1, a)
    needNumber("math.approximately", 2, b)
    epsilon = epsilon or 1e-6
    return abs(a - b) <= epsilon * max(1, abs(a), abs(b))
  end,
  -- value kept in [0, length) by wrapping (math.wrap(370, 360) is 10).
  wrap = function(value, length)
    needNumber("math.wrap", 1, value)
    needNumber("math.wrap", 2, length)
    if length == 0 then
      return 0
    end
    return value - floor(value / length) * length
  end,
  pingPong = function(t, length)
    needNumber("math.pingPong", 1, t)
    needNumber("math.pingPong", 2, length)
    if length == 0 then
      return 0
    end
    local m = t - floor(t / (length * 2)) * length * 2
    return length - abs(m - length)
  end,
  -- The shortest difference between two angles in degrees (-180 to 180).
  deltaAngle = function(current, target)
    needNumber("math.deltaAngle", 1, current)
    needNumber("math.deltaAngle", 2, target)
    local delta = (target - current) % 360
    if delta > 180 then
      delta = delta - 360
    end
    return delta
  end,
  lerpAngle = function(a, b, t)
    needNumber("math.lerpAngle", 1, a)
    needNumber("math.lerpAngle", 2, b)
    needNumber("math.lerpAngle", 3, t)
    local delta = (b - a) % 360
    if delta > 180 then
      delta = delta - 360
    end
    return a + delta * t
  end,
  -- A spring towards target: returns the new value and velocity (keep the velocity for the next frame).
  smoothDamp = function(current, target, velocity, smoothTime, deltaTime, maxSpeed)
    needNumber("math.smoothDamp", 1, current)
    needNumber("math.smoothDamp", 2, target)
    needNumber("math.smoothDamp", 3, velocity)
    needNumber("math.smoothDamp", 4, smoothTime)
    needNumber("math.smoothDamp", 5, deltaTime)
    smoothTime = max(0.0001, smoothTime)
    local omega = 2 / smoothTime
    local x = omega * deltaTime
    local exp = 1 / (1 + x + 0.48 * x * x + 0.235 * x * x * x)
    local change = current - target
    local originalTarget = target
    if maxSpeed ~= nil then
      local maxChange = needNumber("math.smoothDamp", 6, maxSpeed) * smoothTime
      change = max(-maxChange, min(maxChange, change))
    end
    target = current - change
    local temp = (velocity + omega * change) * deltaTime
    velocity = (velocity - omega * temp) * exp
    local output = target + (change + temp) * exp
    if (originalTarget - current > 0) == (output > originalTarget) then
      output = originalTarget
      velocity = (output - originalTarget) / max(deltaTime, 1e-9)
    end
    return output, velocity
  end,
  isFinite = function(x)
    return type(x) == "number" and x == x and x ~= huge and x ~= -huge
  end,
  isNaN = function(x)
    return type(x) == "number" and x ~= x
  end,
}

-- ---------------------------------------------------------------------------------------------------------------------
-- Bound members

local function plain(index, results)
  if results == 0 then
    return function(...)
      local a, b = hostApi(index, ...)
      if a == FAIL then
        error(b, 2)
      end
    end
  elseif results == 1 then
    return function(...)
      local a, b = hostApi(index, ...)
      if a == FAIL then
        error(b, 2)
      end
      return a
    end
  elseif results == 2 then
    return function(...)
      local a, b = hostApi(index, ...)
      if a == FAIL then
        error(b, 2)
      end
      return a, b
    end
  end
  return function(...)
    local r = pack(hostApi(index, ...))
    if r[1] == FAIL then
      error(r[2], 2)
    end
    return unpack(r, 1, results)
  end
end

-- Engine vectors (locked views) become plain {x, y, z} tables the host reads without metamethods.
local function plainVector(value)
  if type(value) == "table" and rawget(value, "x") == nil then
    local x, y, z = vectorParts(value)
    if x ~= nil then
      return { x = x, y = y, z = z }
    end
  end
  return value
end

local function withVectors(f, positions)
  return function(...)
    local args = pack(...)
    for i = 1, #positions do
      local p = positions[i]
      args[p] = plainVector(args[p])
    end
    return f(unpack(args, 1, args.n))
  end
end

local apiConnections = function(operation, id)
  return hostApi(0, operation, id)
end

-- One result as the calling script sees it: wrappers for elements / objects, a Connection.
local function convertOne(kind, value, wrapObject, wrapElement)
  if value == nil or kind == "v" then
    return value
  elseif kind == "plain" then
    return plainVector(value)
  elseif kind == "c" then
    return newConnection(apiConnections, value)
  elseif kind == "g" then
    return wrapElement(value)
  elseif kind == "o" then
    return wrapObject(value)
  elseif kind == "G" or kind == "O" then
    local result = {}
    for i = 1, #value do
      result[i] = kind == "G" and wrapElement(value[i]) or wrapObject(value[i])
    end
    return result
  end
  return value
end

local function needsEnvironment(convert)
  return convert ~= nil and find(convert, "[goGO]") ~= nil
end

-- A function as scripts call it: the host call, its refusal raised at the caller's line, its results converted.
local function bind(entry, wrapObject, wrapElement)
  local convert = entry.convert
  local f
  if convert == nil or convert == "" or not find(convert, "[^v]") then
    f = plain(entry.index, entry.results)
  else
    local index, results = entry.index, entry.results
    f = function(...)
      local r = pack(hostApi(index, ...))
      if r[1] == FAIL then
        error(r[2], 2)
      end
      for i = 1, results do
        r[i] = convertOne(sub(convert, i, i), r[i], wrapObject, wrapElement)
      end
      return unpack(r, 1, results)
    end
  end
  if entry.vectors ~= nil then
    f = withVectors(f, entry.vectors)
  end
  return f
end

-- Shared tables (no per-script conversions) are built once; the rest per environment.
local sharedModules = {}
local perEnvironment = {}
local handleMetatables = {}
local handleCache = setmetatable({}, { __mode = "v" })

-- What GuiElement / ScriptObject wrappers fall back to: name -> { types = set or "all", get, set, convert, vector } and
-- name -> { types, entry } for methods.
local elementFields, elementMethods = {}, {}
local objectFields, objectMethods = {}, {}

local function appliesSet(text)
  if text == nil or text == "all" then
    return "all"
  end
  local set = {}
  for name in gmatch(text, "[^,]+") do
    set[name] = true
  end
  return set
end

local function buildHandleType(table)
  local name = table.name
  local methods = {}
  local getters, setters = {}, {}
  for _, entry in ipairs(table.methods) do
    if not needsEnvironment(entry.convert) then
      methods[entry.name] = bind(entry)
    end
  end
  for _, field in ipairs(table.fields) do
    getters[field.name] = { index = field.get, convert = field.convert }
    if field.set ~= nil then
      setters[field.name] = { index = field.set, vector = field.vector }
    end
  end
  handleMetatables[name] = {
    __index = function(self, key)
      local method = methods[key]
      if method ~= nil then
        return method
      end
      local getter = getters[key]
      if getter ~= nil then
        local value, message = hostApi(getter.index, self)
        if value == FAIL then
          error(message, 2)
        end
        if getter.convert == "c" and value ~= nil then
          return newConnection(apiConnections, value)
        end
        return value
      end
      invalidMember(name, key)
    end,
    __newindex = function(self, key, value)
      local setter = setters[key]
      if setter == nil then
        if getters[key] ~= nil then
          error(name .. "." .. key .. " is read-only", 2)
        end
        if methods[key] ~= nil then
          error(key .. " is a method and cannot be replaced", 2)
        end
        invalidMember(name, key)
      end
      if setter.vector then
        value = plainVector(value)
      end
      local ok, message = hostApi(setter.index, self, value)
      if ok == FAIL then
        error(message, 2)
      end
    end,
    __tostring = function()
      return name
    end,
    __name = name,
    __metatable = name,
  }
end

-- A global table of host functions and values (static properties); built shared unless a function converts results.
local function buildModule(table, wrapObject, wrapElement)
  local members, values, setters = {}, {}, {}
  for _, entry in ipairs(table.functions) do
    members[entry.name] = bind(entry, wrapObject, wrapElement)
  end
  for _, field in ipairs(table.values) do
    local index = field.get
    values[field.name] = function()
      local value, message = hostApi(index)
      if value == FAIL then
        error(message, 3)
      end
      return value
    end
    if field.set ~= nil then
      setters[field.name] = field.set
    end
  end
  local name = table.name
  local meta = {
    __index = function(_, key)
      local member = members[key]
      if member ~= nil then
        return member
      end
      local value = values[key]
      if value ~= nil then
        return value()
      end
      invalidMember(name, key)
    end,
    __newindex = function(_, key, value)
      local setter = setters[key]
      if setter == nil then
        error(values[key] ~= nil and (name .. "." .. key .. " is read-only") or (name .. " is read-only"), 2)
      end
      local ok, message = hostApi(setter, value)
      if ok == FAIL then
        error(message, 2)
      end
    end,
    __tostring = function()
      return name
    end,
    __metatable = name,
  }
  -- The table, its members, and its metatable (a shared module gives each environment its own table with it).
  return setmetatable({}, meta), members, meta
end

local function moduleNeedsEnvironment(table)
  for _, entry in ipairs(table.functions) do
    if needsEnvironment(entry.convert) then
      return true
    end
  end
  return false
end

-- Lua-implemented members added to a host module (or a whole Lua module): name -> members.
local luaMembers = {}

for _, table in ipairs(spec) do
  if table.kind == "type" then
    buildHandleType(table)
  end
  if table.kind == "extension" then
    local types = appliesSet(table.appliesTo)
    local fields = table.name == "GuiElement" and elementFields or objectFields
    local methods = table.name == "GuiElement" and elementMethods or objectMethods
    for _, field in ipairs(table.fields) do
      local entry = fields[field.name] or {}
      fields[field.name] = entry
      entry[#entry + 1] = { types = types, get = field.get, set = field.set, convert = field.convert, vector = field.vector }
    end
    for _, method in ipairs(table.methods) do
      local entry = methods[method.name] or {}
      methods[method.name] = entry
      entry[#entry + 1] = { types = types, entry = method }
    end
  elseif #table.functions > 0 or #table.values > 0 then
    if table.extends then
      perEnvironment[#perEnvironment + 1] = table
    elseif moduleNeedsEnvironment(table) then
      perEnvironment[#perEnvironment + 1] = table
    else
      sharedModules[table.name] = { (select(3, buildModule(table))) }
    end
  end
end

-- The entry of an extension member that applies to this element type (nil when none does).
local function applicable(entries, elementType)
  if entries == nil then
    return nil
  end
  for i = 1, #entries do
    local item = entries[i]
    if item.types == "all" or item.types[elementType] then
      return item
    end
  end
  return nil
end

-- ---------------------------------------------------------------------------------------------------------------------
-- Lua modules (pure Lua, shared, locked).

local luaModules = {
  Vector2 = lockedMeta("Vector2", vector2, vector2Constants),
  Vector4 = lockedMeta("Vector4", vector4, vector4Constants),
  Quaternion = lockedMeta("Quaternion", quaternion, quaternionConstants),
  Matrix4 = lockedMeta("Matrix4", matrix4),
  Color = lockedMeta("Color", color, colorConstants),
  Dim2 = lockedMeta("Dim2", dim2),
  Easing = lockedMeta("Easing", easing),
}

local function extendEnvironment(env, wrapObject, wrapElement)
  -- A table of its own per environment (their metatables, which hold the members, are shared).
  for name, meta in next, luaModules do
    env[name] = setmetatable({}, meta)
  end
  for name, module in next, sharedModules do
    env[name] = setmetatable({}, module[1])
  end
  for _, table in ipairs(perEnvironment) do
    if table.extends then
      local target = env[table.name]
      if target ~= nil then
        -- rawset: an engine table such as Input is read-only to scripts (its __newindex refuses writes).
        for _, entry in ipairs(table.functions) do
          rawset(target, entry.name, bind(entry, wrapObject, wrapElement))
        end
      end
    else
      env[table.name] = (buildModule(table, wrapObject, wrapElement))
    end
  end
  local math = env.math
  for name, f in next, mathAdditions do
    math[name] = f
  end

  -- GuiElement members the sandbox does not have: (kind, value) for this element type, or nil.
  -- kind "field": value is { get, set, convert, vector }; kind "method": a function(self, ...) built per element.
  -- "other" when the member exists, but not for this element type.
  local function elementMember(key, elementType)
    local field = applicable(elementFields[key], elementType)
    if field ~= nil then
      return "field", field
    end
    local method = applicable(elementMethods[key], elementType)
    if method ~= nil then
      return "method", bind(method.entry, wrapObject, wrapElement)
    end
    if elementFields[key] ~= nil then
      return "other", "property"
    end
    if elementMethods[key] ~= nil then
      return "other", "method"
    end
    return nil
  end

  local function objectMember(key)
    local field = applicable(objectFields[key], "all")
    if field ~= nil then
      return "field", field
    end
    local method = applicable(objectMethods[key], "all")
    if method ~= nil then
      return "method", bind(method.entry, wrapObject, wrapElement)
    end
    return nil
  end

  return elementMember, objectMember
end

local exports = {
  Vector2 = vector2Metatable, Vector3 = internals.vector3Metatable, Vector4 = vector4Metatable, Quaternion = quaternionMetatable,
  Color = colorMetatable, Dim2 = dim2Metatable,
  elementIds = elementIds, objectIds = objectIds, handleCache = handleCache, handleMetatables = handleMetatables,
}

return extendEnvironment, exports, convertOne, FAIL
