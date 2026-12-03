using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Entities.Constants;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns : BasePlugin
    {
        public override string ModuleName => "UnlimitedSpawns";
        public override string ModuleAuthor => "Kalle <kalle@kandru.de>";
        public override string ModuleDescription => "Add spawns up to per-team limits, enforce team sizes, tint, fade, or glow players and disable collision until they are clear";

        public override void Load(bool hotReload)
        {
            RegisterListener<Listeners.OnMapStart>(OnMapStart);
            RegisterListener<Listeners.OnTick>(OnTick);
            RegisterListener<Listeners.OnMapEnd>(OnMapEnd);

            if (!hotReload)
            {
                return;
            }

            ApplyMaxTeamPlayers();
            EnsureSpawns();
        }

        public override void Unload(bool hotReload)
        {
            RemoveListener<Listeners.OnMapStart>(OnMapStart);
            RemoveListener<Listeners.OnTick>(OnTick);
            RemoveListener<Listeners.OnMapEnd>(OnMapEnd);
            RestoreGhosts();
            ClearCustomSpawns();
            RestoreHibernate();
        }

        [GameEventHandler]
        public HookResult OnRoundEnd(EventRoundEnd @event, GameEventInfo info)
        {
            Server.NextFrame(FollowMovedParentSpawns);
            return HookResult.Continue;
        }

        [GameEventHandler]
        public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
        {
            ApplyMaxTeamPlayers();
            UpdateSpawnQuota();
            return HookResult.Continue;
        }

        [GameEventHandler(HookMode.Post)]
        public HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo info)
        {
            CCSPlayerController? player = @event.Userid;
            if (player == null || !player.IsValid)
            {
                return HookResult.Continue;
            }

            int slot = player.Slot;
            Server.NextFrame(() =>
            {
                if (!TryGetAlivePawn(slot, out CCSPlayerPawn? pawn) || pawn == null)
                {
                    return;
                }

                if (!SetCollisionGroup(pawn, CollisionGroup.COLLISION_GROUP_DISSOLVING))
                {
                    return;
                }

                TrackGhost(slot, pawn);
            });

            return HookResult.Continue;
        }

        [GameEventHandler(HookMode.Post)]
        public HookResult OnPlayerTeam(EventPlayerTeam @event, GameEventInfo info)
        {
            Server.NextFrame(UpdateSpawnQuota);
            return HookResult.Continue;
        }

        [GameEventHandler(HookMode.Post)]
        public HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo info)
        {
            Server.NextFrame(UpdateSpawnQuota);
            return HookResult.Continue;
        }

        private void OnMapEnd()
        {
            _spawnsFilled = false;
            _spawnFillAttempts = 0;
            _ghosts.Clear();
            ClearCustomSpawns();
            RestoreHibernate();
        }
    }
}
