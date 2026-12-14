using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using NVector3 = System.Numerics.Vector3;

namespace SpawnControl.Spawning
{
    /// <summary>
    /// Nests of the nest enemies (Old Birds) the config places in the inside pool, mirroring the game's outside nests:
    /// placed dormant at landing by the host, woken by an inside spawn, which teleports to one and consumes it.
    /// </summary>
    /// <remarks>
    /// The game only handles nests for enemies flagged outside (EnemyAI.Start: isOutsideEnemy and nestSpawnPrefab), and
    /// an enemy takes the first nest of its type in RoundManager.enemyNestSpawnObjects wherever it is. Inside and outside
    /// nests share that list, which the game syncs to the clients in order (SyncNestSpawnPositionsClientRpc); each
    /// machine tells them apart by position, as it tells an inside enemy from an outside one (closest AI node, the test
    /// StarlancerAIFix uses), so EnemyAI.Start gives the same result everywhere.
    /// </remarks>
    internal static class InsideNests
    {
        /// <summary>Added to the map seed: offsets the game does not use for its own generators.</summary>
        private const int CountSeed = 5143;
        private const int PlaceSeed = 5144;

        /// <summary>Random positions tried for one nest before giving up.</summary>
        private const int AttemptsPerNest = 60;

        /// <summary>Horizontal distance from an inside AI node within which a position is tried.</summary>
        private const float SearchRadius = 10f;

        /// <summary>Navmesh areas 5 and 6, the crawl spaces and vent ducts (RoundManager.GetLayermaskForEnemySizeLimit).</summary>
        private const int DuctAreas = 0x60;

        /// <summary>Gap kept between the floor and the bottom of the box tested for the model, above the floor tolerance.</summary>
        private const float FloorClearance = 0.4f;

        private static readonly AccessTools.FieldRef<RoundManager, int> RushIndex =
            AccessTools.FieldRefAccess<RoundManager, int>("enemyRushIndex");

        /// <summary>Canonical EnemyTypes of today's inside nest enemies, on every machine.</summary>
        private static readonly HashSet<EnemyType> Types = new HashSet<EnemyType>();

        private static readonly Dictionary<EnemyAINestSpawnObject, bool> NestInside = new Dictionary<EnemyAINestSpawnObject, bool>();

        /// <summary>Enemies of today's types whose EnemyAI.Start ran: the others spawned but have not taken their nest yet.</summary>
        private static readonly HashSet<EnemyAI> Started = new HashSet<EnemyAI>();

        private static Vector3[] insideNodes;
        private static Vector3[] outsideNodes;

        /// <summary>Inside nests still to wake by the apparatus spawns of the current call, or null outside one.</summary>
        private static Queue<Vector3> apparatusInside;

        private static int apparatusOutsideLeft;

        private static bool apparatusWaking;

        public static bool Any => Types.Count > 0;

        /// <summary>Called at landing on every machine with the canonical EnemyTypes whose nests are handled today.</summary>
        public static void StartDay(IEnumerable<EnemyType> types)
        {
            Types.Clear();
            Types.UnionWith(types);
        }

        /// <summary>Stops handling nests; the node positions stay for a mid-day <see cref="StartDay"/>.</summary>
        public static void Clear() => Types.Clear();

        public static void EndDay()
        {
            Types.Clear();
            NestInside.Clear();
            Started.Clear();
            insideNodes = null;
            outsideNodes = null;
        }

        public static bool Handles(EnemyType type) => type != null && Types.Contains(type);

        public static void MarkStarted(EnemyAI enemy) => Started.Add(enemy);

        /// <summary>Whether a position is inside the interior: closer to an inside AI node than to an outside one.</summary>
        public static bool IsInside(Vector3 position)
        {
            if (insideNodes == null || insideNodes.Length == 0)
            {
                insideNodes = GameObject.FindGameObjectsWithTag("AINode").Select(n => n.transform.position).ToArray();
                outsideNodes = GameObject.FindGameObjectsWithTag("OutsideAINode").Select(n => n.transform.position).ToArray();
            }
            return ClosestSquared(insideNodes, position) < ClosestSquared(outsideNodes, position);
        }

