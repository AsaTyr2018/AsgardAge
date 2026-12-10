-- Replaces only CreateGameRatingWnd in the matching active 64-bit UI chunk.
return function(id, parent)
    local wnd
    if parent == "UIParent" then
        wnd = UIParent:CreateWidget("emptywidget", id, parent)
    else
        wnd = parent:CreateChildWidget("emptywidget", id, 0, true)
    end
    wnd:EnablePick(true)
    wnd:AddAnchor("TOPLEFT", "UIParent", 0, 0)
    wnd:AddAnchor("BOTTOMRIGHT", "UIParent", 0, 0)
    local background = wnd:CreateColorDrawableByKey("login_stage_black_bg", "background")
    background:AddAnchor("TOPLEFT", wnd, 0, 0)
    background:AddAnchor("BOTTOMRIGHT", wnd, 0, 0)
    local fallback = wnd:CreateImageDrawable(LOGIN_STAGE_TEXTURE_PATH.GAME_GRADE_BG, "background")
    fallback:AddAnchor("TOPLEFT", wnd, 0, 0)
    fallback:AddAnchor("BOTTOMRIGHT", wnd, 0, 0)
    local avi = wnd:CreateChildWidget("avi", "asgardageIntro", 0, true)
    avi:Show(false)
    local skip = wnd:CreateChildWidget("button", "skipIntro", 0, true)
    skip:SetText(X2Locale:GetLocale() == "de" and "Intro überspringen" or "Skip intro")
    skip:SetStyle("login_stage_text_default")
    skip:SetExtent(190, 38)
    skip:AddAnchor("BOTTOMRIGHT", wnd, -28, -24)
    skip:EnableFocus(true)
    local elapsed, finished, playing = 0, false, false
    local duration = 60209
    local function fit()
        local width, height = wnd:GetWidth(), wnd:GetHeight()
        if width <= 0 or height <= 0 then return end
        local scale = math.min(width / 1280, height / 720)
        avi:RemoveAllAnchors()
        avi:SetExtent(math.floor(1280 * scale), math.floor(720 * scale))
        avi:AddAnchor("CENTER", wnd, 0, 0)
    end
    local function stop()
        if playing then
            -- SetAviName reloads the native player and releases its former A/V stream.
            -- An empty filename is ignored by the native binding, so use the shipped silent clip.
            pcall(avi.SetAviName, avi, "game/objects/machinima/avi/black.avi")
            playing = false
        end
        avi:Show(false)
    end
    local function finish()
        if finished then return end
        finished = true
        wnd:ReleaseHandler("OnUpdate")
        stop()
        X2LoginCharacter:EndCurrentLoginStage()
    end
    function wnd:OnUpdate(dt)
        elapsed = elapsed + math.max(0, tonumber(dt) or 0)
        if elapsed >= duration then finish() end
    end
    function wnd:OnShow()
        elapsed, finished = 0, false
        fit()
        avi:Show(true)
        playing = pcall(avi.SetAviName, avi, "game/objects/machinima/avi/asgardage_intro_v1.avi")
        if not playing then avi:Show(false); duration = 4000 else duration = 60209 end
        wnd:SetHandler("OnUpdate", wnd.OnUpdate)
        if type(skip.SetFocus) == "function" then pcall(skip.SetFocus, skip) end
    end
    function wnd:OnHide()
        finished = true
        wnd:ReleaseHandler("OnUpdate")
        stop()
    end
    function wnd:OnScale()
        wnd:AddAnchor("TOPLEFT", "UIParent", 0, 0)
        wnd:AddAnchor("BOTTOMRIGHT", "UIParent", 0, 0)
        fit()
    end
    local function keyUp(self, key)
        if key == "ESCAPE" or key == "escape" or key == "ESC" or key == 27 then finish() end
    end
    wnd:SetHandler("OnShow", wnd.OnShow)
    wnd:SetHandler("OnHide", wnd.OnHide)
    wnd:SetHandler("OnScale", wnd.OnScale)
    wnd:SetHandler("OnKeyUp", keyUp)
    skip:SetHandler("OnKeyUp", keyUp)
    skip:SetHandler("OnClick", finish)
    return wnd
end
