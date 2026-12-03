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

        private enum GhostVisualMode
        {
            Color,
            Invisible,
            Glow,
        }

        private readonly record struct GlowVisual(
            Color ColorOverride,
            int Team,
            int Type,
            int Range,
            int RangeMin,
            bool Glowing);

        private readonly record struct GhostVisual(
            GhostVisualMode Mode,
            Color OriginalRender,
            Color AppliedRender,
            RenderMode_t OriginalRenderMode,
            RenderMode_t AppliedRenderMode,
            GlowVisual? OriginalGlow,
            GlowVisual? AppliedGlow);

        private readonly record struct Ghost(int Slot, GhostVisual Visual);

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

                GhostVisual visual = BuildGhostVisual(pawn, _ghosts[i].Visual);
                ApplyGhostVisual(pawn, visual);
                _ghosts[i] = new Ghost(slot, visual);
                return;
            }

            GhostVisual newVisual = BuildGhostVisual(pawn, null);
            ApplyGhostVisual(pawn, newVisual);
            _ghosts.Add(new Ghost(slot, newVisual));
        }

        /// <summary>
        /// Reapply the current ghost mode to active ghosts after a config reload.
        /// Players whose render state was changed by another plugin are left alone.
        /// </summary>
        private void RefreshGhostVisuals()
        {
            for (int i = 0; i < _ghosts.Count; i++)
            {
                Ghost ghost = _ghosts[i];
                if (!TryGetAlivePawn(ghost.Slot, out CCSPlayerPawn? pawn) || pawn == null)
                {
                    continue;
                }

                if (!MatchesApplied(pawn.Render, pawn.RenderMode, ghost.Visual))
                {
                    continue;
                }

                RestoreGhostVisual(pawn, ghost.Visual);
                TrackGhost(ghost.Slot, pawn);
            }
        }

        /// <summary>
        /// Restore collision and visibility for all tracked ghosts before the plugin stops.
        /// Without this, a hot reload or unload would leave those players non-solid until respawn.
        /// </summary>
        private void RestoreGhosts()
        {
            foreach (Ghost ghost in _ghosts)
            {
                if (TryGetAlivePawn(ghost.Slot, out CCSPlayerPawn? pawn) && pawn != null)
                {
                    TryRestoreGhost(ghost, pawn);
                }
            }

            _ghosts.Clear();
        }

        private static bool TryRestoreGhost(Ghost ghost, CCSPlayerPawn pawn)
        {
            if (!SetCollisionGroup(pawn, CollisionGroup.COLLISION_GROUP_PLAYER))
            {
                return false;
            }

            RestoreGhostVisual(pawn, ghost.Visual);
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
                        RenderMode_t.kRenderNormal,
                        null,
                        null);
                }
                case GhostVisualMode.Glow:
                {
                    GlowVisual currentGlow = ReadGlow(pawn);
                    GlowVisual originalGlow = currentGlow;

                    // A repeated spawn event for the same pawn must not treat our own glow as the original.
                    if (existing is { } previousGlow
                        && previousGlow.AppliedGlow is { } previousAppliedGlow
                        && MatchesGlow(currentGlow, previousAppliedGlow))
                    {
                        originalGlow = previousGlow.OriginalGlow ?? currentGlow;
                    }

                    // GlowTeam restricts the glow to teammates; type 3 also renders through walls.
                    GlowVisual appliedGlow = new(
                        GetTeamGhostColor(pawn.TeamNum),
                        pawn.TeamNum,
                        GhostGlowType,
                        GhostGlowRange,
                        0,
                        true);

                    return new GhostVisual(
                        GhostVisualMode.Glow,
                        originalRender,
                        originalRender,
                        originalMode,
                        originalMode,
                        originalGlow,
                        appliedGlow);
                }
                default:
                {
                    byte alpha = _ghostAlpha;
                    RenderMode_t appliedMode = alpha < 255 ? RenderMode_t.kRenderTransAlpha : originalMode;

                    return new GhostVisual(
                        GhostVisualMode.Invisible,
                        originalRender,
                        Color.FromArgb(alpha, originalRender),
                        originalMode,
                        appliedMode,
                        null,
                        null);
                }
            }
        }

        private static void ApplyGhostVisual(CCSPlayerPawn pawn, GhostVisual visual)
        {
            SetPlayerRender(pawn, visual.AppliedRender);
            SetPlayerRenderMode(pawn, visual.AppliedRenderMode);

            if (visual.AppliedGlow is { } appliedGlow)
            {
                WriteGlow(pawn, appliedGlow);
            }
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

            if (visual.AppliedGlow is { } appliedGlow && visual.OriginalGlow is { } originalGlow)
            {
                RestoreGlow(pawn, appliedGlow, originalGlow);
            }
        }

        private static bool MatchesApplied(Color render, RenderMode_t mode, GhostVisual visual) =>
            render.ToArgb() == visual.AppliedRender.ToArgb() && mode == visual.AppliedRenderMode;

        private static GlowVisual ReadGlow(CCSPlayerPawn pawn)
        {
            CGlowProperty glow = pawn.Glow;
            return new GlowVisual(
                glow.GlowColorOverride,
                glow.GlowTeam,
                glow.GlowType,
                glow.GlowRange,
                glow.GlowRangeMin,
                glow.Glowing);
        }

        private static void WriteGlow(CCSPlayerPawn pawn, GlowVisual glow)
        {
            if (!pawn.IsValid)
            {
                return;
            }

            CGlowProperty property = pawn.Glow;
            property.GlowColorOverride = glow.ColorOverride;
            property.GlowTeam = glow.Team;
            property.GlowType = glow.Type;
            property.GlowRange = glow.Range;
            property.GlowRangeMin = glow.RangeMin;
            property.Glowing = glow.Glowing;

            Utilities.SetStateChanged(pawn, "CBaseModelEntity", "m_Glow");
        }

        private static void RestoreGlow(CCSPlayerPawn pawn, GlowVisual applied, GlowVisual original)
        {
            if (MatchesGlow(ReadGlow(pawn), applied))
            {
                WriteGlow(pawn, original);
            }
        }

        private static bool MatchesGlow(GlowVisual left, GlowVisual right) =>
            left.Glowing == right.Glowing
            && left.Team == right.Team
            && left.Type == right.Type
            && left.Range == right.Range
            && left.RangeMin == right.RangeMin
            && left.ColorOverride.ToArgb() == right.ColorOverride.ToArgb();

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

        private static bool SetCollisionGroup(CCSPlayerPawn pawn, CollisionGroup group)
        {
            if (!pawn.IsValid || pawn.Collision == null)
            {
                return false;
            }

            if (_collisionRulesChangedOffset < 0)
            {
                _collisionRulesChangedOffset = GameData.GetOffset("CBaseEntity_CollisionRulesChanged");
            }

            byte groupByte = (byte)group;
            pawn.Collision.CollisionGroup = groupByte;
            pawn.Collision.CollisionAttribute.CollisionGroup = groupByte;
            new VirtualFunctionVoid<nint>(pawn.Handle, _collisionRulesChangedOffset).Invoke(pawn.Handle);
            return true;
        }
    }
}
