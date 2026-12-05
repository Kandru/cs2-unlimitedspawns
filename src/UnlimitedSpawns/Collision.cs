using System.Drawing;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Utils;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private const int GhostGlowType = 3;
        private const int GhostGlowRange = 5000;
        private const uint GlowPropSpawnflags = 256u;

        private readonly List<Ghost> _ghosts = new();
        private readonly List<LivingPawn> _livingSnapshot = new();
        private float _separationDistanceSquared =
            PluginConfig.DefaultSeparationDistance * PluginConfig.DefaultSeparationDistance;
        private float _separationHeight = PluginConfig.DefaultSeparationHeight;
        private byte _ghostAlpha = ToAlpha(PluginConfig.DefaultPlayerVisibility);
        private GhostVisualMode _ghostMode = GhostVisualMode.Color;
        private int _ghostColorTint = PluginConfig.DefaultPlayerColorTint;
        private Color _terroristGhostColor = PluginConfig.DefaultTerroristGhostColor;
        private Color _counterTerroristGhostColor = PluginConfig.DefaultCounterTerroristGhostColor;
        private static int _collisionRulesChangedOffset = -1;
        private static bool _collisionRulesChangedOffsetResolved;

        private enum GhostVisualMode
        {
            Color,
            Invisible,
            Glow,
        }

        private readonly record struct GhostVisual(
            GhostVisualMode Mode,
            Color OriginalRender,
            Color AppliedRender,
            RenderMode_t OriginalRenderMode,
            RenderMode_t AppliedRenderMode);

        private readonly record struct GlowEntities(CDynamicProp Proxy, CDynamicProp Glow);

        private readonly record struct Ghost(int Slot, GhostVisual Visual, GlowEntities? Glow);

        private readonly record struct LivingPawn(int Slot, float X, float Y, float Z, CCSPlayerPawn Pawn);

        private static byte ToAlpha(int visibility) =>
            (byte)Math.Round(visibility * 255.0 / 100.0, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Apply the configured ghost visual to a freshly spawned pawn and remember the
        /// original render state so it can be restored safely.
        /// </summary>
        private void TrackGhost(int slot, CCSPlayerPawn pawn)
        {
            for (int i = 0; i < _ghosts.Count; i++)
            {
                if (_ghosts[i].Slot != slot)
                {
                    continue;
                }

                LogDebug(
                    "Refreshing ghost for slot {Slot} (team {Team}, mode {GhostMode}); replacing existing glow.",
                    slot,
                    pawn.TeamNum,
                    _ghostMode);
                RemoveGlow(_ghosts[i].Glow);
                GhostVisual visual = BuildGhostVisual(pawn, _ghosts[i].Visual);
                ApplyGhostVisual(pawn, visual);
                _ghosts[i] = new Ghost(slot, visual, CreateGlow(slot, pawn, visual));
                return;
            }

            LogDebug(
                "Tracking ghost for slot {Slot} (team {Team}, mode {GhostMode}).",
                slot,
                pawn.TeamNum,
                _ghostMode);
            GhostVisual newVisual = BuildGhostVisual(pawn, null);
            ApplyGhostVisual(pawn, newVisual);
            _ghosts.Add(new Ghost(slot, newVisual, CreateGlow(slot, pawn, newVisual)));
        }

        /// <summary>
        /// Reapply the current ghost mode to active ghosts after a config reload.
        /// Players whose render state was changed by another plugin are left alone.
        /// </summary>
        private void RefreshGhostVisuals()
        {
            int total = _ghosts.Count;
            int refreshed = 0;
            for (int i = 0; i < _ghosts.Count; i++)
            {
                Ghost ghost = _ghosts[i];
                if (!TryGetAlivePawn(ghost.Slot, out CCSPlayerPawn? pawn) || pawn == null)
                {
                    LogDebug(
                        "Skipping ghost visual refresh for slot {Slot}; pawn is no longer alive.",
                        ghost.Slot);
                    continue;
                }

                if (!MatchesApplied(pawn.Render, pawn.RenderMode, ghost.Visual))
                {
                    LogDebug(
                        "Skipping ghost visual refresh for slot {Slot}; render state was changed by another plugin.",
                        ghost.Slot);
                    continue;
                }

                RestoreGhostVisual(pawn, ghost.Visual);
                TrackGhost(ghost.Slot, pawn);
                refreshed++;
            }

            if (total > 0)
            {
                LogDebug(
                    "Refreshed ghost visuals for {Refreshed}/{Total} tracked ghost(s) after configuration reload.",
                    refreshed,
                    total);
            }
        }

        /// <summary>
        /// Restore collision and visibility for all tracked ghosts before the plugin stops.
        /// Without this, a hot reload or unload would leave those players non-solid until respawn.
        /// </summary>
        private void RestoreGhosts()
        {
            int total = _ghosts.Count;
            int restored = 0;
            foreach (Ghost ghost in _ghosts)
            {
                if (TryGetAlivePawn(ghost.Slot, out CCSPlayerPawn? pawn) && pawn != null)
                {
                    if (TryRestoreGhost(ghost, pawn))
                    {
                        restored++;
                    }
                }

                RemoveGlow(ghost.Glow);
            }

            if (total > 0)
            {
                LogDebug(
                    "Restored collision for {Restored}/{Total} tracked ghost(s) before unload.",
                    restored,
                    total);
            }

            _ghosts.Clear();
        }

        private void ClearGhosts()
        {
            if (_ghosts.Count > 0)
            {
                LogDebug("Cleared {GhostCount} tracked ghost(s).", _ghosts.Count);
            }

            foreach (Ghost ghost in _ghosts)
            {
                RemoveGlow(ghost.Glow);
            }

            _ghosts.Clear();
        }

        private bool TryRestoreGhost(Ghost ghost, CCSPlayerPawn pawn)
        {
            if (!SetCollisionGroup(pawn, CollisionGroup.COLLISION_GROUP_PLAYER))
            {
                return false;
            }

            RestoreGhostVisual(pawn, ghost.Visual);
            RemoveGlow(ghost.Glow);
            return true;
        }

        private void OnTick()
        {
            if (_ghosts.Count == 0)
            {
                return;
            }

            ProcessGhosts();
        }

        /// <summary>
        /// Snapshot living pawn origins once, then restore collision for every ghost
        /// that is clear of every other living pawn.
        /// </summary>
        private void ProcessGhosts()
        {
            FillLivingSnapshot();
            float separationSquared = _separationDistanceSquared;
            float separationHeight = _separationHeight;

            for (int g = _ghosts.Count - 1; g >= 0; g--)
            {
                Ghost ghost = _ghosts[g];
                int subject = IndexOfSlot(ghost.Slot);

                if (subject < 0)
                {
                    // Dead or disconnected players are re-ghosted when they respawn.
                    if (GetAlivePlayer(ghost.Slot) == null)
                    {
                        LogDebug(
                            "Stopped tracking ghost for slot {Slot}; player is dead or disconnected.",
                            ghost.Slot);
                        RemoveGlow(ghost.Glow);
                        _ghosts.RemoveAt(g);
                    }

                    // Alive, but the pawn transform is temporarily unavailable. Keep the ghost
                    // and retry next tick instead of leaving the player permanently non-solid.
                    continue;
                }

                if (IsOverlapping(subject, separationSquared, separationHeight))
                {
                    continue;
                }

                CCSPlayerPawn pawn = _livingSnapshot[subject].Pawn;
                if (!TryRestoreGhost(ghost, pawn))
                {
                    // Collision data is not readable yet; retry next tick.
                    continue;
                }

                LogDebug(
                    "Restored collision for slot {Slot} after separation from other players was reached.",
                    ghost.Slot);
                _ghosts.RemoveAt(g);
            }
        }

        private void FillLivingSnapshot()
        {
            _livingSnapshot.Clear();

            foreach (CCSPlayerController player in Utilities.GetPlayers())
            {
                if (!player.IsValid || !player.PawnIsAlive)
                {
                    continue;
                }

                CCSPlayerPawn? pawn = player.PlayerPawn.Value;
                if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
                {
                    continue;
                }

                Vector? origin = pawn.AbsOrigin;
                if (origin == null)
                {
                    continue;
                }

                _livingSnapshot.Add(new LivingPawn(player.Slot, origin.X, origin.Y, origin.Z, pawn));
            }
        }

        private int IndexOfSlot(int slot)
        {
            for (int i = 0; i < _livingSnapshot.Count; i++)
            {
                if (_livingSnapshot[i].Slot == slot)
                {
                    return i;
                }
            }

            return -1;
        }

        private bool IsOverlapping(int subject, float separationSquared, float separationHeight)
        {
            LivingPawn source = _livingSnapshot[subject];

            for (int i = 0; i < _livingSnapshot.Count; i++)
            {
                if (i == subject)
                {
                    continue;
                }

                LivingPawn other = _livingSnapshot[i];

                // Players on a different floor are not at risk of being stuck in each other.
                if (MathF.Abs(source.Z - other.Z) >= separationHeight)
                {
                    continue;
                }

                float dx = source.X - other.X;
                float dy = source.Y - other.Y;
                if ((dx * dx) + (dy * dy) < separationSquared)
                {
                    return true;
                }
            }

            return false;
        }

        private static CCSPlayerController? GetAlivePlayer(int slot)
        {
            CCSPlayerController? player = Utilities.GetPlayerFromSlot(slot);
            return player != null && player.IsValid && player.PawnIsAlive ? player : null;
        }

        private static bool TryGetAlivePawn(int slot, out CCSPlayerPawn? pawn)
        {
            pawn = null;
            CCSPlayerController? player = GetAlivePlayer(slot);
            if (player == null)
            {
                return false;
            }

            CCSPlayerPawn? value = player.PlayerPawn.Value;
            if (value == null || !value.IsValid || value.LifeState != (byte)LifeState_t.LIFE_ALIVE || value.Collision == null)
            {
                return false;
            }

            pawn = value;
            return true;
        }

        private GhostVisual BuildGhostVisual(CCSPlayerPawn pawn, GhostVisual? existing)
        {
            Color currentRender = pawn.Render;
            RenderMode_t currentMode = pawn.RenderMode;

            Color originalRender = currentRender;
            RenderMode_t originalMode = currentMode;

            // A repeated spawn event for the same pawn must not treat our own tint as the original.
            if (existing is { } previous && MatchesApplied(currentRender, currentMode, previous))
            {
                originalRender = previous.OriginalRender;
                originalMode = previous.OriginalRenderMode;
            }

            switch (_ghostMode)
            {
                case GhostVisualMode.Color:
                {
                    Color tinted = TintColor(originalRender, GetTeamGhostColor(pawn.TeamNum), _ghostColorTint);

                    return new GhostVisual(
                        GhostVisualMode.Color,
                        originalRender,
                        Color.FromArgb(255, tinted),
                        originalMode,
                        RenderMode_t.kRenderNormal);
                }
                case GhostVisualMode.Glow:
                    return new GhostVisual(
                        GhostVisualMode.Glow,
                        originalRender,
                        originalRender,
                        originalMode,
                        originalMode);
                default:
                {
                    byte alpha = _ghostAlpha;
                    RenderMode_t appliedMode = alpha < 255 ? RenderMode_t.kRenderTransAlpha : originalMode;

                    return new GhostVisual(
                        GhostVisualMode.Invisible,
                        originalRender,
                        Color.FromArgb(alpha, originalRender),
                        originalMode,
                        appliedMode);
                }
            }
        }

        private static void ApplyGhostVisual(CCSPlayerPawn pawn, GhostVisual visual)
        {
            SetPlayerRender(pawn, visual.AppliedRender);
            SetPlayerRenderMode(pawn, visual.AppliedRenderMode);
        }

        private static void RestoreGhostVisual(CCSPlayerPawn pawn, GhostVisual visual)
        {
            if (!pawn.IsValid)
            {
                return;
            }

            Color currentRender = pawn.Render;
            RenderMode_t currentMode = pawn.RenderMode;

            switch (visual.Mode)
            {
                case GhostVisualMode.Color:
                    // Only undo the tint if the current color is still the one we applied.
                    if (currentRender.ToArgb() == visual.AppliedRender.ToArgb())
                    {
                        SetPlayerRender(pawn, visual.OriginalRender);
                    }
                    break;
                case GhostVisualMode.Invisible:
                    if (currentRender.A == visual.AppliedRender.A)
                    {
                        // Keep RGB changes made by other plugins and only undo our alpha.
                        SetPlayerRender(pawn, Color.FromArgb(visual.OriginalRender.A, currentRender));
                    }
                    break;
            }

            if (currentMode == visual.AppliedRenderMode)
            {
                SetPlayerRenderMode(pawn, visual.OriginalRenderMode);
            }
        }

        private static bool MatchesApplied(Color render, RenderMode_t mode, GhostVisual visual) =>
            render.ToArgb() == visual.AppliedRender.ToArgb() && mode == visual.AppliedRenderMode;

        private GlowEntities? CreateGlow(int slot, CCSPlayerPawn pawn, GhostVisual visual)
        {
            if (visual.Mode != GhostVisualMode.Glow)
            {
                return null;
            }

            if (!pawn.IsValid
                || pawn.CBodyComponent?.SceneNode is null
                || pawn.CBodyComponent.SceneNode.Handle == IntPtr.Zero)
            {
                LogDebug(
                    "Not creating glow for slot {Slot}; pawn or scene node is unavailable.",
                    slot);
                return null;
            }

            string modelName = pawn.CBodyComponent.SceneNode.GetSkeletonInstance().ModelState.ModelName;
            if (string.IsNullOrEmpty(modelName))
            {
                LogDebug("Not creating glow for slot {Slot}; player model name is empty.", slot);
                return null;
            }

            // The proxy follows the animated player model; the glow overlay follows the proxy.
            CDynamicProp? proxy = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
            CDynamicProp? glow = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
            if (proxy == null || glow == null)
            {
                LogWarning("Failed to create glow overlay entities for slot {Slot}.", slot);
                RemoveGlowEntities(proxy, glow);
                return null;
            }

            ClearStagingList(proxy);
            proxy.Spawnflags = GlowPropSpawnflags;
            proxy.RenderMode = RenderMode_t.kRenderNone;
            proxy.SetModel(modelName);
            proxy.DispatchSpawn();
            MakeOverlayNonSolid(proxy);
            proxy.AcceptInput("FollowEntity", pawn, pawn, "!activator");

            ClearStagingList(glow);
            glow.Spawnflags = GlowPropSpawnflags;
            glow.SetModel(modelName);
            glow.DispatchSpawn();
            MakeOverlayNonSolid(glow);
            glow.AcceptInput("FollowEntity", proxy, proxy, "!activator");
            ApplyGlow(glow, GetTeamGhostColor(pawn.TeamNum), pawn.TeamNum);

            LogDebug(
                "Created glow overlay for slot {Slot} (team {Team}) using model {ModelName}.",
                slot,
                pawn.TeamNum,
                modelName);
            return new GlowEntities(proxy, glow);
        }

        private static void ApplyGlow(CBaseModelEntity entity, Color color, int team)
        {
            entity.Render = Color.FromArgb(255, 255, 255, 255);
            Utilities.SetStateChanged(entity, "CBaseModelEntity", "m_clrRender");
            entity.RenderMode = RenderMode_t.kRenderNormal;
            entity.Glow.GlowColorOverride = color;
            entity.Glow.GlowRange = GhostGlowRange;
            entity.Glow.GlowTeam = team;
            entity.Glow.GlowType = GhostGlowType;
            entity.Glow.Glowing = true;
            entity.Glow.GlowRangeMin = 0;
        }

        /// <summary>
        /// Clear EF_IN_STAGING_LIST before SetupModel so the engine does not assert.
        /// </summary>
        private static void ClearStagingList(CBaseEntity entity)
        {
            if (entity.CBodyComponent?.SceneNode?.Owner?.Entity is { } identity)
            {
                identity.Flags &= ~(1u << 2);
            }
        }

        private void MakeOverlayNonSolid(CBaseEntity entity)
        {
            if (!entity.IsValid)
            {
                return;
            }

            if (entity is CBaseModelEntity { Collision: not null } model)
            {
                model.Collision.SolidType = SolidType_t.SOLID_NONE;
                model.Collision.SolidFlags = 0;
            }

            SetCollisionGroup(entity, CollisionGroup.COLLISION_GROUP_NEVER);
            entity.AcceptInput("DisableCollision");
            entity.AcceptInput("DisableMotion");
            entity.MoveType = MoveType_t.MOVETYPE_NONE;
            entity.ActualMoveType = MoveType_t.MOVETYPE_NONE;
        }

        private static void RemoveGlow(GlowEntities? glow)
        {
            if (glow is { } entities)
            {
                RemoveGlowEntities(entities.Proxy, entities.Glow);
            }
        }

        private static void RemoveGlowEntities(CDynamicProp? proxy, CDynamicProp? glow)
        {
            if (glow is { IsValid: true })
            {
                glow.Remove();
            }

            if (proxy is { IsValid: true })
            {
                proxy.Remove();
            }
        }

        private Color GetTeamGhostColor(byte teamNum) =>
            teamNum == (byte)CsTeam.Terrorist ? _terroristGhostColor : _counterTerroristGhostColor;

        private static Color TintColor(Color source, Color tint, int strength)
        {
            float amount = Math.Clamp(strength, 0, 100) / 100f;

            return Color.FromArgb(
                source.A,
                Blend(source.R, tint.R, amount),
                Blend(source.G, tint.G, amount),
                Blend(source.B, tint.B, amount));
        }

        private static byte Blend(byte source, byte tint, float amount) =>
            (byte)MathF.Round(source + ((tint - source) * amount), MidpointRounding.AwayFromZero);

        private static void SetPlayerRender(CCSPlayerPawn pawn, Color render)
        {
            if (!pawn.IsValid || pawn.Render.ToArgb() == render.ToArgb())
            {
                return;
            }

            pawn.Render = render;
            Utilities.SetStateChanged(pawn, "CBaseModelEntity", "m_clrRender");
        }

        private static void SetPlayerRenderMode(CCSPlayerPawn pawn, RenderMode_t mode)
        {
            if (!pawn.IsValid || pawn.RenderMode == mode)
            {
                return;
            }

            pawn.RenderMode = mode;
            Utilities.SetStateChanged(pawn, "CBaseModelEntity", "m_nRenderMode");
        }

        private bool SetCollisionGroup(CBaseEntity entity, CollisionGroup group)
        {
            if (!entity.IsValid)
            {
                LogDebug(
                    "Cannot set collision group {CollisionGroup}; entity is invalid.",
                    group);
                return false;
            }

            if (entity.Collision == null)
            {
                LogDebug(
                    "Cannot set collision group {CollisionGroup}; entity has no collision data.",
                    group);
                return false;
            }

            if (!_collisionRulesChangedOffsetResolved)
            {
                _collisionRulesChangedOffsetResolved = true;
                try
                {
                    _collisionRulesChangedOffset = GetGamedataOffset(CollisionRulesChangedKey);
                }
                catch (Exception ex)
                {
                    _collisionRulesChangedOffset = -1;
                    LogError(
                        ex,
                        "Failed to resolve the CBaseEntity_CollisionRulesChanged gamedata offset.");
                }

                if (_collisionRulesChangedOffset < 0)
                {
                    LogWarning(
                        "CBaseEntity_CollisionRulesChanged gamedata offset is unavailable; " +
                        "collision changes will not be applied. The plugin will install " +
                        "gamedata/CBaseEntity_CollisionRulesChanged.json on load; make sure " +
                        "the CounterStrikeSharp gamedata folder is writable.");
                }
                else
                {
                    LogDebug(
                        "Resolved CBaseEntity_CollisionRulesChanged offset {Offset}.",
                        _collisionRulesChangedOffset);
                }
            }

            if (_collisionRulesChangedOffset < 0)
            {
                return false;
            }

            byte groupByte = (byte)group;
            entity.Collision.CollisionGroup = groupByte;
            entity.Collision.CollisionAttribute.CollisionGroup = groupByte;
            new VirtualFunctionVoid<nint>(entity.Handle, _collisionRulesChangedOffset).Invoke(entity.Handle);
            return true;
        }
    }
}