        public static bool IsInside(EnemyAINestSpawnObject nest)
        {
            if (!NestInside.TryGetValue(nest, out var inside))
            {
                NestInside[nest] = inside = IsInside(nest.transform.position);
            }
            return inside;
        }

        /// <summary>
        /// Host: inside nests of <paramref name="type"/> not yet promised to an enemy. Taken off: the vents holding one
        /// waiting to spawn, and the ones spawned inside whose Start (where they take their nest) has not run yet.
        /// </summary>
        public static int FreeInsideNests(RoundManager roundManager, EnemyType type)
        {
            var free = roundManager.enemyNestSpawnObjects.Count(n => n != null && n.enemyType == type && IsInside(n));
            foreach (var vent in roundManager.allEnemyVents)
            {
                if (vent != null && vent.occupied && vent.enemyType != null && ContentIndex.Canonical(vent.enemyType) == type)
                {
                    free--;
                }
            }
            foreach (var enemy in roundManager.SpawnedEnemies)
            {
                if (enemy != null && enemy.enemyType == type && !Started.Contains(enemy) && IsInside(enemy.transform.position))
                {
                    free--;
                }
            }
            return free;
        }

        /// <summary>Host, after the game (or SpawnCycleFixes) placed the outside nests at landing: places the inside ones.</summary>
        public static void Place(RoundManager roundManager)
        {
            if (!roundManager.IsServer || Types.Count == 0 || !WaveRules.Active)
            {
                return;
            }
            var counts = PlanCounts(roundManager);
            if (counts.Count == 0)
            {
                Log.Info("Inside nests: the inside waves played ahead for today draw no nest enemy, so no inside nest is placed.");
                return;
            }
            var site = new Site(roundManager);
            var random = new System.Random(StartOfRound.Instance.randomMapSeed + PlaceSeed);
            var placed = new List<NVector3>();
            foreach (var (type, count) in counts)
            {
                var key = ContentIndex.Get()?.EnemyKey(type) ?? type.enemyName;
                var model = NestModel.Of(roundManager, type);
                if (model == null)
                {
                    Log.Warning($"Inside nests: {key} has no nest prefab with a NetworkObject, so it gets no inside nest.");
                    continue;
                }
                var reasons = new Dictionary<string, int>();
                var done = 0;
                while (done < count && TryFindSpot(roundManager, model, site, placed, random, reasons, out var position, out var yaw))
                {
                    if (!Spawn(roundManager, model.Prefab, position, yaw))
                    {
                        break;
                    }
                    placed.Add(ToNumerics(position));
                    done++;
                    Log.Debug($"Inside nests: {key} nest at {position}, yaw {yaw}.");
                }
                var size = model.Bounds.size;
                var summary = $"Inside nests: {key} {done} of {count} placed (model {size.x:0.0} x {size.z:0.0} m, {model.Bounds.max.y:0.0} m high)";
                if (done < count)
                {
                    // Without a nest left, its inside draws go to other enemies (see WavePatches.HideNestless).
                    Log.Warning($"{summary}; no valid spot for the others: {string.Join(", ", reasons.OrderByDescending(r => r.Value).Select(r => $"{r.Key} x{r.Value}"))}.");
                }
                else
                {
                    Log.Info(summary + ".");
                }
            }
            Sync(roundManager);
        }

        /// <summary>Host, while the apparatus wakes the Old Birds (LungProp.DisconnectFromMachinery).</summary>
        public static void BeginApparatusWake()
        {
            apparatusWaking = true;
            apparatusInside = null;
        }

        public static void EndApparatusWake()
        {
            apparatusWaking = false;
            apparatusInside = null;
        }

