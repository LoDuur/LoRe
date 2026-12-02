--!strict
local PluginUpdate = {}

local HttpService = game:GetService("HttpService")

type LatestResponse = {
    latest: string,
    updateAvailable: boolean,
}

type InstallResponse = {
    installed: string,
}

function PluginUpdate.check(port: number, currentVersion: string): LatestResponse?
    local success, body = pcall(HttpService.GetAsync, HttpService, `http://localhost:{port}/plugin/latest?current={currentVersion}`)
    if not success then return nil end

    local decoded, result = pcall(HttpService.JSONDecode, HttpService, body)
    if not decoded then return nil end
    return result :: LatestResponse
end

function PluginUpdate.install(port: number): (boolean, string)
    local success, body = pcall(HttpService.PostAsync, HttpService, `http://localhost:{port}/plugin/update`, "{}")
    if not success then return false, body end

    local decoded, result = pcall(HttpService.JSONDecode, HttpService, body)
    if not decoded then return false, "Invalid response from LoSpoof." end
    return true, (result :: InstallResponse).installed
end

return PluginUpdate
