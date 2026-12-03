using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace UnlimitedSpawns
{
    public class PluginConfig : BasePluginConfig
    {
        public const int DefaultPlayerVisibility = 70;
        public const float DefaultSeparationDistance = 150f;
        public const float DefaultSeparationHeight = 72f;

        private const int UnlimitedSpawnLimit = -1;

        /// <summary>
        /// Horizontal distance (game units) a ghosted pawn must keep from every other living pawn
        /// on the same level before player collision is restored.
        /// </summary>
        [JsonPropertyName("separation_distance")]
        public float SeparationDistance { get; set; } = DefaultSeparationDistance;

        /// <summary>
        /// Maximum vertical distance (game units) for two pawns to be considered overlapping.
        /// Pawns further apart vertically (for example on different floors) are ignored by the
        /// separation check, so they do not keep collision disabled.
        /// </summary>
        [JsonPropertyName("separation_height")]
        public float SeparationHeight { get; set; } = DefaultSeparationHeight;

        /// <summary>
        /// Visibility percentage (0-100) applied while player collision is disabled.
        /// 100 leaves players fully visible.
        /// </summary>
        [JsonPropertyName("player_visibility")]
        public int PlayerVisibility { get; set; } = DefaultPlayerVisibility;

        /// <summary>
        /// Maximum number of terrorist spawn points. A negative value uses half of the server's max players.
        /// </summary>
        [JsonPropertyName("terrorist_max_spawns")]
        public int TerroristMaxSpawns { get; set; } = UnlimitedSpawnLimit;

        /// <summary>
        /// Maximum number of counter-terrorist spawn points. A negative value uses half of the server's max players.
        /// </summary>
        [JsonPropertyName("counter_terrorist_max_spawns")]
        public int CounterTerroristMaxSpawns { get; set; } = UnlimitedSpawnLimit;

        /// <summary>
        /// When enabled, the resolved spawn limits are also applied to the game rules team size limits.
        /// </summary>
        [JsonPropertyName("override_max_team_players")]
        public bool OverrideMaxTeamPlayers { get; set; } = true;

        public void Update()
        {
            if (SeparationDistance < 1f)
            {
                SeparationDistance = 1f;
            }

            if (SeparationHeight < 1f)
            {
                SeparationHeight = 1f;
            }

            PlayerVisibility = Math.Clamp(PlayerVisibility, 0, 100);

            TerroristMaxSpawns = NormalizeSpawnLimit(TerroristMaxSpawns);
            CounterTerroristMaxSpawns = NormalizeSpawnLimit(CounterTerroristMaxSpawns);
        }

        private static int NormalizeSpawnLimit(int value) =>
            value < 0 ? UnlimitedSpawnLimit : value;
    }

    public partial class UnlimitedSpawns : IPluginConfig<PluginConfig>
    {
        public required PluginConfig Config { get; set; }

        public void OnConfigParsed(PluginConfig config)
        {
            Config = config;
            Config.Update();
            _separationDistanceSquared = Config.SeparationDistance * Config.SeparationDistance;
            _separationHeight = Config.SeparationHeight;
            _ghostAlpha = ToAlpha(Config.PlayerVisibility);

            // A config reload while a map is running should take effect immediately.
            // On initial startup the spawns have not been filled yet, so the map-start
            // timer picks up the new values instead.
            if (_spawnsFilled)
            {
                ApplyMaxTeamPlayers();

                if (TerroristSpawnTarget != _filledTargetT || CounterTerroristSpawnTarget != _filledTargetCt)
                {
                    EnsureSpawns();
                }
            }
        }
    }
}
