--!strict
local getFilterOptions = require("../GetFilterOptions")
local permissionUsersInput = require("../PermissionUsersInput")
local reuploadIds = require("../ReuploadIds")
local UiLibrary = require("../../UiLibrary")

local Selection = game:GetService("Selection")

return function(ui: UiLibrary.Ui, plugin: Plugin)
    local tab = ui:CreateTab("Sound")
    local getPermissionUserIds = permissionUsersInput(ui, plugin, tab, "SoundPermissionUserIds")

    tab:CreateButton("Reupload", function()
        local filter = getFilterOptions(plugin, game:GetDescendants())
        table.insert(filter.WhitelistedInstances, "Sound")

		reuploadIds(plugin, ui, filter, "Sound", _G.getPlaceList(), getPermissionUserIds()) -- forgive me
	end)
	
	tab:CreateButton("Reupload Selected", function()
        local filter = {
            WhitelistedInstances = { "Sound", "StringValue", "NumberValue", "IntValue", "LuaSourceContainer" },
            Instances = Selection:Get()
        }

        reuploadIds(plugin, ui, filter, "Sound", _G.getPlaceList(), getPermissionUserIds()) -- forgive me
	end)


end