        /// <summary>
        /// The apparatus spawns one Old Bird per nest found in the scene, all at the first outside AI node: once the
        /// outside nests are spoken for, the spawns left are sent to the inside nests, so these wake too.
        /// </summary>
        public static void RedirectApparatusSpawn(RoundManager roundManager, EnemyType type, ref Vector3 position)
        {
            if (!apparatusWaking || type == null || !Handles(ContentIndex.Canonical(type)))
            {
                return;
            }
            if (apparatusInside == null)
            {
                var nests = roundManager.enemyNestSpawnObjects.Where(n => n != null && n.enemyType == type).ToList();
                apparatusOutsideLeft = nests.Count(n => !IsInside(n));
                apparatusInside = new Queue<Vector3>(nests.Where(IsInside).Select(n => n.transform.position));
            }
            if (apparatusOutsideLeft > 0)
            {
                apparatusOutsideLeft--;
            }
            else if (apparatusInside.Count > 0)
            {
                position = apparatusInside.Dequeue();
                Log.Info($"Apparatus pulled: an Old Bird wakes at an inside nest ({apparatusInside.Count} left).");
            }
        }

        /// <summary>The nests each inside nest enemy gets today, in the order of the inside list.</summary>
        private static List<(EnemyType type, int count)> PlanCounts(RoundManager roundManager)
        {
            var level = roundManager.currentLevel;
            var time = TimeOfDay.Instance;
            var disabled = new NestPlanEnemy { SpawningDisabled = true };
            var enemies = new List<(EnemyType type, NestPlanEnemy enemy)>();
            var entries = new List<(NestPlanEnemy, int)>();
            foreach (var entry in level.Enemies)
            {
                var type = entry?.enemyType;
                if (type == null)
                {
                    entries.Add((disabled, 0));
                    continue;
                }
                var enemy = enemies.FirstOrDefault(e => e.type == type).enemy;
                if (enemy == null)
                {
                    enemy = new NestPlanEnemy
                    {
                        Power = type.PowerLevel,
                        MaxCount = type.MaxCount,
                        Diversity = type.DiversityPowerLevel,
                        SpawningDisabled = type.spawningDisabled,
                        ProbabilityCurve = type.probabilityCurve != null ? (System.Func<float, float>)type.probabilityCurve.Evaluate : _ => 1f,
                        NumberFalloff = type.useNumberSpawnedFalloff && type.numberSpawnedFalloff != null ? type.numberSpawnedFalloff.Evaluate : (System.Func<float, float>)null,
                        InteriorBonus = type.increasedChanceInterior != -1 && type.increasedChanceInterior == roundManager.currentDungeonType,
                        Nest = Handles(ContentIndex.Canonical(type)) && NestPrefab(type) != null
                            ? type.useMinEnemyThresholdForNest ? NestRule.Threshold : NestRule.PerSpawn
                            : NestRule.None,
                        MinForNest = type.minEnemiesToSpawnNest,
                    };
                    enemies.Add((type, enemy));
                }
                entries.Add((enemy, entry.rarity));
            }
            var day = new InsideNestDay
            {
                NumberOfHours = time.numberOfHours,
                IntervalHours = roundManager.hourTimeBetweenEnemySpawnBatches,
                LengthOfHours = time.lengthOfHours,
                TotalTime = time.totalTime,
                SpawnChance = level.enemySpawnChanceThroughoutDay.Evaluate,
                ProbabilityRange = level.spawnProbabilityRange,
                DaysUntilDeadline = time.daysUntilDeadline,
                Challenge = StartOfRound.Instance.isChallengeFile,
                GameMinimum = roundManager.minEnemiesToSpawn,
                PerWave = WaveRules.Counter(Pool.Inside).Limits,
                MaxPerDay = WaveRules.DayCounter(Pool.Inside).Max,
                Budget = roundManager.currentMaxInsidePower,
                DiversityBudget = roundManager.currentMaxInsideDiversityLevel,
                // RoundManager.BeginEnemySpawning: no inside wave without vents or with a zero budget.
                Vents = level.maxEnemyPowerCount > 0 ? roundManager.allEnemyVents.Length : 0,
                RushIndex = RushIndex(roundManager),
                BoostIndex = roundManager.increasedInsideEnemySpawnRateIndex,
            };
            var plan = InsideNestPlanner.Plan(day, entries, new System.Random(StartOfRound.Instance.randomMapSeed + CountSeed));
            return enemies.Where(e => plan.TryGetValue(e.enemy, out var n) && n > 0).Select(e => (e.type, plan[e.enemy])).ToList();
        }

