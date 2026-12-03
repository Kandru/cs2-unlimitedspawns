using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace UnlimitedSpawns
{
    public class PluginConfig : BasePluginConfig
    {
        /// <summary>
        /// Horizontal distance (game units) a ghosted pawn must keep from every other living pawn before player collision is restored.
        /// </summary>
        [JsonPropertyName("separation_distance")]
        public float SeparationDistance { get; set; } = 150f;

        /// <summary>
        /// Visibility percentage (0-100) applied while player collision is disabled.
        /// 100 leaves players fully visible.
        /// </summary>
        [JsonPropertyName("player_visibility")]
        public int PlayerVisibility { get; set; } = 70;

        public void Update()
        {
            if (SeparationDistance < 1f)
            {
                SeparationDistance = 1f;
            }

            PlayerVisibility = Math.Clamp(PlayerVisibility, 0, 100);
        }
    }

    public partial class UnlimitedSpawns : IPluginConfig<PluginConfig>
    {
        public required PluginConfig Config { get; set; }

        public void OnConfigParsed(PluginConfig config)
        {
            Config = config;
            Config.Update();
            _separationDistanceSquared = Config.SeparationDistance * Config.SeparationDistance;
            _ghostAlpha = (byte)Math.Round(Config.PlayerVisibility * 255.0 / 100.0, MidpointRounding.AwayFromZero);
        }
    }
}
