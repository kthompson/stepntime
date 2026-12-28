-- Runs the dump once the first screen is on, then quits the game.
return Def.ActorFrame {
	OnCommand = function(self)
		self:sleep(0.1):queuecommand("Dump")
	end,
	DumpCommand = function(self)
		local ok, err = pcall(OracleDumpAll)
		if not ok then
			Warn("Oracle: dump failed: " .. tostring(err))
		end
		SCREENMAN:SetNewScreen("ScreenExit")
	end,
}
