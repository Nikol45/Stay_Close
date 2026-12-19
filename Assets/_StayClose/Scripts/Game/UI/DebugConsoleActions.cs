#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Linq;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.World;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace StayClose.Game.UI
{
    internal interface IDebugStoryTravel
    {
        string RunDebugStoryPhase(string phase, WeekProgression weeks, GameClock clock, out bool started);
        void PrepareDebugBridge();
    }

    internal sealed class DebugConsoleActions
    {
        internal sealed class Result
        {
            public string Message { get; }
            public bool CloseConsole { get; }
            public bool CubWasTeleported { get; }

            private Result(string message, bool closeConsole, bool cubWasTeleported = false)
            {
                Message = message;
                CloseConsole = closeConsole;
                CubWasTeleported = cubWasTeleported;
            }

            public static Result Success(string message, bool cubWasTeleported = false) => new Result(message, true, cubWasTeleported);
            public static Result KeepOpen(string message) => new Result(message, false);
        }

        private static readonly Result Done = Result.Success("Hotovo.");
        private static readonly Result Missing = Result.KeepOpen("Systém alebo cieľ nie je v tejto scéne dostupný.");
        private static readonly Result Invalid = Result.KeepOpen("Skontroluj argumenty.");
        private SaveData checkpoint;
        private (Vector3 Position, Quaternion Rotation)? previousPosition;
        private bool? creativeBeforeFly;

        internal Result Execute(string command, string arguments, GameConfig config, DebugConsole console)
        {
            PlayerController fox = Find<PlayerController>();
            uint foxTeleports = fox != null ? fox.TeleportVersion : 0;
            Result result = Run(command, arguments, config, console);
            if (fox != null && fox.TeleportVersion != foxTeleports && command != "checkpoint" && !result.CubWasTeleported)
                BringCub(fox);
            return result;
        }

        private Result Run(string command, string arguments, GameConfig config, DebugConsole console)
        {
            string[] args = arguments.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string usage = DebugConsoleCommands.Usage(new[] { command, args.ElementAtOrDefault(0) ?? "" }, command);
            if (args.Length != 0 && DebugConsoleCommands.ResolveSubcommand(command, args[0]) is string action)
            {
                if (command == "story" && action is "steal" or "storm")
                    return args.Length == 1 ? Story(action) : Result.KeepOpen(usage);
                if (command == "story" && action == "ending" && args.Length == 1)
                    return Bridge("ending");
                command = action;
                args = args.Skip(1).ToArray();
            }
            int maxArgs = command switch
            {
                "give" or "take" or "freshness" or "set" => 3,
                "drop" or "spawn" or "freeze" or "cub" or "storage" or "show" => 2,
                _ => 1
            };
            if (args.Length == 0 || args.Length > maxArgs) return Result.KeepOpen(usage);

            PlayerController fox = Find<PlayerController>();
            CubStats cub = Find<CubStats>();
            GameClock clock = Find<GameClock>();
            DenController den = Find<DenController>();
            HunterController hunter = HunterController.Find(console);
            string first = args[0];
            string second = args.ElementAtOrDefault(1);
            Result result = command switch
            {
                "give" or "take" or "drop" or "freshness" or "clear-items" => Items(command, args, config, fox, den),
                "spawn" => Spawn(args, config, fox),
                "tp" => Teleport(first, fox, den, hunter),
                "week" or "time" or "advance" or "clock" => ChangeTime(command, first, clock, fox, cub),
                "set" or "refill" or "freeze" or "fail" => Needs(command, args, fox, cub),
                "cub" => Cub(first, second),
                "hunter" when hunter != null && first is "pause" or "resume" => Set(() => hunter.DebugSetPaused(first == "pause")),
                "alarm" when hunter != null && first == "coop" => Set(hunter.DebugAlarm),
                "trap" when first is "arm" or "reset" => NearestTrap(fox)?.DebugReset() == true ? Done : Missing,
                "storage" or "upgrade" => Upgrade(command, first, second, den, fox),
                "bridge" when first != "ending" => Bridge(first),
                "ending" when first == "play" => Bridge("ending"),
                "cooldowns" when first == "reset" => ResetCooldowns(fox),
                "checkpoint" => Checkpoint(first),
                "fly" when fox != null && first is "on" or "off" => Fly(fox, first == "on"),
                "status" => Result.KeepOpen(Status(first, fox, cub, clock, den, hunter)),
                "inspect" when first == "target" => Result.KeepOpen(Inspect()),
                "show" when second == null || second is "on" or "off" => Show(first, second != "off", fox),
                _ => Invalid
            };
            return result == Invalid ? Result.KeepOpen(usage) : result;
        }

        private static T Find<T>() where T : MonoBehaviour => Object.FindFirstObjectByType<T>();

        private static Result Set(Action action)
        {
            action();
            return Done;
        }

        private static Result Items(string command, string[] args, GameConfig config, PlayerController fox, DenController den)
        {
            var inventory = fox != null ? fox.GetComponent<PlayerInventory>() : null;
            string destination = command == "clear-items" ? args[0] : args.ElementAtOrDefault(2) ?? "inventory";
            if (destination is not ("inventory" or "storage") || args.Length > (command == "clear-items" ? 1 : command == "drop" ? 2 : 3))
                return Invalid;
            var container = destination == "storage" ? den?.GetStorage() : inventory?.GetContainer();
            if (command != "drop" && container == null) return Missing;
            if (command == "clear-items") return Set(container.Clear);

            ItemData item = config?.RegisteredItems.FirstOrDefault(entry => entry != null &&
                string.Equals(entry.Id.Replace("-", ""), args[0].Replace("-", ""), StringComparison.OrdinalIgnoreCase));
            if (item == null) return Result.KeepOpen("Predmet sa nenašiel.");

            Find<FoodDecay>()?.UpdateFreshness();
            var pieces = container?.GetItems().Where(piece => piece.GetDefinition() == item).ToArray();
            if (command == "freshness")
            {
                if (!item.IsEdible || args.Length < 2 || !Number(args[1].TrimEnd('%'), out float percent) || percent < 0 || percent > 100)
                    return Invalid;
                foreach (var piece in pieces)
                    piece.SetFreshness(percent / 100f);
                if (percent == 0) container.TryRemoveRange(pieces);
                return Result.Success($"Upravených kusov: {pieces.Length}.");
            }

            if (!Quantity(args.ElementAtOrDefault(1), command == "give" ? 11 : 1, 200, out int count)) return Invalid;
            if (command == "give")
                return container.TryAddRange(Enumerable.Range(0, count).Select(_ => new ItemInstance(item)).ToArray())
                    ? Done : Result.KeepOpen("Celá dávka sa nezmestí.");
            if (command == "take")
                return pieces.Length >= count && container.TryRemoveRange(pieces.Take(count).ToArray())
                    ? Done : Result.KeepOpen("V kontajneri nie je dosť kusov.");

            var world = Find<WorldController>();
            if (world == null || fox == null) return Missing;
            return world.DebugDrop(item, count, fox.transform) ? Done : Result.KeepOpen("Predmet sa nepodarilo položiť.");
        }

        private static Result Spawn(string[] args, GameConfig config, PlayerController fox)
        {
            if (args.Length > 2 || !Quantity(args.ElementAtOrDefault(1), 1, 20, out int count)) return Invalid;
            if (fox == null || config == null) return Missing;
            var prefab = config.DebugPreyPrefabs.FirstOrDefault(asset => asset != null &&
                string.Equals(asset.name, args[0], StringComparison.OrdinalIgnoreCase));
            if (prefab == null || !prefab.TryGetComponent(out PreyController prey)) return Result.KeepOpen("Druh koristi sa nenašiel.");

            Vector3 forward = Vector3.ProjectOnPlane(fox.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 center = fox.transform.position + 10f * forward;
            var positions = new Vector3[count];
            var agent = prey.GetComponent<NavMeshAgent>();
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            for (int i = 0; i < count; i++)
            {
                Vector3 target = center + right * ((i % 5 - (Mathf.Min(count, 5) - 1) * 0.5f) * 1.5f)
                    + forward * (i / 5 * 1.5f);
                if (Physics.Raycast(target + Vector3.up * 8f, Vector3.down, out RaycastHit ground, 30f, ~0, QueryTriggerInteraction.Ignore))
                    target = ground.point;
                if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 2f, filter)
                    || positions.Take(i).Any(position => (position - hit.position).sqrMagnitude < 0.36f))
                    return Result.KeepOpen("Pred líškou nie je dosť voľných bodov na NavMeshi.");
                positions[i] = hit.position;
            }

            Quaternion rotation = prey.DebugFacing(forward);
            var spawner = Find<PreySpawner>();
            foreach (Vector3 position in positions)
            {
                if (spawner != null && spawner.isActiveAndEnabled) spawner.DebugSpawn(prey, position, rotation);
                else Object.Instantiate(prey, position, rotation);
            }
            return Result.Success($"Pridaná korisť: {args[0]} × {count}.");
        }

        private Result Teleport(string target, PlayerController fox, DenController den, HunterController hunter)
        {
            if (fox == null || fox.IsMovementLocked || fox.IsGuidedMovement) return Missing;
            var current = (fox.transform.position, fox.transform.rotation);
            if (target == "back" && previousPosition.HasValue)
            {
                fox.Teleport(previousPosition.Value.Position, previousPosition.Value.Rotation);
                previousPosition = current;
                return Done;
            }

            Transform anchor = target switch
            {
                "home" => den?.CheckpointWakePose,
                "hunter" => hunter?.DebugActor,
                "log" => Find<BridgeSequence>()?.TrailEntry,
                "pond" => NearestPond(fox),
                "coop" => Find<CoopClosure>()?.transform,
                "cub" => Find<CubController>()?.transform,
                _ => null
            };
            if (anchor == null) return Missing;
            Vector3 targetPosition = anchor.position;
            if (target == "pond" && anchor.GetComponent<WaterSource>().TryFindShore(fox.transform.position, out Vector3 shore, out _))
                targetPosition = new Vector3(shore.x, anchor.position.y, shore.z);
            if (target is "hunter" or "cub")
                targetPosition -= Vector3.ProjectOnPlane(anchor.forward, Vector3.up).normalized * 3f;
            if (!SpawnPoint.TryFindNavMeshPosition(targetPosition, out Vector3 position)) return Result.KeepOpen("Pri cieli chýba bezpečný bod.");
            if (target == "coop") position += Vector3.up;
            fox.Teleport(position, Quaternion.Euler(0, anchor.eulerAngles.y, 0));
            previousPosition = current;
            return Done;
        }

        private static Result ChangeTime(string command, string value, GameClock clock, PlayerController fox, CubStats cub)
        {
            if (clock == null) return Missing;
            switch (command)
            {
                case "week":
                    if (!int.TryParse(value, out int week) || Find<WeekProgression>()?.DebugSetWeek(week) != true) return Invalid;
                    clock.SetTimeOfDay(6);
                    if (Find<CubController>() is CubController companion)
                    {
                        companion.DebugStage = null;
                        companion.RefreshGrowth();
                    }
                    return Done;
                case "time":
                    if (!TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out TimeSpan time)) return Invalid;
                    return Set(() => clock.SetTimeOfDay((float)time.TotalHours));
                case "clock":
                    return value is "freeze" or "resume" ? Set(() => clock.SetRunning(value == "resume")) : Invalid;
                default:
                    float unit = value.EndsWith("h") ? 3600 : value.EndsWith("m") ? 60 : 0;
                    if (unit == 0 || !Number(value.Substring(0, value.Length - 1), out float amount) || amount <= 0 || amount * unit > 86400)
                        return Invalid;
                    float seconds = amount * unit;
                    clock.DebugAdvance(seconds);
                    fox?.GetComponent<PlayerStats>()?.Tick(seconds);
                    cub?.Tick(seconds);
                    Find<FoodDecay>()?.UpdateFreshness();
                    return Done;
            }
        }

        private static Result Needs(string command, string[] args, PlayerController fox, CubStats cub)
        {
            var mother = fox?.GetComponent<PlayerStats>();
            if (command == "refill" && args.Length == 1)
            {
                if (args[0] is "fox" or "all") mother?.DebugSetNeeds(null, 0);
                if (args[0] is "cub" or "all") cub?.DebugSetNeeds(null, 0);
                return args[0] is "fox" or "cub" or "all" ? Done : Invalid;
            }
            if (args[0] is not ("fox" or "cub")) return Invalid;
            bool isFox = args[0] == "fox";
            if (isFox ? mother == null : cub == null) return Missing;
            if (command == "fail" && args.Length == 1)
                return isFox ? Set(() => mother.TakeDamage(mother.GetHealth())) : Set(() => cub.TakeDamage(cub.GetHealth()));
            if (command == "freeze" && args.Length == 2 && args[1] is "on" or "off")
                return isFox ? Set(() => mother.DebugNeedsFrozen = args[1] == "on") : Set(() => cub.DebugNeedsFrozen = args[1] == "on");
            if (command != "set" || args.Length != 3 || !Number(args[2], out float value)) return Invalid;
            if (args[1] is not ("health" or "hunger" or "thirst") && (!isFox || args[1] is not ("rest" or "stamina"))) return Invalid;
            return isFox ? Set(() => mother.DebugSetNeeds(args[1], value)) : Set(() => cub.DebugSetNeeds(args[1], value));
        }

        private static Transform NearestPond(PlayerController fox) =>
            Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None)
                .OrderBy(source => (source.transform.position - fox.transform.position).sqrMagnitude).FirstOrDefault()?.transform;

        private static Result ResetCooldowns(PlayerController fox)
        {
            fox?.GetComponent<PlayerScent>()?.ResetCooldown();
            Find<CubDistraction>()?.ResetCooldown();
            return Done;
        }

        private static void BringCub(PlayerController fox)
        {
            var cub = Find<CubController>();
            if (cub == null || fox.IsGuidedMovement || cub.GetStage() < CubStage.WaterTrips || !cub.GetStats().IsAlive())
                return;

            Transform mother = fox.transform;
            Vector3 behind = mother.position - Vector3.ProjectOnPlane(mother.forward, Vector3.up).normalized * 1.2f;
            if (!SpawnPoint.TryFindNavMeshPosition(behind, out Vector3 position))
                return;

            cub.PlaceOnGround(position, Quaternion.Euler(0f, mother.eulerAngles.y, 0f));
            cub.StartFollowing();
        }

        private static Result Cub(string action, string stage)
        {
            var cub = Find<CubController>();
            if (cub == null) return Missing;
            if (action == "home" && stage == null) return Set(cub.ReturnToHome);
            return action == "stage" && EnumName(stage, out CubStage value) ? Set(() => cub.DebugStage = value) : Invalid;
        }

        private static Trap NearestTrap(PlayerController fox) => fox == null ? null :
            Object.FindObjectsByType<Trap>(FindObjectsSortMode.None)
                .OrderBy(trap => (trap.transform.position - fox.transform.position).sqrMagnitude).FirstOrDefault();

        private static Result Upgrade(string command, string first, string second, DenController den, PlayerController fox)
        {
            var upgrades = den?.Upgrades;
            if (command == "upgrade" && EnumName(first, out PlayerUpgradeType playerUpgrade) && playerUpgrade != PlayerUpgradeType.None)
            {
                var playerUpgrades = fox?.GetComponent<PlayerUpgrades>();
                if (playerUpgrades == null) return Missing;
                var state = playerUpgrades.CaptureState();
                if (!state.unlocked.Contains(playerUpgrade)) state.unlocked.Add(playerUpgrade);
                return Set(() => playerUpgrades.RestoreState(state));
            }
            if (upgrades == null) return Missing;
            var denState = upgrades.CaptureState();
            if (command == "storage")
            {
                if (first == "cooling" && second is "on" or "off") denState.cooledStorage = second == "on";
                else if (first == "size" && second is "4" or "8") denState.expandedStorage = second == "8";
                else return Invalid;
            }
            else if (EnumName(first, out DenUpgradeType denUpgrade) && denUpgrade != DenUpgradeType.None)
            {
                denState.expandedStorage |= denUpgrade == DenUpgradeType.LargerStorage;
                denState.cooledStorage |= denUpgrade == DenUpgradeType.CooledStorage;
                denState.softBed |= denUpgrade == DenUpgradeType.SoftBed;
            }
            else return Invalid;

            den.UpdateFreshness();
            if (!den.GetStorage().SetCapacity(denState.expandedStorage ? 8 : 4)) return Result.KeepOpen("Obsadený sklad sa nedá zmenšiť.");
            return Set(() => upgrades.RestoreState(denState));
        }

        private static Result Story(string phase)
        {
            var storm = FindStoryTravel();
            if (storm == null)
                return Result.KeepOpen("Táto scéna nemá príbehovú búrku. Spusti MainWorld alebo Novú hru z hlavného menu.");

            var weeks = Find<WeekProgression>();
            var clock = Find<GameClock>();
            string message = storm.RunDebugStoryPhase(phase, weeks, clock, out bool started);
            return started ? Result.Success(message, cubWasTeleported: phase == "bridge") : Result.KeepOpen(message);
        }

        private static Result Bridge(string phase)
        {
            if (phase == "start") return Story("bridge");

            var bridge = Find<BridgeSequence>();
            if (bridge == null) return Missing;
            if (phase is "midpoint" or "drop" or "jump" or "ending")
                FindStoryTravel()?.PrepareDebugBridge();
            return bridge.DebugStartPhase(phase) ? Done : Result.KeepOpen("Fázu sa nepodarilo spustiť.");
        }

        private static IDebugStoryTravel FindStoryTravel() =>
            Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .OfType<IDebugStoryTravel>().FirstOrDefault();

        private Result Checkpoint(string action)
        {
            var saves = Find<SaveManager>();
            if (saves == null) return Missing;
            if (action == "save")
            {
                if (Find<BridgeSequence>()?.IsActive == true) return Result.KeepOpen("Debug checkpoint ulož mimo prechodu cez kmeň.");
                checkpoint = saves.CreateSaveData();
                return checkpoint != null ? Result.Success("Debug checkpoint je uložený v pamäti.") : Missing;
            }
            if (action != "load") return Invalid;
            return checkpoint != null && saves.TryRestoreGame(checkpoint) ? Done : Result.KeepOpen("Debug checkpoint sa nepodarilo obnoviť.");
        }

        private Result Fly(PlayerController fox, bool enabled)
        {
            if (fox.IsMovementLocked || fox.IsGuidedMovement) return Missing;
            if (enabled) creativeBeforeFly ??= fox.IsCreativeMode;
            fox.DebugSetFlying(enabled, creativeBeforeFly ?? fox.IsCreativeMode);
            if (!enabled) creativeBeforeFly = null;
            return Done;
        }

        private static string Status(string target, PlayerController fox, CubStats cub, GameClock clock, DenController den, HunterController hunter)
        {
            var stats = fox?.GetComponent<PlayerStats>();
            return target switch
            {
                "fox" when stats != null => $"HP {stats.GetHealth():0.#} | hlad {stats.GetSatiety():0.#} | voda {stats.GetHydration():0.#} | stamina {stats.GetStamina():0.#} | odpočinok {stats.GetRest():0.#}",
                "cub" when cub != null => $"HP {cub.GetHealth():0.#} | hlad {cub.GetSatiety():0.#} | voda {cub.GetHydration():0.#}",
                "clock" when clock != null => $"{WeekProgression.WeekLabel(Find<WeekProgression>()?.GetCurrentWeek() ?? 1)} | hodina {clock.GetTimeOfDay():0.00}",
                "hunter" when hunter != null => hunter.DebugStatus,
                "bridge" when Find<BridgeSequence>() is BridgeSequence bridge => $"Aktívny: {bridge.IsActive} | rovnováha {bridge.Balance:0.00}",
                "inventory" => ContainerStatus(fox?.GetComponent<PlayerInventory>()?.GetContainer()),
                "storage" => ContainerStatus(den?.GetStorage()),
                _ => Missing.Message
            };
        }

        private static string ContainerStatus(ItemContainer container) => container == null ? Missing.Message :
            string.Join("\n", Enumerable.Range(0, container.GetCapacity()).Select(index =>
                $"{index + 1}. {string.Join(", ", container.GetSlot(index).GroupBy(piece => piece.GetDefinition().DisplayName).Select(group => $"{group.Key} × {group.Count()}"))}"));

        private static string Inspect()
        {
            Camera camera = Camera.main;
            return camera != null && Physics.Raycast(camera.transform.position, camera.transform.forward, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore)
                ? $"{hit.collider.name} | {hit.distance:0.0} m | {hit.point}" : "V zameriavači nie je objekt.";
        }

        private static Result Show(string target, bool enabled, PlayerController fox) => target switch
        {
            "fps" when Find<PerformanceOverlay>() is PerformanceOverlay overlay => Set(() => overlay.DebugSetVisible(enabled)),
            "scent" or "vision" or "nav" when fox != null => Set(() => DebugConsoleOverlay.SetVisible(fox, target, enabled)),
            _ => Invalid
        };

        private static bool Quantity(string value, int fallback, int max, out int count)
        {
            count = fallback;
            return value == null || (int.TryParse(value, out count) && count > 0 && count <= max);
        }

        private static bool Number(string value, out float number) =>
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && WorldController.Finite(number);

        private static bool EnumName<T>(string value, out T result) where T : struct, Enum =>
            Enum.TryParse((value ?? "").Replace("-", ""), true, out result)
            && string.Equals(result.ToString(), (value ?? "").Replace("-", ""), StringComparison.OrdinalIgnoreCase);
    }
}
#endif
