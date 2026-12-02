using System.Net.Http.Json;

namespace LoSpoof;

internal static class AvatarLookup
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static async Task<Uri?> HeadshotUriAsync(long userId)
    {
        try
        {
            var response = await HttpClient.GetFromJsonAsync<HeadshotResponse>(
                $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={userId}&size=60x60&format=Png&isCircular=false");
            return response?.Data.FirstOrDefault()?.ImageUrl is { } imageUrl && Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
                ? uri
                : null;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private sealed record HeadshotResponse(List<Headshot> Data);

    private sealed record Headshot(string? ImageUrl);
}
