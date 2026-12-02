using System;
using System.Collections.Generic;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

// Incremental A* on the original collision grid. Movement/encounter rules live
// in the callers; a pending search keeps the previous route available.
public sealed class ElfMazeNavigation
{
    private const float Cell = .3f;
    private const int NodesPerStep = 128;
    private static readonly long FrameBudgetTicks = Math.Max(1, Stopwatch.Frequency * 15 / 10000); // 1.5 ms, shared by all enemies
    private static int budgetFrame = -1;
    private static long spentTicks;
    private readonly Transform elf, player;
    private readonly Collider[] overlaps = new Collider[64];
    private readonly RaycastHit[] hits = new RaycastHit[64];
    private readonly Dictionary<Vector2Int, bool> free = new Dictionary<Vector2Int, bool>(1024);
    private readonly List<Vector3> route = new List<Vector3>(256);
    private readonly List<Vector2Int> open = new List<Vector2Int>(512);
    private readonly Dictionary<Vector2Int, int> openIndices = new Dictionary<Vector2Int, int>(512);
    private readonly Dictionary<Vector2Int, int> costs = new Dictionary<Vector2Int, int>(1024);
    private readonly Dictionary<Vector2Int, int> insertionOrder = new Dictionary<Vector2Int, int>(1024);
    private readonly Dictionary<Vector2Int, Vector2Int> parents = new Dictionary<Vector2Int, Vector2Int>(1024);
    private readonly HashSet<Vector2Int> closed = new HashSet<Vector2Int>();
    private readonly Dictionary<Collider, bool> ignoredNames = new Dictionary<Collider, bool>(256);
    private static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
    private Vector2Int start, goal, closest;
    private Vector3 planTarget;
    private int closestDistance, visited, sequence;
    private bool planning;
    private float nextPlan;
    private int routeIndex;
    public ElfMazeNavigation(Transform elf, Transform player) { this.elf = elf; this.player = player; }
    public void ResetRoute() { route.Clear(); routeIndex = 0; nextPlan = 0; planning = false; }
    public Vector3 AwayDirection(Vector3 threat)
    {
        Vector3 away = Vector3.ProjectOnPlane(elf.position - threat, Vector3.up).normalized;
        if (away.sqrMagnitude < .001f) away = -elf.forward;
        Vector3 best = Vector3.zero;
        float bestScore = -1;
        for (int i = 0; i < 13; i++)
        {
            float angle = i == 0 ? 0 : ((i + 1) / 2) * 15f * (i % 2 == 0 ? -1 : 1);
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
            float score = Vector3.Dot(direction, away);
            if (score <= bestScore || !Clear(elf.position, elf.position + direction * .25f)) continue;
            best = direction; bestScore = score;
        }
        return best;
    }
    private bool Ignore(Collider collider)
    {
        if (collider.transform.IsChildOf(elf) || collider.transform.IsChildOf(player)) return true;
        if (ignoredNames.TryGetValue(collider, out bool ignored)) return ignored;
        string name = collider.name;
        ignored = name.IndexOf("blocker", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("mail box must", StringComparison.OrdinalIgnoreCase) >= 0;
        ignoredNames[collider] = ignored;
        return ignored;
    }
    public bool Clear(Vector3 a, Vector3 b, float radius = .12f)
    {
        a.y = b.y = elf.position.y + .35f;
        Vector3 offset = b - a;
        if (offset.sqrMagnitude < .00001f) return true;
        int count = Physics.SphereCastNonAlloc(a, radius, offset.normalized, hits, offset.magnitude, ~0, QueryTriggerInteraction.Ignore);
        // Never interpret a truncated query as a clear path.
        if (count == hits.Length) return false;
        for (int i = 0; i < count; i++) if (!Ignore(hits[i].collider) && hits[i].normal.y < .7f) return false;
        return true;
    }
    private Vector2Int Key(Vector3 p) => new Vector2Int(Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.z / Cell));
    private Vector3 Position(Vector2Int key) => new Vector3(key.x * Cell, elf.position.y, key.y * Cell);
    private bool Free(Vector2Int key)
    {
        if (free.TryGetValue(key, out bool value)) return value;
        int count = Physics.OverlapSphereNonAlloc(Position(key) + Vector3.up * .35f, .13f, overlaps, ~0, QueryTriggerInteraction.Ignore);
        value = count < overlaps.Length;
        for (int i = 0; i < count && value; i++) if (!Ignore(overlaps[i])) value = false;
        free[key] = value;
        return value;
    }
    public Vector3 Direction(Vector3 target)
    {
        if (Clear(elf.position, target)) { planning = false; return target - elf.position; }
        if (!planning && Time.time >= nextPlan) BeginPlan(target);
        if (planning) StepPlan();
        while (routeIndex < route.Count && Vector3.ProjectOnPlane(route[routeIndex] - elf.position, Vector3.up).magnitude < .12f) routeIndex++;
        if (routeIndex >= route.Count) return Vector3.zero;
        // Limit look-ahead work too; the immediate movement is still collision checked.
        for (int i = 0; i < 8 && routeIndex + 1 < route.Count && Clear(elf.position, route[routeIndex + 1]); i++) routeIndex++;
        return route[routeIndex] - elf.position;
    }
    private void BeginPlan(Vector3 target)
    {
        free.Clear(); open.Clear(); openIndices.Clear(); costs.Clear(); parents.Clear(); closed.Clear(); insertionOrder.Clear();
        start = Key(elf.position); goal = Key(target); planTarget = target;
        closest = start; closestDistance = (start - goal).sqrMagnitude;
        visited = sequence = 0; costs[start] = 0;
        PushOrUpdate(start);
        planning = true;
        nextPlan = Time.time + .7f;
    }
    private void StepPlan()
    {
        if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; spentTicks = 0; }
        if (spentTicks >= FrameBudgetTicks) return;
        long began = Stopwatch.GetTimestamp();
        try
        {
            for (int step = 0; step < NodesPerStep && open.Count > 0 && visited < 5000; step++, visited++)
            {
                var current = Pop();
                int distance = (current - goal).sqrMagnitude;
                if (distance < closestDistance) { closest = current; closestDistance = distance; }
                if (current == goal || distance <= 1 && Clear(Position(current), planTarget)) { CompletePlan(current); return; }
                closed.Add(current);
                foreach (var d in Directions)
                {
                    var next = current + d;
                    if (closed.Contains(next) || Mathf.Abs(next.x - start.x) > 45 || Mathf.Abs(next.y - start.y) > 45 || !Free(next)) continue;
                    if (!Clear(Position(current), Position(next))) continue;
                    int cost = costs[current] + 1;
                    if (costs.TryGetValue(next, out int old) && old <= cost) continue;
                    costs[next] = cost; parents[next] = current;
                    PushOrUpdate(next);
                }
                if (spentTicks + Stopwatch.GetTimestamp() - began >= FrameBudgetTicks) { visited++; break; }
            }
            if (open.Count == 0 || visited >= 5000) CompletePlan(closest);
        }
        finally { spentTicks += Stopwatch.GetTimestamp() - began; }
    }
    private void CompletePlan(Vector2Int end)
    {
        route.Clear(); routeIndex = 0;
        for (var node = end; node != start; node = parents[node]) route.Add(Position(node));
        route.Reverse(); planning = false;
        // Do not start a second search immediately if a difficult search took a while.
        nextPlan = Mathf.Max(nextPlan, Time.time + .1f);
    }
    private bool Before(Vector2Int a, Vector2Int b)
    {
        var da = a - goal; var db = b - goal;
        int fa = costs[a] + Mathf.Abs(da.x) + Mathf.Abs(da.y);
        int fb = costs[b] + Mathf.Abs(db.x) + Mathf.Abs(db.y);
        return fa < fb || fa == fb && insertionOrder[a] < insertionOrder[b];
    }
    private void Swap(int a, int b)
    {
        var value = open[a]; open[a] = open[b]; open[b] = value;
        openIndices[open[a]] = a; openIndices[open[b]] = b;
    }
    private void PushOrUpdate(Vector2Int key)
    {
        if (!openIndices.TryGetValue(key, out int index))
        {
            index = open.Count; open.Add(key); openIndices[key] = index; insertionOrder[key] = sequence++;
        }
        while (index > 0)
        {
            int parent = (index - 1) / 2;
            if (!Before(open[index], open[parent])) break;
            Swap(index, parent); index = parent;
        }
    }
    private Vector2Int Pop()
    {
        var result = open[0]; int last = open.Count - 1;
        Swap(0, last); open.RemoveAt(last); openIndices.Remove(result);
        int index = 0;
        while (index * 2 + 1 < open.Count)
        {
            int child = index * 2 + 1;
            if (child + 1 < open.Count && Before(open[child + 1], open[child])) child++;
            if (!Before(open[child], open[index])) break;
            Swap(index, child); index = child;
        }
        return result;
    }
}
