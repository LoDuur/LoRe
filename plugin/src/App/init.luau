--!strict
local App = {}

local UiLibrary = require("./UiLibrary")
local PluginUpdate = require("@self/PluginUpdate")

local currentVersion = script.Parent.Parent.Version.Value
local tabOrder = {
    "Animation",
    "Sound",
    "Mesh",
    "Replace",
    "Filter",
    "Themes",
    "Settings"
}

function App.init(ui: UiLibrary.Ui, plugin: Plugin)
    for _, tabName in tabOrder do
        local tab = script.Tabs:FindFirstChild(tabName)
        assert(tab, "tab not found")
        task.spawn(require(tab), ui, plugin)
    end

    local latest = PluginUpdate.check(plugin:GetSetting("Port"), currentVersion)
    if latest and latest.updateAvailable then
        ui:Notify("Notification", `LoSpoof plugin {latest.latest} is available. Click Update plugin in Settings.`)
    end
end

return App