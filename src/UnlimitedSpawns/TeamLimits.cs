using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private const string GameRulesDesignerName = "cs_gamerules";

        private int TerroristSpawnTarget => ResolveSpawnTarget(Config.TerroristMaxSpawns);

        private int CounterTerroristSpawnTarget => ResolveSpawnTarget(Config.CounterTerroristMaxSpawns);

        /// <summary>
        /// Resolve a configured spawn limit. Negative values mean unlimited and fall back to
        /// half of the server's player slots, rounded up so uneven slot counts are split evenly.
        /// </summary>
        private static int ResolveSpawnTarget(int configured) =>
            configured < 0 ? (Server.MaxPlayers + 1) / 2 : configured;

        /// <summary>
        /// Apply the resolved spawn limits to the game rules team size limits.
        /// The game rules entity is recreated on every map, so it is looked up each round.
        /// </summary>
        private void ApplyMaxTeamPlayers()
        {
            if (!Config.OverrideMaxTeamPlayers)
            {
                return;
            }

            int terroristTarget = TerroristSpawnTarget;
            int counterTerroristTarget = CounterTerroristSpawnTarget;

            foreach (CCSGameRulesProxy proxy in
                     Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>(GameRulesDesignerName))
            {
                if (proxy.GameRules is not { } rules)
                {
                    continue;
                }

                rules.NumSpawnableTerrorist = terroristTarget;
                rules.MaxNumTerrorists = terroristTarget;
                rules.NumSpawnableCT = counterTerroristTarget;
                rules.MaxNumCTs = counterTerroristTarget;
            }
        }
    }
}
