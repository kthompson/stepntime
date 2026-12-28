-- Dumps every loaded song to JSON in the oracle output format, version 1
-- (docs/design/oracle-output.md). Called once by "ScreenOracle overlay.lua".

local J = OracleJson
local O, A, N = J.object, J.array, J.null

local FORMAT_VERSION = 1
local OUTPUT_DIR = "/Save/Oracle/"
-- Written by the runner: the full commit SHA of the ITGmania build.
local COMMIT_FILE = "/Save/OracleCommit.txt"
-- Written by the theme when it finishes: counts and per-song errors.
local STATUS_FILE = "/Save/OracleStatus.json"

local PLAYERS = { "PlayerNumber_P1", "PlayerNumber_P2" }
local RADAR_CATEGORIES = {
	"Stream", "Voltage", "Air", "Freeze", "Chaos",
	"Notes", "TapsAndHolds", "Jumps", "Holds", "Mines",
	"Hands", "Rolls", "Lifts", "Fakes",
}

local function readFile(path)
	local f = RageFileUtil.CreateRageFile()
	local text = nil
	if f:Open(path, 1) then
		text = f:Read()
		f:Close()
	end
	f:destroy()
	return text
end

local function writeFile(path, text)
	local f = RageFileUtil.CreateRageFile()
	if not f:Open(path, 2) then
		local err = f:GetError()
		f:destroy()
		error("can't open " .. path .. " for writing: " .. tostring(err))
	end
	f:Write(text)
	f:Close()
	f:destroy()
end

local function numberPair(t)
	return A { t[1], t[2] }
end

local function bpmFlags(x)
	return O {
		"constant", x:IsDisplayBpmConstant(),
		"random", x:IsDisplayBpmRandom(),
		"secret", x:IsDisplayBpmSecret(),
	}
end

-- Segment getters with `true` return { {beat, value...}, ... }; name the values.
local SEGMENTS = {
	{ "bpms", "GetBPMsAndTimes", { "bpm" } },
	{ "stops", "GetStops", { "seconds" } },
	{ "delays", "GetDelays", { "seconds" } },
	{ "warps", "GetWarps", { "length" } },
	{ "fakes", "GetFakes", { "length" } },
	{ "timeSignatures", "GetTimeSignatures", { "numerator", "denominator" } },
	{ "tickcounts", "GetTickcounts", { "ticks" } },
	{ "combos", "GetCombos", { "hit", "miss" } },
	{ "speeds", "GetSpeeds", { "ratio", "delay", "unit" } },
	{ "scrolls", "GetScrolls", { "ratio" } },
	{ "labels", "GetLabels", { "label" } },
}