        /// <summary>The nest prefab the game would spawn for this list entry's EnemyType (RoundManager.SpawnNestObjectForOutsideEnemy).</summary>
        private static GameObject NestPrefab(EnemyType type) => type.nestSpawnPrefab != null ? type.nestSpawnPrefab : ContentIndex.Canonical(type).nestSpawnPrefab;

        private static bool TryFindSpot(RoundManager roundManager, NestModel model, Site site, List<NVector3> placed, System.Random random,
            Dictionary<string, int> reasons, out Vector3 position, out int yaw)
        {
            position = default;
            yaw = 0;
            if (site.Nodes.Length == 0)
            {
                Count(reasons, "no inside AI node");
                return false;
            }
            var filter = new NavMeshQueryFilter { agentTypeID = model.AgentType, areaMask = model.AreaMask };
            var entrance = site.Entrance(filter);
            var path = new NavMeshPath();
            for (var attempt = 0; attempt < AttemptsPerNest; attempt++)
            {
                // Always the same draws per attempt, so the result only depends on the map seed and the generated interior.
                var node = site.Nodes[random.Next(site.Nodes.Length)];
                var x = (float)(random.NextDouble() * 2 - 1) * SearchRadius;
                var z = (float)(random.NextDouble() * 2 - 1) * SearchRadius;
                yaw = random.Next(-180, 180);
                if (!NavMesh.SamplePosition(node + new Vector3(x, 0f, z), out var hit, 4f, filter))
                {
                    Count(reasons, "no navmesh for the enemy");
                    continue;
                }
                var candidate = Measure(model, hit.position, yaw, filter, entrance, path);
                var reason = NestSpotRules.Rejection(candidate, model.Limits, site.Entrances, site.Doors, site.Vents, placed);
                if (reason == null)
                {
                    position = hit.position;
                    return true;
                }
                Count(reasons, reason);
            }
            return false;
        }

        private static NestCandidate Measure(NestModel model, Vector3 position, int yaw, NavMeshQueryFilter filter, Vector3? entrance, NavMeshPath path)
        {
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var bounds = model.Bounds;
            var centre = Floor(position) ?? float.NaN;
            var floor = new Vector3(position.x, float.IsNaN(centre) ? position.y : centre, position.z);
            var heights = new List<float> { centre };
            foreach (var corner in new[] { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(1f, 1f) })
            {
                var local = new Vector3(bounds.center.x + corner.x * bounds.extents.x, 0f, bounds.center.z + corner.y * bounds.extents.z);
                heights.Add(Floor(floor + rotation * local) ?? float.NaN);
            }
            var bottom = Mathf.Max(bounds.min.y, 0f) + model.Limits.MaxFloorStep + FloorClearance;
            var top = Mathf.Max(bounds.max.y, bottom + 0.2f);
            var boxCentre = floor + rotation * new Vector3(bounds.center.x, (bottom + top) / 2f, bounds.center.z);
            var halfExtents = new Vector3(bounds.extents.x, (top - bottom) / 2f, bounds.extents.z);
            return new NestCandidate
            {
                Position = ToNumerics(floor),
                Inside = IsInside(position),
                Reachable = entrance == null || (NavMesh.CalculatePath(entrance.Value, position, filter, path) && path.status == NavMeshPathStatus.PathComplete),
                FloorHeights = heights,
                EdgeDistance = NavMesh.FindClosestEdge(position, out var edge, filter) ? edge.distance : 0f,
                Obstructed = Physics.CheckBox(boxCentre, halfExtents, rotation, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore),
            };
        }

        /// <summary>Height of the floor under a point, or null when there is none within reach.</summary>
        private static float? Floor(Vector3 point) =>
            Physics.Raycast(point + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)
                ? hit.point.y
                : (float?)null;

