using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private const string GameRulesDesignerName = "cs_gamerules";

        private int _loggedTeamLimitT = int.MinValue;
        private int _loggedTeamLimitCt = int.MinValue;
        private bool _loggedTeamLimitOverride;

        private readonly record struct SpawnTargetInfo(int Value, string Reason);

        private int TerroristSpawnTarget => TerroristSpawnTargetInfo.Value;

        private int CounterTerroristSpawnTarget => CounterTerroristSpawnTargetInfo.Value;

        private SpawnTargetInfo TerroristSpawnTargetInfo =>
            ResolveSpawnTarget(Config.TerroristMaxSpawns, "terrorist_max_spawns");

        private SpawnTargetInfo CounterTerroristSpawnTargetInfo =>
            ResolveSpawnTarget(Config.CounterTerroristMaxSpawns, "counter_terrorist_max_spawns");

        /// <summary>
        /// Resolve a configured spawn limit. Negative values mean unlimited and fall back to
        /// half of the server's player slots, rounded up so uneven slot counts are split evenly.
        /// </summary>
        private static SpawnTargetInfo ResolveSpawnTarget(int configured, string settingName)
        {
            if (configured >= 0)
            {
                return new SpawnTargetInfo(configured, $"{settingName}={configured}");
            }

            int target = (Server.MaxPlayers + 1) / 2;
            return new SpawnTargetInfo(
                target,
                $"half of MaxPlayers ({Server.MaxPlayers}) because {settingName}={configured}");
        }

        private void ResetTeamLimitLogState()
        {
            _loggedTeamLimitT = int.MinValue;
            _loggedTeamLimitCt = int.MinValue;
            _loggedTeamLimitOverride = false;
        }

        /// <summary>
        /// Apply the resolved spawn limits to the game rules team size limits.
        /// The game rules entity is recreated on every map, so it is looked up each round.
        /// </summary>
        private void ApplyMaxTeamPlayers()
        {
            SpawnTargetInfo terroristTarget = TerroristSpawnTargetInfo;
            SpawnTargetInfo counterTerroristTarget = CounterTerroristSpawnTargetInfo;

            if (!Config.OverrideMaxTeamPlayers)
            {
                _loggedTeamLimitOverride = false;
                LogDebug(
                    "Game rule team limit override is disabled; leaving existing limits alone " +
                    "(T target {TerroristTarget}, CT target {CounterTerroristTarget}).",
                    terroristTarget.Value,
                    counterTerroristTarget.Value);
                return;
            }

            int gameRuleCount = 0;
            foreach (CCSGameRulesProxy proxy in
                     Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>(GameRulesDesignerName))
            {
                if (proxy.GameRules is not { } rules)
                {
                    LogDebug("Skipping cs_gamerules proxy without game rules.");
                    continue;
                }

                rules.NumSpawnableTerrorist = terroristTarget.Value;
                rules.MaxNumTerrorists = terroristTarget.Value;
                rules.NumSpawnableCT = counterTerroristTarget.Value;
                rules.MaxNumCTs = counterTerroristTarget.Value;
                gameRuleCount++;
            }

            if (gameRuleCount == 0)
            {
                LogDebug(
                    "No usable cs_gamerules entity found; team limits were not applied " +
                    "(T target {TerroristTarget}, CT target {CounterTerroristTarget}).",
                    terroristTarget.Value,
                    counterTerroristTarget.Value);
                return;
            }

            if (!_loggedTeamLimitOverride ||
                terroristTarget.Value != _loggedTeamLimitT ||
                counterTerroristTarget.Value != _loggedTeamLimitCt)
            {
                LogInfo(
                    "Game rule team limits applied: T={TerroristTarget} ({TerroristReason}), " +
                    "CT={CounterTerroristTarget} ({CounterTerroristReason}); " +
                    "{GameRuleCount} cs_gamerules entity(ies) updated.",
                    terroristTarget.Value,
                    terroristTarget.Reason,
                    counterTerroristTarget.Value,
                    counterTerroristTarget.Reason,
                    gameRuleCount);

                _loggedTeamLimitT = terroristTarget.Value;
                _loggedTeamLimitCt = counterTerroristTarget.Value;
                _loggedTeamLimitOverride = true;
            }

            LogDebug(
                "Applied game rule team limits to {GameRuleCount} cs_gamerules entity(ies): " +
                "T={TerroristTarget}, CT={CounterTerroristTarget}.",
                gameRuleCount,
                terroristTarget.Value,
                counterTerroristTarget.Value);
        }
    }
}