local function segments(td, getter, names)
	local out = {}
	for i, seg in ipairs(td[getter](td, true)) do
		local fields = { "beat", seg[1] }
		for k, name in ipairs(names) do
			fields[#fields + 1] = name
			fields[#fields + 1] = J.orNull(seg[k + 1])
		end
		out[i] = O(fields)
	end
	return out
end

local function timing(td, env)
	local fields = {}
	local raw = {}
	for _, s in ipairs(SEGMENTS) do
		local list = segments(td, s[2], s[3])
		raw[s[1]] = td[s[2]](td, true)
		fields[#fields + 1] = s[1]
		fields[#fields + 1] = A(list)
	end
	local t0 = td:GetElapsedTimeFromBeat(0)
	fields[#fields + 1] = "timeAtBeat0"
	fields[#fields + 1] = t0
	fields[#fields + 1] = "offset"
	fields[#fields + 1] = -(t0 + env.musicRate * env.globalOffsetSeconds)
	return O(fields), raw
end

local function timeSamples(td, raw, lastBeat)
	local beats, seen = {}, {}
	local function add(b)
		if not seen[b] then seen[b] = true; beats[#beats + 1] = b end
	end
	for b = 0, math.ceil(lastBeat) do add(b) end
	for _, key in ipairs { "bpms", "stops", "delays", "warps", "fakes" } do
		for _, seg in ipairs(raw[key]) do add(seg[1]) end
	end
	for _, seg in ipairs(raw.warps) do add(seg[1] + seg[2]) end
	table.sort(beats)
	local out = {}
	for i, b in ipairs(beats) do
		out[i] = O { "beat", b, "time", td:GetElapsedTimeFromBeat(b) }
	end
	return A(out)
end

local function radar(steps, pn)
	local rv = steps:GetRadarValues(pn)
	local fields = {}
	for _, cat in ipairs(RADAR_CATEGORIES) do
		fields[#fields + 1] = cat
		fields[#fields + 1] = rv:GetValue("RadarCategory_" .. cat)
	end
	return O(fields)
end

local function perPlayer(fn)
	local fields = {}
	for _, pn in ipairs(PLAYERS) do
		fields[#fields + 1] = pn
		fields[#fields + 1] = fn(pn)
	end
	return O(fields)
end

local function chart(song, steps, index, env)
	local td = steps:GetTimingData()
	local timingObj, raw = timing(td, env)
	return O {
		"index", index,
		"stepsType", steps:GetStepsType(),
		"difficulty", steps:GetDifficulty(),
		"meter", steps:GetMeter(),
		"description", steps:GetDescription(),
		"chartName", steps:GetChartName(),
		"chartStyle", steps:GetChartStyle(),
		"credit", steps:GetAuthorCredit(),
		"filename", steps:GetFilename(),
		"displayBpm", numberPair(steps:GetDisplayBpms()),
		"displayBpmFlags", bpmFlags(steps),
		"usesOwnTiming", song:IsStepsUsingDifferentTiming(steps),
		"timing", timingObj,
		"grooveStats", O {
			"hash", steps:GetGrooveStatsHash(),
			"version", steps:GetGrooveStatsHashVersion(),
		},
		"radar", perPlayer(function(pn) return radar(steps, pn) end),
		"notesPerMeasure", perPlayer(function(pn)
			return A(steps:GetNotesPerMeasure(pn))
		end),
		"timeSamples", timeSamples(td, raw, song:GetLastBeat()),
	}
end

local function bgChanges(song)
	local out = {}
	for i, c in ipairs(song:GetBGChanges()) do
		out[i] = O {
			"startBeat", c.start_beat,
			"rate", c.rate,
			"transition", c.transition,
			"effect", c.effect,
			"file1", c.file1,
			"file2", c.file2,
			"color1", c.color1,
			"color2", c.color2,
		}
	end
	return A(out)
end

local function asset(path)
	return J.orNull(path, true)
end

local function songFolder(song)
	return song:GetSongDir():gsub("/+$", ""):match("([^/]+)$")
end

local function packObject(song)
	local group = SONGMAN:GetGroup(song)
	if not group then return N end
	return O {
		"name", song:GetGroupName(),
		"hasPackIni", group:HasPackIni(),
		"syncOffset", group:GetSyncOffset(),
	}
end

local function songObject(song, env)
	local songTiming = timing(song:GetTimingData(), env)
	return O {
		"songDir", song:GetSongDir(),
		"songFilePath", song:GetSongFilePath(),
		"title", song:GetDisplayMainTitle(),
		"subtitle", song:GetDisplaySubTitle(),
		"artist", song:GetDisplayArtist(),
		"transliteration", O {
			"title", song:GetTranslitMainTitle(),
			"subtitle", song:GetTranslitSubTitle(),
			"artist", song:GetTranslitArtist(),
		},
		"genre", song:GetGenre(),
		"origin", song:GetOrigin(),
		"assets", O {
			"music", asset(song:GetMusicPath()),
			"previewMusic", asset(song:GetPreviewMusicPath()),
			"banner", asset(song:GetBannerPath()),
			"background", asset(song:GetBackgroundPath()),
			"jacket", asset(song:GetJacketPath()),
			"cdTitle", asset(song:GetCDTitlePath()),
			"lyrics", asset(song:GetLyricsPath()),
		},
		"preview", O {
			"start", song:GetSampleStart(),
			"length", song:GetSampleLength(),
		},
		"displayBpm", numberPair(song:GetDisplayBpms()),
		"displayBpmFlags", bpmFlags(song),
		"firstBeat", song:GetFirstBeat(),
		"lastBeat", song:GetLastBeat(),
		"firstSecond", song:GetFirstSecond(),
		"lastSecond", song:GetLastSecond(),
		"musicLengthSeconds", song:MusicLengthSeconds(),
		"bgChanges", bgChanges(song),
		"timing", songTiming,
	}
end

local function environment()
	return {
		globalOffsetSeconds = PREFSMAN:GetPreference("GlobalOffsetSeconds"),
		musicRate = GAMESTATE:GetSongOptionsObject("ModsLevel_Current"):MusicRate(),
		defaultSyncOffset = PREFSMAN:GetPreference("DefaultSyncOffset"),
		showNativeLanguage = PREFSMAN:GetPreference("ShowNativeLanguage"),
	}
end

local function dumpSong(song, env, header)
	local charts = {}
	for i, steps in ipairs(song:GetAllSteps()) do
		charts[i] = chart(song, steps, i - 1, env)
	end
	local doc = O {
		"version", FORMAT_VERSION,
		"itgmania", header,
		"environment", O {
			"globalOffsetSeconds", env.globalOffsetSeconds,
			"musicRate", env.musicRate,
			"defaultSyncOffset", env.defaultSyncOffset,
			"showNativeLanguage", env.showNativeLanguage,
		},
		"pack", packObject(song),
		"song", songObject(song, env),
		"charts", A(charts),
	}
	local path = OUTPUT_DIR .. song:GetGroupName() .. "/" .. songFolder(song) .. ".json"
	writeFile(path, J.encode(doc))
	return path
end

function OracleDumpAll()
	local commit = readFile(COMMIT_FILE)
	commit = commit and commit:match("^%s*(%x+)%s*$")
	local header = O {
		"version", ProductVersion(),
		"commit", J.orNull(commit),
	}
	local env = environment()
	local songs = SONGMAN:GetAllSongs()
	local written, errors = {}, {}
	for _, song in ipairs(songs) do
		local ok, result = pcall(dumpSong, song, env, header)
		if ok then
			written[#written + 1] = result
		else
			errors[#errors + 1] = O { "songDir", song:GetSongDir(), "error", tostring(result) }
			Warn("Oracle: " .. song:GetSongDir() .. ": " .. tostring(result))
		end
	end
	table.sort(written)
	writeFile(STATUS_FILE, J.encode(O {
		"songs", #songs,
		"written", A(written),
		"errors", A(errors),
	}))
end
