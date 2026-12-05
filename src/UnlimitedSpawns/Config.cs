using System.Drawing;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;

namespace UnlimitedSpawns
{
    public class PluginConfig : BasePluginConfig
    {
        public const int DefaultPlayerVisibility = 70;
        public const int DefaultPlayerColorTint = 80;
        public const float DefaultSeparationDistance = 150f;
        public const float DefaultSeparationHeight = 72f;

        public const string GhostModeColor = "color";
        public const string GhostModeInvisible = "invisible";
        public const string GhostModeGlow = "glow";
        public const string DefaultGhostMode = GhostModeGlow;

        public const string DefaultTerroristGhostColorHex = "#F0A848";
        public const string DefaultCounterTerroristGhostColorHex = "#4A6F9B";

        public static readonly Color DefaultTerroristGhostColor =
            ParseHexColorOrDefault(DefaultTerroristGhostColorHex, Color.Empty);

        public static readonly Color DefaultCounterTerroristGhostColor =
            ParseHexColorOrDefault(DefaultCounterTerroristGhostColorHex, Color.Empty);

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
        /// How a ghosted player is marked visually: "color" tints the player in the team color,
        /// "invisible" fades the player using <see cref="PlayerVisibility"/>, and "glow" adds a
        /// team-colored glow that is only visible to teammates.
        /// </summary>
        [JsonPropertyName("player_ghost_mode")]
        public string PlayerGhostMode { get; set; } = DefaultGhostMode;

        /// <summary>
        /// Strength (0-100) of the team-color tint applied while collision is disabled.
        /// Only used when <see cref="PlayerGhostMode"/> is "color".
        /// </summary>
        [JsonPropertyName("player_color_tint")]
        public int PlayerColorTint { get; set; } = DefaultPlayerColorTint;

        /// <summary>
        /// Terrorist color used by the "color" and "glow" ghost modes. Accepts #RRGGBB or RRGGBB.
        /// Invalid values fall back to the default and are written back to the config.
        /// </summary>
        [JsonPropertyName("terrorist_ghost_color")]
        [JsonConverter(typeof(HexColorJsonConverter))]
        public string TerroristGhostColor { get; set; } = DefaultTerroristGhostColorHex;

        /// <summary>
        /// Counter-terrorist color used by the "color" and "glow" ghost modes. Accepts #RRGGBB or RRGGBB.
        /// Invalid values fall back to the default and are written back to the config.
        /// </summary>
        [JsonPropertyName("counter_terrorist_ghost_color")]
        [JsonConverter(typeof(HexColorJsonConverter))]
        public string CounterTerroristGhostColor { get; set; } = DefaultCounterTerroristGhostColorHex;

        /// <summary>
        /// Visibility percentage (0-100) applied while player collision is disabled.
        /// Only used when <see cref="PlayerGhostMode"/> is "invisible". 100 leaves players fully visible.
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

        /// <summary>
        /// When enabled, detailed diagnostic messages about spawn filling, team limits and
        /// collision handling are written to the server log.
        /// </summary>
        [JsonPropertyName("debug")]
        public bool Debug { get; set; } = false;

        /// <summary>
        /// Validate and normalize all values. Invalid hex colors are replaced with the defaults.
        /// </summary>
        public void Normalize()
        {
            if (SeparationDistance < 1f)
            {
                SeparationDistance = 1f;
            }

            if (SeparationHeight < 1f)
            {
                SeparationHeight = 1f;
            }

            PlayerGhostMode = (PlayerGhostMode ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                GhostModeColor => GhostModeColor,
                GhostModeInvisible => GhostModeInvisible,
                _ => DefaultGhostMode,
            };

            PlayerColorTint = Math.Clamp(PlayerColorTint, 0, 100);
            PlayerVisibility = Math.Clamp(PlayerVisibility, 0, 100);

            TerroristGhostColor = NormalizeHexColor(TerroristGhostColor, DefaultTerroristGhostColorHex);
            CounterTerroristGhostColor = NormalizeHexColor(CounterTerroristGhostColor, DefaultCounterTerroristGhostColorHex);

            TerroristMaxSpawns = NormalizeSpawnLimit(TerroristMaxSpawns);
            CounterTerroristMaxSpawns = NormalizeSpawnLimit(CounterTerroristMaxSpawns);
        }

        private static string NormalizeHexColor(string? value, string fallback) =>
            TryParseHexColor(value, out Color color) ? FormatHexColor(color) : fallback;

        private static int NormalizeSpawnLimit(int value) =>
            value < 0 ? UnlimitedSpawnLimit : value;