        /// <summary>Spawns the nest as RoundManager.SpawnNestObjectForOutsideEnemy does.</summary>
        private static bool Spawn(RoundManager roundManager, GameObject prefab, Vector3 position, int yaw)
        {
            var nest = Object.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f));
            var networkObject = nest.GetComponentInChildren<NetworkObject>();
            if (networkObject == null)
            {
                Log.Error($"Inside nests: the nest prefab {prefab.name} has no NetworkObject.");
                Object.Destroy(nest);
                return false;
            }
            networkObject.Spawn(destroyWithScene: true);
            var spawnObject = nest.GetComponent<EnemyAINestSpawnObject>();
            if (spawnObject == null)
            {
                Log.Error($"Inside nests: the nest prefab {prefab.name} has no EnemyAINestSpawnObject.");
                return false;
            }
            roundManager.enemyNestSpawnObjects.Add(spawnObject);
            return true;
        }

        /// <summary>Sends the whole nest list, outside nests first, as the game does after its prediction: clients replace theirs with it.</summary>
        private static void Sync(RoundManager roundManager)
        {
            var references = roundManager.enemyNestSpawnObjects
                .Where(n => n != null)
                .Select(n => n.GetComponent<NetworkObject>())
                .Where(o => o != null)
                .Select(o => (NetworkObjectReference)o)
                .ToArray();
            if (references.Length > 0)
            {
                roundManager.SyncNestSpawnObjectsOrderServerRpc(references);
            }
        }

        private static float ClosestSquared(Vector3[] nodes, Vector3 position)
        {
            var closest = float.PositiveInfinity;
            foreach (var node in nodes)
            {
                closest = Mathf.Min(closest, (node - position).sqrMagnitude);
            }
            return closest;
        }

        private static void Count(Dictionary<string, int> reasons, string reason)
        {
            reasons.TryGetValue(reason, out var count);
            reasons[reason] = count + 1;
        }

        internal static NVector3 ToNumerics(Vector3 v) => new NVector3(v.x, v.y, v.z);

        /// <summary>The nest prefab of an enemy, its size, and the navmesh its enemy walks.</summary>
        private sealed class NestModel
        {
            public GameObject Prefab;
            public Bounds Bounds;
            public int AgentType;
            public int AreaMask;
            public NestSpotLimits Limits;

            public static NestModel Of(RoundManager roundManager, EnemyType type)
            {
                var prefab = NestPrefab(type);
                if (prefab == null || prefab.GetComponentInChildren<NetworkObject>(true) == null)
                {
                    return null;
                }
                var canonical = ContentIndex.Canonical(type);
                var agent = canonical.enemyPrefab != null ? canonical.enemyPrefab.GetComponentInChildren<NavMeshAgent>(true) : null;
                var bounds = MeshBounds(prefab) ?? new Bounds(new Vector3(0f, 1f, 0f), new Vector3(type.nestSpawnPrefabWidth, 2f, type.nestSpawnPrefabWidth));
                return new NestModel
                {
                    Prefab = prefab,
                    Bounds = bounds,
                    AgentType = agent != null ? agent.agentTypeID : 0,
                    // The areas the enemy walks (EnemyAI.GetAINodes: its agent's mask, cut down by its size limit).
                    AreaMask = roundManager.GetLayermaskForEnemySizeLimit(canonical, agent != null, agent != null ? agent.areaMask : -1) & ~DuctAreas,
                    // Distances are measured from the pivot: the circle covers a footprint offset from it too.
                    Limits = new NestSpotLimits { Radius = new Vector2(bounds.center.x, bounds.center.z).magnitude + new Vector2(bounds.extents.x, bounds.extents.z).magnitude },
                };
            }

            /// <summary>
            /// Bounds of the meshes the prefab draws, in the frame of a nest spawned at the origin with no rotation:
            /// the root's position and rotation are replaced at spawn, its scale is kept (Object.Instantiate).
            /// </summary>
            private static Bounds? MeshBounds(GameObject prefab)
            {
                var root = prefab.transform;
                // Into the root's local space, then its local scale: a parent the prefab may sit under is not spawned.
                var toNest = Matrix4x4.Scale(root.localScale) * root.worldToLocalMatrix;
                Bounds? bounds = null;
                foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh != null && Draws(renderer, root))
                    {
                        bounds = Encapsulate(bounds, toNest * renderer.transform.localToWorldMatrix, mesh.bounds);
                    }
                }
                foreach (var skinned in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (skinned.sharedMesh != null && Draws(skinned, root))
                    {
                        bounds = Encapsulate(bounds, toNest * skinned.transform.localToWorldMatrix, skinned.sharedMesh.bounds);
                    }
                }
                return bounds;
            }

            /// <summary>
            /// Whether a renderer shows anything once spawned: enabled, with a material, on an active object. Leaves out
            /// collider helpers with their renderer off and trigger volumes with no material, such as the 12 m sphere of a
            /// JLL lightning rod some modded Old Bird nests carry.
            /// </summary>
            private static bool Draws(Renderer renderer, Transform root)
            {
                if (!renderer.enabled || !renderer.sharedMaterials.Any(m => m != null))
                {
                    return false;
                }
                for (var t = renderer.transform; t != null; t = t == root ? null : t.parent)
                {
                    if (!t.gameObject.activeSelf)
                    {
                        return false;
                    }
                }
                return true;
            }

            private static Bounds Encapsulate(Bounds? bounds, Matrix4x4 matrix, Bounds local)
            {
                var result = bounds ?? new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
                for (var i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    result.Encapsulate(matrix.MultiplyPoint3x4(corner));
                }
                return result;
            }
        }

        /// <summary>What the placement keeps away from, read once per landing.</summary>
        private sealed class Site
        {
            public readonly Vector3[] Nodes;
            public readonly List<NVector3> Entrances;
            public readonly List<NVector3> Doors;
            public readonly List<NVector3> Vents;
            private readonly Vector3? mainEntrance;
            private readonly Dictionary<(int, int), Vector3?> entranceOnNavMesh = new Dictionary<(int, int), Vector3?>();

            public Site(RoundManager roundManager)
            {
                // Sorted, so that the seeded draws pick the same nodes whatever order the scene returns them in.
                Nodes = GameObject.FindGameObjectsWithTag("AINode").Select(n => n.transform.position)
                    .OrderBy(p => p.x).ThenBy(p => p.y).ThenBy(p => p.z).ToArray();
                var inside = Object.FindObjectsOfType<EntranceTeleport>().Where(e => !e.isEntranceToBuilding).ToList();
                Entrances = inside.Select(e => ToNumerics(e.entrancePoint != null ? e.entrancePoint.position : e.transform.position)).ToList();
                var main = inside.FirstOrDefault(e => e.entranceId == 0);
                mainEntrance = main != null ? (main.entrancePoint != null ? main.entrancePoint.position : main.transform.position) : (Vector3?)null;
                Doors = Object.FindObjectsOfType<DoorLock>().Select(d => ToNumerics(d.transform.position)).ToList();
                var dungeon = roundManager.dungeonGenerator != null && roundManager.dungeonGenerator.Generator != null ? roundManager.dungeonGenerator.Generator.CurrentDungeon : null;
                if (dungeon != null)
                {
                    Doors.AddRange(dungeon.AllTiles.Where(t => t != null).SelectMany(t => t.UsedDoorways).Where(d => d != null).Select(d => ToNumerics(d.transform.position)));
                }
                Vents = roundManager.allEnemyVents.Where(v => v != null)
                    .Select(v => ToNumerics(v.floorNode != null ? v.floorNode.position : v.transform.position)).ToList();
            }

            /// <summary>The main entrance on the enemy's navmesh, or null when it cannot be found (reachability is then not checked).</summary>
            public Vector3? Entrance(NavMeshQueryFilter filter)
            {
                var key = (filter.agentTypeID, filter.areaMask);
                if (!entranceOnNavMesh.TryGetValue(key, out var found))
                {
                    found = mainEntrance != null && NavMesh.SamplePosition(mainEntrance.Value, out var hit, 5f, filter) ? hit.position : (Vector3?)null;
                    entranceOnNavMesh[key] = found;
                    if (found == null)
                    {
                        Log.Warning("Inside nests: the main entrance is not on the enemy's navmesh, so the nests' reachability is not checked.");
                    }
                }
                return found;
            }
        }
    }
}
