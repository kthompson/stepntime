-- Minimal ordered JSON writer for the oracle dump (docs/design/oracle-output.md).
-- Lua tables don't keep key order and can't tell [] from {}, so values are
-- built with explicit constructors:
--   OracleJson.object { "key1", value1, "key2", value2, ... }
--   OracleJson.array { v1, v2, ... }
--   OracleJson.null
-- Plain strings, numbers and booleans encode as themselves, except that a
-- string that isn't valid UTF-8 becomes { "bytes": "<lowercase hex>" }.

OracleJson = {}

local NULL = setmetatable({}, { __tostring = function() return "null" end })
OracleJson.null = NULL

local OBJECT, ARRAY = {}, {}

function OracleJson.object(pairs_list)
	return { kind = OBJECT, items = pairs_list }
end

-- n is the element count; pass it when the list may contain nil holes.
function OracleJson.array(list, n)
	return { kind = ARRAY, items = list, n = n or #list }
end

-- nil -> null, and empty strings -> null when emptyIsNull is set.
function OracleJson.orNull(v, emptyIsNull)
	if v == nil then return NULL end
	if emptyIsNull and v == "" then return NULL end
	return v
end

local function encodeNumber(x)
	if x ~= x then return '"nan"' end
	if x == math.huge then return '"inf"' end
	if x == -math.huge then return '"-inf"' end
	return string.format("%.17g", x)
end

local escapes = {
	['"'] = '\\"', ['\\'] = '\\\\', ['\b'] = '\\b', ['\f'] = '\\f',
	['\n'] = '\\n', ['\r'] = '\\r', ['\t'] = '\\t',
}

-- Strict UTF-8 check: no overlong forms, surrogates or code points past U+10FFFF.
local function isUtf8(s)
	local i, n = 1, #s
	while i <= n do
		local c = s:byte(i)
		local len, min
		if c < 0x80 then len, min = 1, 0
		elseif c >= 0xC2 and c <= 0xDF then len, min = 2, 0x80
		elseif c >= 0xE0 and c <= 0xEF then len, min = 3, 0x800
		elseif c >= 0xF0 and c <= 0xF4 then len, min = 4, 0x10000
		else return false end
		if i + len - 1 > n then return false end
		local cp = len == 1 and c or c % (2 ^ (7 - len))
		for k = i + 1, i + len - 1 do
			local b = s:byte(k)
			if b < 0x80 or b > 0xBF then return false end
			cp = cp * 64 + (b - 0x80)
		end
		if cp < min or cp > 0x10FFFF or (cp >= 0xD800 and cp <= 0xDFFF) then
			return false
		end
		i = i + len
	end
	return true
end
OracleJson.isUtf8 = isUtf8

local function quote(s)
	return '"' .. s:gsub('[%c"\\]', function(c)
		return escapes[c] or string.format("\\u%04x", c:byte())
	end) .. '"'
end

-- ITGmania keeps simfile bytes as they are, so a tag in Shift-JIS or Latin-1
-- isn't valid UTF-8. Such a string is written as { "bytes": "<hex>" }.
local function encodeString(s)
	if isUtf8(s) then return quote(s) end
	local hex = s:gsub(".", function(c) return string.format("%02x", c:byte()) end)
	return '{ "bytes": "' .. hex .. '" }'
end

local encode

local function encodeArray(v, indent, out)
	if v.n == 0 then out[#out + 1] = "[]"; return end
	local inner = indent .. "  "
	-- Arrays of scalars stay on one line; arrays of containers get one item per line.
	local flat = true
	for i = 1, v.n do
		local item = v.items[i]
		if type(item) == "table" and item ~= NULL then flat = false; break end
	end
	if flat then
		out[#out + 1] = "["
		for i = 1, v.n do
			if i > 1 then out[#out + 1] = ", " end
			encode(v.items[i], inner, out)
		end
		out[#out + 1] = "]"
		return
	end
	out[#out + 1] = "[\n"
	for i = 1, v.n do
		out[#out + 1] = inner
		encode(v.items[i], inner, out)
		out[#out + 1] = i < v.n and ",\n" or "\n"
	end
	out[#out + 1] = indent .. "]"
end

local function encodeObject(v, indent, out)
	local items = v.items
	if #items == 0 then out[#out + 1] = "{}"; return end
	local inner = indent .. "  "
	out[#out + 1] = "{\n"
	for i = 1, #items, 2 do
		out[#out + 1] = inner .. quote(items[i]) .. ": "
		encode(items[i + 1], inner, out)
		out[#out + 1] = (i + 1 < #items) and ",\n" or "\n"
	end
	out[#out + 1] = indent .. "}"
end

encode = function(v, indent, out)
	local t = type(v)
	if v == nil or v == NULL then
		out[#out + 1] = "null"
	elseif t == "boolean" then
		out[#out + 1] = v and "true" or "false"
	elseif t == "number" then
		out[#out + 1] = encodeNumber(v)
	elseif t == "string" then
		out[#out + 1] = encodeString(v)
	elseif t == "table" and v.kind == OBJECT then
		encodeObject(v, indent, out)
	elseif t == "table" and v.kind == ARRAY then
		encodeArray(v, indent, out)
	else
		error("OracleJson: can't encode a " .. t)
	end
end

function OracleJson.encode(v)
	local out = {}
	encode(v, "", out)
	return table.concat(out) .. "\n"
end