        /// <summary>
        /// Keeps non-string JSON values from aborting config deserialization. The empty
        /// string is invalid, so <see cref="Normalize"/> applies the default color.
        /// </summary>
        private sealed class HexColorJsonConverter : JsonConverter<string>
        {
            public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.String)
                {
                    return reader.GetString() ?? string.Empty;
                }

                reader.Skip();
                return string.Empty;
            }

            public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
                writer.WriteStringValue(value);
        }

        /// <summary>
        /// Parse a #RRGGBB or RRGGBB color string. Whitespace and the leading # are optional.
        /// </summary>
        public static bool TryParseHexColor(string? value, out Color color)
        {
            color = Color.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            ReadOnlySpan<char> hex = value.AsSpan().Trim();
            if (hex.Length > 0 && hex[0] == '#')
            {
                hex = hex[1..];
            }

            if (hex.Length != 6 ||
                !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            {
                return false;
            }

            color = Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return true;
        }

        public static Color ParseHexColorOrDefault(string? value, Color fallback) =>
            TryParseHexColor(value, out Color color) ? color : fallback;

        private static string FormatHexColor(Color color) =>
            $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    public partial class UnlimitedSpawns : IPluginConfig<PluginConfig>
    {
        public required PluginConfig Config { get; set; }

        public void OnConfigParsed(PluginConfig config)
        {
            Config = config;
            Config.Normalize();

            LogInfo(
                "Configuration loaded: terrorist_max_spawns={TerroristMaxSpawns}, " +
                "counter_terrorist_max_spawns={CounterTerroristMaxSpawns}, " +
                "override_max_team_players={OverrideMaxTeamPlayers}, " +
                "player_ghost_mode={PlayerGhostMode}, debug={Debug}.",
                Config.TerroristMaxSpawns,
                Config.CounterTerroristMaxSpawns,
                Config.OverrideMaxTeamPlayers,
                Config.PlayerGhostMode,
                Config.Debug);

            LogDebug(
                "Normalized configuration: separation_distance={SeparationDistance}, " +
                "separation_height={SeparationHeight}, player_color_tint={PlayerColorTint}, " +
                "player_visibility={PlayerVisibility}, terrorist_ghost_color={TerroristGhostColor}, " +
                "counter_terrorist_ghost_color={CounterTerroristGhostColor}.",
                Config.SeparationDistance,
                Config.SeparationHeight,
                Config.PlayerColorTint,
                Config.PlayerVisibility,
                Config.TerroristGhostColor,
                Config.CounterTerroristGhostColor);

            _separationDistanceSquared = Config.SeparationDistance * Config.SeparationDistance;
            _separationHeight = Config.SeparationHeight;
            _ghostAlpha = ToAlpha(Config.PlayerVisibility);
            _ghostMode = Config.PlayerGhostMode switch
            {
                PluginConfig.GhostModeColor => GhostVisualMode.Color,
                PluginConfig.GhostModeInvisible => GhostVisualMode.Invisible,
                _ => GhostVisualMode.Glow,
            };
            _ghostColorTint = Config.PlayerColorTint;
            _terroristGhostColor = PluginConfig.ParseHexColorOrDefault(
                Config.TerroristGhostColor,
                PluginConfig.DefaultTerroristGhostColor);
            _counterTerroristGhostColor = PluginConfig.ParseHexColorOrDefault(
                Config.CounterTerroristGhostColor,
                PluginConfig.DefaultCounterTerroristGhostColor);

            // A config reload while a map is running should take effect immediately.
            RefreshGhostVisuals();

            // Persist normalized values so invalid colors and clamped numbers are written back.
            try
            {
                Config.Update();
                LogDebug("Normalized configuration persisted to disk.");
            }
            catch (Exception ex)
            {
                LogWarning(ex, "Failed to persist the normalized UnlimitedSpawns configuration.");
            }

            // On initial startup the spawns have not been filled yet, so the map-start
            // timer picks up the new values instead.
            if (_spawnsFilled)
            {
                ApplyMaxTeamPlayers();

                int terroristTarget = TerroristSpawnTarget;
                int counterTerroristTarget = CounterTerroristSpawnTarget;
                if (terroristTarget != _filledTargetT || counterTerroristTarget != _filledTargetCt)
                {
                    LogInfo(
                        "Spawn targets changed by configuration reload (T {OldTerroristTarget}->{TerroristTarget}, " +
                        "CT {OldCounterTerroristTarget}->{CounterTerroristTarget}); refilling spawns.",
                        _filledTargetT,
                        terroristTarget,
                        _filledTargetCt,
                        counterTerroristTarget);
                    EnsureSpawns();
                }
                else
                {
                    LogDebug("Configuration reload did not change the active spawn targets.");
                }
            }
        }
    }
}
