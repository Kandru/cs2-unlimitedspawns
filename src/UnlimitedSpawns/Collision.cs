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
        private readonly List<Ghost> _ghosts = new();
        private readonly List<LivingPawn> _livingSnapshot = new();
        private float _separationDistanceSquared =
            PluginConfig.DefaultSeparationDistance * PluginConfig.DefaultSeparationDistance;
        private float _separationHeight = PluginConfig.DefaultSeparationHeight;
        private byte _ghostAlpha = ToAlpha(PluginConfig.DefaultPlayerVisibility);
        private static int _collisionRulesChangedOffset = -1;

        private readonly record struct Ghost(int Slot, byte AppliedAlpha);

        private readonly record struct LivingPawn(int Slot, float X, float Y, float Z, CCSPlayerPawn Pawn);

        private static byte ToAlpha(int visibility) =>
            (byte)Math.Round(visibility * 255.0 / 100.0, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Fade a freshly spawned pawn and remember the alpha that was applied.
        /// </summary>
        private void TrackGhost(int slot, CCSPlayerPawn pawn)
        {
            byte appliedAlpha = _ghostAlpha;
            if (appliedAlpha < 255)
            {
                SetPlayerAlpha(pawn, appliedAlpha);
            }

            for (int i = 0; i < _ghosts.Count; i++)
            {
                if (_ghosts[i].Slot == slot)
                {
                    _ghosts[i] = new Ghost(slot, appliedAlpha);
                    return;
                }
            }

            _ghosts.Add(new Ghost(slot, appliedAlpha));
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

            RestorePlayerAlpha(pawn, ghost.AppliedAlpha);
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

        private static void RestorePlayerAlpha(CCSPlayerPawn pawn, byte appliedAlpha)
        {
            // Only undo the fade if the current alpha is still the one we applied.
            if (appliedAlpha == 255 || !pawn.IsValid || pawn.Render.A != appliedAlpha)
            {
                return;
            }

            SetPlayerAlpha(pawn, 255);
        }

        private static void SetPlayerAlpha(CCSPlayerPawn pawn, byte alpha)
        {
            if (!pawn.IsValid)
            {
                return;
            }

            Color render = pawn.Render;
            if (render.A == alpha)
            {
                return;
            }

            pawn.Render = Color.FromArgb(alpha, render);
            Utilities.SetStateChanged(pawn, "CBaseModelEntity", "m_clrRender");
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
