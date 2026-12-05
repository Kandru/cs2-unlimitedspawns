using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private const string CustomSpawnNamePrefix = "unlimitedspawns_";
        private const string TerroristSpawnDesigner = "info_player_terrorist";
        private const string CtSpawnDesigner = "info_player_counterterrorist";

        private const int MaxSpawnFillAttempts = 64;

        private bool _spawnsFilled;
        private int _spawnFillAttempts;
        private int _filledTargetT;
        private int _filledTargetCt;
        private string _currentMapName = "(unknown map)";
        private readonly List<CustomSpawnEntry> _customSpawns = new();

        private sealed class CustomSpawnEntry
        {
            public required SpawnPoint Entity;
            public required SpawnPoint Parent;
            public CsTeam Team;
            public float ParentX;
            public float ParentY;
            public float ParentZ;
            public float ParentPitch;
            public float ParentYaw;
            public float ParentRoll;
        }

        private readonly record struct AddSpawnsResult(int Created, int Requested, string? FailureReason);

        private void OnMapStart(string mapName)
        {
            _currentMapName = mapName;
            _customSpawns.Clear();
            ResetTeamLimitLogState();
            LogInfo("Map {MapName}: spawn fill scheduled in 3 seconds.", mapName);
            // Map entities need time to exist; hibernation must be off or the timer never fires.
            EnsureSpawns(delaySeconds: 3.0f);
        }

        private void ClearCustomSpawns()
        {
            if (_customSpawns.Count > 0)
            {
                LogDebug("Cleared {CustomSpawnCount} tracked custom spawn entity(ies).", _customSpawns.Count);
            }

            _customSpawns.Clear();
        }

        /// <summary>
        /// Count current T/CT spawn entities and create only the missing ones up to the configured
        /// per-team limits. Used on map start (delayed) and on plugin hot-reload (immediate).
        /// </summary>
        private void EnsureSpawns(float delaySeconds = 0f)
        {
            _spawnsFilled = false;
            _spawnFillAttempts = 0;

            // Timers do not run while the empty server hibernates.
            Server.ExecuteCommand("sv_hibernate_when_empty 0");
            LogDebug(
                "Starting spawn fill (delay={DelaySeconds}s); server hibernation disabled.",
                delaySeconds);

            if (delaySeconds > 0f)
            {
                AddTimer(delaySeconds, TryFillSpawns);
                return;
            }

            Server.NextFrame(TryFillSpawns);
        }

        private void TryFillSpawns()
        {
            if (_spawnsFilled)
            {
                LogDebug("Spawn fill already completed; skipping duplicate attempt.");
                RestoreHibernate();
                return;
            }

            SpawnTargetInfo terroristTarget = TerroristSpawnTargetInfo;
            SpawnTargetInfo counterTerroristTarget = CounterTerroristSpawnTargetInfo;
            int targetT = terroristTarget.Value;
            int targetCt = counterTerroristTarget.Value;
            _filledTargetT = targetT;
            _filledTargetCt = targetCt;

            int mapT = CountMapSpawns(TerroristSpawnDesigner);
            int mapCt = CountMapSpawns(CtSpawnDesigner);

            LogDebug(
                "Map {MapName}: spawn fill attempt {Attempt}: found T={MapT} and CT={MapCt} map spawn(s); " +
                "targets are T={TargetT} ({TargetTReason}) and CT={TargetCt} ({TargetCtReason}).",
                _currentMapName,
                _spawnFillAttempts + 1,
                mapT,
                mapCt,
                targetT,
                terroristTarget.Reason,
                targetCt,
                counterTerroristTarget.Reason);

            // Map spawn entities are not always present on the first frame after map change.
            if (mapT == 0 && mapCt == 0)
            {
                _spawnFillAttempts++;
                if (_spawnFillAttempts < MaxSpawnFillAttempts)
                {
                    LogDebug(
                        "Map {MapName}: no map spawn points found yet (attempt {Attempt}/{MaxAttempts}); retrying next frame.",
                        _currentMapName,
                        _spawnFillAttempts,
                        MaxSpawnFillAttempts);
                    Server.NextFrame(TryFillSpawns);
                    return;
                }

                LogWarning(
                    "Map {MapName}: no map spawn points found after {Attempts} attempts; skipping spawn fill.",
                    _currentMapName,
                    _spawnFillAttempts);
                _spawnsFilled = true;
                RestoreHibernate();
                return;
            }

            // Hot-reload may leave prior custom entities; remove them and rebuild from map parents.
            int removed = RemoveExistingCustomSpawnEntities();
            _customSpawns.Clear();
            if (removed > 0)
            {
                LogDebug(
                    "Map {MapName}: removed {Removed} stale custom spawn entity(ies) before refilling.",
                    _currentMapName,
                    removed);
            }

            // Never remove map spawns. Only add custom spawns while the map is below the limit.
            AddSpawnsResult terroristResult = AddCustomSpawnsIfNeeded(CsTeam.Terrorist, mapT, targetT);
            AddSpawnsResult counterTerroristResult =
                AddCustomSpawnsIfNeeded(CsTeam.CounterTerrorist, mapCt, targetCt);

            _spawnsFilled = true;
            UpdateSpawnQuota();
            RestoreHibernate();

            if (terroristResult.Requested == 0 && counterTerroristResult.Requested == 0)
            {
                LogInfo(
                    "Map {MapName}: no custom spawns added; the map already provides T={MapT} " +
                    "(target {TargetT}: {TargetTReason}) and CT={MapCt} " +
                    "(target {TargetCt}: {TargetCtReason}).",
                    _currentMapName,
                    mapT,
                    targetT,
                    terroristTarget.Reason,
                    mapCt,
                    targetCt,
                    counterTerroristTarget.Reason);
            }
            else
            {
                LogInfo(
                    "Map {MapName}: added {CreatedT} T and {CreatedCt} CT custom spawn(s). " +
                    "Map now provides T={CurrentT}/{TargetT} (target {TargetTReason}) and " +
                    "CT={CurrentCt}/{TargetCt} (target {TargetCtReason}).",
                    _currentMapName,
                    terroristResult.Created,
                    counterTerroristResult.Created,
                    mapT + terroristResult.Created,
                    targetT,
                    terroristTarget.Reason,
                    mapCt + counterTerroristResult.Created,
                    targetCt,
                    counterTerroristTarget.Reason);
            }

            if (terroristResult.Created < terroristResult.Requested)
            {
                LogWarning(
                    "Map {MapName}: T target not fully met; created {Created} of {Requested} needed " +
                    "custom spawn(s) because {FailureReason}.",
                    _currentMapName,
                    terroristResult.Created,
                    terroristResult.Requested,
                    terroristResult.FailureReason ?? "spawn creation stopped unexpectedly");
            }

            if (counterTerroristResult.Created < counterTerroristResult.Requested)
            {
                LogWarning(
                    "Map {MapName}: CT target not fully met; created {Created} of {Requested} needed " +
                    "custom spawn(s) because {FailureReason}.",
                    _currentMapName,
                    counterTerroristResult.Created,
                    counterTerroristResult.Requested,
                    counterTerroristResult.FailureReason ?? "spawn creation stopped unexpectedly");
            }
        }

        private static int RemoveExistingCustomSpawnEntities()
        {
            return RemoveCustomSpawnsByDesigner(TerroristSpawnDesigner) +
                   RemoveCustomSpawnsByDesigner(CtSpawnDesigner);
        }

        private static int RemoveCustomSpawnsByDesigner(string designerName)
        {
            // Materialize first: removing while FindAll iterates can skip entities.
            List<SpawnPoint>? toRemove = null;
            foreach (SpawnPoint spawn in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(designerName))
            {
                if (!spawn.IsValid || !IsCustomSpawnName(spawn))
                {
                    continue;
                }

                toRemove ??= new List<SpawnPoint>();
                toRemove.Add(spawn);
            }

            if (toRemove == null)
            {
                return 0;
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                toRemove[i].Remove();
            }

            return toRemove.Count;
        }

        private void RestoreHibernate()
        {
            Server.ExecuteCommand("sv_hibernate_when_empty 1");
            LogDebug("Enabled server hibernation.");
        }

        private void PruneInvalidCustomSpawns()
        {
            int removed = 0;
            for (int i = _customSpawns.Count - 1; i >= 0; i--)
            {
                CustomSpawnEntry entry = _customSpawns[i];
                if (!entry.Entity.IsValid || !entry.Parent.IsValid)
                {
                    _customSpawns.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0)
            {
                LogDebug("Pruned {Removed} invalid custom spawn entity(ies).", removed);
            }
        }

        private static int CountMapSpawns(string designerName)
        {
            int count = 0;
            foreach (SpawnPoint spawn in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(designerName))
            {
                if (spawn.IsValid && !IsCustomSpawnName(spawn))
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountEnabledMapSpawns(string designerName)
        {
            int count = 0;
            foreach (SpawnPoint spawn in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(designerName))
            {
                if (spawn.IsValid && !IsCustomSpawnName(spawn) && spawn.Enabled)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsCustomSpawnName(SpawnPoint spawn)
        {
            string? name = spawn.Entity?.Name;
            return !string.IsNullOrEmpty(name) && name.StartsWith(CustomSpawnNamePrefix, StringComparison.Ordinal);
        }

        private static string DesignerNameFor(CsTeam team) =>
            team == CsTeam.Terrorist ? TerroristSpawnDesigner : CtSpawnDesigner;

        private static string TeamLabel(CsTeam team) =>
            team == CsTeam.Terrorist ? "T" : "CT";

        private static string SourceLabelFor(SpawnTemplate template, CsTeam team) =>
            string.IsNullOrEmpty(template.SourceName)
                ? $"{(team == CsTeam.Terrorist ? "t" : "ct")}_{template.SourceIndex}"
                : template.SourceName;

        private AddSpawnsResult AddCustomSpawnsIfNeeded(CsTeam team, int currentCount, int targetCount)
        {
            string teamLabel = TeamLabel(team);
            int missing = targetCount - currentCount;
            if (missing <= 0)
            {
                LogDebug(
                    "{Team} spawns: current count {CurrentCount} already meets target {TargetCount}; " +
                    "not adding custom spawns.",
                    teamLabel,
                    currentCount,
                    targetCount);
                return new AddSpawnsResult(0, 0, null);
            }

            List<SpawnTemplate> templates = CollectMapTemplates(DesignerNameFor(team));
            LogDebug(
                "{Team} spawns: need {Missing} more spawn(s) to reach target {TargetCount}; " +
                "found {TemplateCount} unique usable map spawn template(s).",
                teamLabel,
                missing,
                targetCount,
                templates.Count);

            if (templates.Count == 0)
            {
                const string reason = "no usable map spawn templates were found";
                LogDebug("{Team} spawns: cannot add spawns because {FailureReason}.", teamLabel, reason);
                return new AddSpawnsResult(0, missing, reason);
            }

            int created = AddMissingSpawns(templates, team, missing, out string? failureReason);
            return new AddSpawnsResult(created, missing, failureReason);
        }

        /// <summary>
        /// Add only the missing amount of spawn entities, distributed evenly across unique map spawns.
        /// </summary>
        private int AddMissingSpawns(
            List<SpawnTemplate> templates,
            CsTeam team,
            int missing,
            out string? failureReason)
        {
            failureReason = null;
            int created = 0;
            int index = 0;
            while (created < missing)
            {
                SpawnTemplate template = templates[index % templates.Count];
                if (!CreateCustomSpawn(template, team, created))
                {
                    failureReason =
                        $"entity creation failed for spawn {created + 1} of {missing} " +
                        $"using template \"{SourceLabelFor(template, team)}\"";
                    LogDebug(
                        "{Team} spawns: stopped after creating {Created}/{Missing} spawn(s): {FailureReason}.",
                        TeamLabel(team),
                        created,
                        missing,
                        failureReason);
                    break;
                }

                created++;
                index++;
            }

            return created;
        }

        private static List<SpawnTemplate> CollectMapTemplates(string designerName)
        {
            var groups = new Dictionary<string, SpawnTemplate>();

            foreach (SpawnPoint spawn in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(designerName))
            {
                if (!spawn.IsValid || IsCustomSpawnName(spawn))
                {
                    continue;
                }

                Vector? origin = spawn.AbsOrigin;
                QAngle? angle = spawn.AbsRotation;
                if (origin == null || angle == null)
                {
                    continue;
                }

                string key = $"{origin.X:F2}|{origin.Y:F2}|{origin.Z:F2}|{angle.X:F2}|{angle.Y:F2}|{angle.Z:F2}";
                if (!groups.TryAdd(key, new SpawnTemplate
                {
                    Parent = spawn,
                    SourceName = spawn.Entity?.Name ?? string.Empty,
                    SourceIndex = (int)spawn.Index,
                }))
                {
                    continue;
                }
            }

            return groups.Values.ToList();
        }

        private bool CreateCustomSpawn(SpawnTemplate template, CsTeam team, int createdIndex)
        {
            string teamLabel = TeamLabel(team);
            SpawnPoint parent = template.Parent;
            if (!parent.IsValid)
            {
                LogDebug(
                    "{Team} spawns: cannot create custom spawn {SpawnIndex}; parent entity {SourceIndex} is invalid.",
                    teamLabel,
                    createdIndex,
                    template.SourceIndex);
                return false;
            }

            Vector? origin = parent.AbsOrigin;
            QAngle? angle = parent.AbsRotation;
            if (origin == null || angle == null)
            {
                LogDebug(
                    "{Team} spawns: cannot create custom spawn {SpawnIndex}; parent entity {SourceIndex} " +
                    "has no readable origin or rotation.",
                    teamLabel,
                    createdIndex,
                    template.SourceIndex);
                return false;
            }

            SpawnPoint? entity = team == CsTeam.Terrorist
                ? Utilities.CreateEntityByName<CInfoPlayerTerrorist>(TerroristSpawnDesigner)
                : Utilities.CreateEntityByName<CInfoPlayerCounterterrorist>(CtSpawnDesigner);

            if (entity == null)
            {
                LogDebug(
                    "{Team} spawns: entity creation returned null for custom spawn {SpawnIndex} " +
                    "from parent {SourceIndex}.",
                    teamLabel,
                    createdIndex,
                    template.SourceIndex);
                return false;
            }

            string sourceLabel = SourceLabelFor(template, team);
            string spawnName = $"{CustomSpawnNamePrefix}{sourceLabel}_{createdIndex}";

            if (entity.Entity != null)
            {
                entity.Entity.Name = spawnName;
            }

            entity.Teleport(origin, angle, new Vector(0f, 0f, 0f));
            entity.DispatchSpawn();
            entity.Priority = parent.Priority;
            entity.Type = parent.Type;
            entity.AcceptInput("SetDisabled");

            _customSpawns.Add(new CustomSpawnEntry
            {
                Entity = entity,
                Parent = parent,
                Team = team,
                ParentX = origin.X,
                ParentY = origin.Y,
                ParentZ = origin.Z,
                ParentPitch = angle.X,
                ParentYaw = angle.Y,
                ParentRoll = angle.Z,
            });

            LogDebug(
                "{Team} spawns: created {SpawnName} from template {SourceLabel} (parent index {SourceIndex}) " +
                "at ({X:F2}, {Y:F2}, {Z:F2}).",
                teamLabel,
                spawnName,
                sourceLabel,
                template.SourceIndex,
                origin.X,
                origin.Y,
                origin.Z);

            return true;
        }

        /// <summary>
        /// Keep map spawns as-is. Enable customs until teamPlayers+1 spawn slots exist per team.
        /// </summary>
        private void UpdateSpawnQuota()
        {
            if (_customSpawns.Count == 0)
            {
                return;
            }

            PruneInvalidCustomSpawns();
            if (_customSpawns.Count == 0)
            {
                LogDebug("Spawn quota update skipped; all custom spawns were invalid.");
                return;
            }

            int tPlayers = 0;
            int ctPlayers = 0;
            foreach (CCSPlayerController player in Utilities.GetPlayers())
            {
                if (!player.IsValid)
                {
                    continue;
                }

                if (player.Team == CsTeam.Terrorist)
                {
                    tPlayers++;
                }
                else if (player.Team == CsTeam.CounterTerrorist)
                {
                    ctPlayers++;
                }
            }

            LogDebug(
                "Updating spawn quota: T players={TPlayers}, CT players={CtPlayers}, " +
                "tracked custom spawns={CustomSpawnCount}.",
                tPlayers,
                ctPlayers,
                _customSpawns.Count);

            ApplyTeamSpawnQuota(CsTeam.Terrorist, tPlayers + 1);
            ApplyTeamSpawnQuota(CsTeam.CounterTerrorist, ctPlayers + 1);
        }

        private void ApplyTeamSpawnQuota(CsTeam team, int needed)
        {
            int mapEnabled = CountEnabledMapSpawns(DesignerNameFor(team));
            int customToEnable = Math.Max(0, needed - mapEnabled);
            int enabledSoFar = 0;
            int enabledChanges = 0;
            int disabledChanges = 0;

            for (int i = 0; i < _customSpawns.Count; i++)
            {
                CustomSpawnEntry entry = _customSpawns[i];
                if (entry.Team != team || !entry.Entity.IsValid)
                {
                    continue;
                }

                bool eligible = entry.Parent.IsValid && entry.Parent.Enabled;
                bool shouldEnable = eligible && enabledSoFar < customToEnable;
                if (shouldEnable)
                {
                    enabledSoFar++;
                }

                bool currentlyEnabled = entry.Entity.Enabled;
                if (shouldEnable != currentlyEnabled)
                {
                    if (shouldEnable)
                    {
                        enabledChanges++;
                    }
                    else
                    {
                        disabledChanges++;
                    }
                }

                SetSpawnEnabled(entry.Entity, shouldEnable);
            }

            if (enabledChanges > 0 || disabledChanges > 0)
            {
                LogDebug(
                    "{Team} spawn quota: needed={Needed}, enabled map spawns={MapEnabled}, " +
                    "custom spawns enabled={CustomEnabled}; enabled {EnabledChanges} and " +
                    "disabled {DisabledChanges} custom spawn(s) during this update.",
                    TeamLabel(team),
                    needed,
                    mapEnabled,
                    enabledSoFar,
                    enabledChanges,
                    disabledChanges);
            }
        }

        private static void SetSpawnEnabled(SpawnPoint spawn, bool enabled)
        {
            if (spawn.Enabled == enabled)
            {
                return;
            }

            spawn.AcceptInput(enabled ? "SetEnabled" : "SetDisabled");
        }

        /// <summary>
        /// After round end, map scripts may have moved parent spawns. Mirror that onto customs.
        /// </summary>
        private void FollowMovedParentSpawns()
        {
            if (_customSpawns.Count == 0)
            {
                return;
            }

            int moved = 0;
            int pruned = 0;
            for (int i = _customSpawns.Count - 1; i >= 0; i--)
            {
                CustomSpawnEntry entry = _customSpawns[i];
                if (!entry.Entity.IsValid || !entry.Parent.IsValid)
                {
                    _customSpawns.RemoveAt(i);
                    pruned++;
                    continue;
                }

                Vector? parentOrigin = entry.Parent.AbsOrigin;
                QAngle? parentAngle = entry.Parent.AbsRotation;
                if (parentOrigin == null || parentAngle == null)
                {
                    continue;
                }

                if (parentOrigin.X == entry.ParentX &&
                    parentOrigin.Y == entry.ParentY &&
                    parentOrigin.Z == entry.ParentZ &&
                    parentAngle.X == entry.ParentPitch &&
                    parentAngle.Y == entry.ParentYaw &&
                    parentAngle.Z == entry.ParentRoll)
                {
                    continue;
                }

                entry.Entity.Teleport(parentOrigin, parentAngle, new Vector(0f, 0f, 0f));
                entry.ParentX = parentOrigin.X;
                entry.ParentY = parentOrigin.Y;
                entry.ParentZ = parentOrigin.Z;
                entry.ParentPitch = parentAngle.X;
                entry.ParentYaw = parentAngle.Y;
                entry.ParentRoll = parentAngle.Z;
                moved++;
            }

            if (moved > 0 || pruned > 0)
            {
                LogDebug(
                    "Round-end parent sync: moved {Moved} custom spawn(s) and pruned {Pruned} invalid " +
                    "custom spawn entity(ies).",
                    moved,
                    pruned);
            }
        }

        private sealed class SpawnTemplate
        {
            public required SpawnPoint Parent;
            public string SourceName = string.Empty;
            public int SourceIndex;
        }
    }
}
