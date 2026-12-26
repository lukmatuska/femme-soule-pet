using System.Text.Json.Serialization;

namespace JiuguiPet;

internal sealed class SpriteStateSpec
{
    [JsonPropertyName("frames")]
    public List<string> Frames { get; set; } = new();

    [JsonPropertyName("frame_ms")]
    public int FrameMs { get; set; } = 90;

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;

    [JsonPropertyName("anchor")]
    public string Anchor { get; set; } = "bottom";
}

internal sealed class SpriteManifest
{
    [JsonPropertyName("states")]
    public Dictionary<string, SpriteStateSpec> States { get; set; } = new();
}
