--!strict
local UiLibrary = require("../UiLibrary")
local Tab = require("../UiLibrary/Tab")

local function isUserId(value: any): boolean
    return type(value) == "number" and value > 0 and value % 1 == 0
end

local function loadUserIds(plugin: Plugin, settingKey: string): { number }
    local saved = plugin:GetSetting(settingKey)
    local userIds = {}
    if type(saved) ~= "table" then return userIds end

    for _, userId in saved do
        if isUserId(userId) and not table.find(userIds, userId) then
            table.insert(userIds, userId)
        end
    end
    return userIds
end

local function parseUserIds(input: string): { number }?
    local userIds = {}
    for word in string.gmatch(input, "[^,%s]+") do
        local userId = tonumber(word)
        if userId == 0 then return {} end
        if not isUserId(userId) then return nil end
        if not table.find(userIds, userId) then
            table.insert(userIds, userId :: number)
        end
    end
    return userIds
end

local function describe(userIds: { number }): string
    if #userIds == 0 then return "Access: default" end
    return `Access: {table.concat(userIds, ", ")}`
end

return function(ui: UiLibrary.Ui, plugin: Plugin, tab: Tab.Tab, settingKey: string): () -> { number }
    local userIds = loadUserIds(plugin, settingKey)

    local input
    input = tab:CreateSplit():CreateInput("Access User IDs (comma separated, 0 = default)", function(text)
        local parsed = parseUserIds(text)
        if not parsed then
            ui:Notify("Notification", "Enter Roblox user IDs separated by commas, or 0 for default.")
            return
        end

        userIds = parsed
        plugin:SetSetting(settingKey, userIds)
        input.instance.TextBox.PlaceholderText = describe(userIds)
    end)
    input.instance.TextBox.PlaceholderText = describe(userIds)

    return function()
        return userIds
    end
end
