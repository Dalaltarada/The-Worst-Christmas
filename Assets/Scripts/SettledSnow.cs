using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public sealed class SettledSnow : MonoBehaviour
{
    [SerializeField, Min(1)] private int maximumSettledFlakes = 12000;
    [SerializeField, Min(.001f)] private float flakeSize = .12f;
    [SerializeField] private Transform house;
    [SerializeField] private bool startWithGroundSnow = true;
    [SerializeField, Min(.1f)] private float groundSnowGridSize = .2f;
    private ParticleSystem falling, settled;
    private ParticleSystem.Particle[] particles;
    private Bounds houseBounds;
    private bool hasHouseBounds;
    private Material settledMaterial;
    private Material groundMaterial;
    private Mesh groundMesh;
    private readonly Dictionary<Vector2Int, float> surfaceHeights = new Dictionary<Vector2Int, float>();
    private readonly RaycastHit[] surfaceHits = new RaycastHit[64];
    private readonly List<ParticleCollisionEvent> collisions = new List<ParticleCollisionEvent>();

    private void Awake()
    {
        falling = GetComponent<ParticleSystem>();
        if (house != null)
        {
            foreach (var surface in house.GetComponentsInChildren<Renderer>(true))
            {
                if (surface is ParticleSystemRenderer) continue;
                if (!hasHouseBounds) { houseBounds = surface.bounds; hasHouseBounds = true; }
                else houseBounds.Encapsulate(surface.bounds);
            }
            houseBounds.Expand(.3f);
        }
        var collision = falling.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.sendCollisionMessages = true;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.enableDynamicColliders = true;

        var layer = new GameObject("Settled snow");
        layer.transform.SetParent(transform, false);
        settled = layer.AddComponent<ParticleSystem>();
        settled.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = settled.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maximumSettledFlakes;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        main.startLifetime = float.MaxValue;
        main.startSize = flakeSize;
        main.startColor = new Color(.97f, .98f, 1f, .9f);
        var emission = settled.emission;
        emission.enabled = false;
        var shape = settled.shape;
        shape.enabled = false;
        var renderer = settled.GetComponent<ParticleSystemRenderer>();
        // Falling soft particles fade at geometry intersections; ground snow must not.
        settledMaterial = new Material(Resources.Load<Shader>("SettledSnow"));
        settledMaterial.mainTexture = falling.GetComponent<ParticleSystemRenderer>().sharedMaterial.mainTexture;
        renderer.sharedMaterial = settledMaterial;
        renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        settled.Play();
    }

    private void Start()
    {
        if (!startWithGroundSnow || !hasHouseBounds) return;
        Physics.SyncTransforms();
        // Build a continuous, already-settled blanket, rather than waiting for
        // tiny individual flakes to cover the lawn over several minutes.
        float step = Mathf.Max(groundSnowGridSize,
            Mathf.Sqrt(houseBounds.size.x * houseBounds.size.z / 180000f));
        int columns = Mathf.CeilToInt(houseBounds.size.x / step);
        int rows = Mathf.CeilToInt(houseBounds.size.z / step);
        var points = new Vector3[columns + 1, rows + 1];
        var valid = new bool[columns + 1, rows + 1];
        float top = Mathf.Max(houseBounds.max.y, transform.position.y) + 5f;
        for (int x = 0; x <= columns; x++)
        for (int z = 0; z <= rows; z++)
        {
            var origin = new Vector3(houseBounds.min.x + x * step, top, houseBounds.min.z + z * step);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, surfaceHits,
                top - houseBounds.min.y + 100f, ~0, QueryTriggerInteraction.Ignore);
            int nearest = -1;
            for (int i = 0; i < count; i++)
            {
                if (surfaceHits[i].rigidbody != null || surfaceHits[i].collider is CharacterController) continue;
                if (nearest < 0 || surfaceHits[i].distance < surfaceHits[nearest].distance) nearest = i;
            }
            if (nearest < 0 || surfaceHits[nearest].normal.y < .9f) continue;
            points[x, z] = surfaceHits[nearest].point + Vector3.up * .012f;
            valid[x, z] = true;
        }
        var cells = new bool[columns, rows];
        for (int x = 0; x < columns; x++)
        for (int z = 0; z < rows; z++)
        {
            if (!valid[x,z] || !valid[x,z+1] || !valid[x+1,z] || !valid[x+1,z+1]) continue;
            Vector3 a = points[x,z], b = points[x,z+1], c = points[x+1,z+1], d = points[x+1,z];
            // Do not stretch snow across walls, furniture, or drops at roof edges.
            float low = Mathf.Min(Mathf.Min(a.y,b.y), Mathf.Min(c.y,d.y));
            float high = Mathf.Max(Mathf.Max(a.y,b.y), Mathf.Max(c.y,d.y));
            if (high - low > .25f) continue;
            cells[x,z] = true;
        }
        // Shared vertices carry coverage: exposed edges blend into the original
        // ground instead of showing the rectangular outline of each grid cell.
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var triangles = new List<int>();
        for (int x = 0; x <= columns; x++)
        for (int z = 0; z <= rows; z++)
        {
            vertices.Add(points[x,z]);
            bool interior = x > 0 && z > 0 && x < columns && z < rows &&
                cells[x-1,z-1] && cells[x-1,z] && cells[x,z-1] && cells[x,z];
            colors.Add(new Color(1, 1, 1, interior ? 1f : 0f));
        }
        for (int x = 0; x < columns; x++)
        for (int z = 0; z < rows; z++)
        {
            if (!cells[x,z]) continue;
            int a = x * (rows + 1) + z, b = a + 1;
            int d = (x + 1) * (rows + 1) + z, c = d + 1;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }
        groundMesh = new Mesh { name = "Initial outdoor snow blanket", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        groundMesh.SetVertices(vertices);
        groundMesh.SetColors(colors);
        groundMesh.SetTriangles(triangles, 0);
        groundMesh.RecalculateNormals();
        groundMesh.RecalculateBounds();
        var blanket = new GameObject("Ground snow - present from start", typeof(MeshFilter), typeof(MeshRenderer));
        // Vertices are in world coordinates. Preserve an identity world transform.
        blanket.transform.SetParent(transform, true);
        blanket.GetComponent<MeshFilter>().sharedMesh = groundMesh;
        groundMaterial = new Material(Resources.Load<Shader>("GroundSnow"));
        blanket.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        blanket.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void OnParticleCollision(GameObject other)
    {
        int count = falling.GetCollisionEvents(other, collisions);
        int capacity = maximumSettledFlakes - settled.particleCount;
        for (int i = 0; i < count && capacity > 0; i++)
        {
            var hit = collisions[i];
            // Leave walls clear; flakes settle on ground and horizontal ledges.
            if (Vector3.Dot(hit.normal, Vector3.up) < .85f) continue;
            if (InsideHouse(hit.intersection)) continue;
            var flake = new ParticleSystem.EmitParams
            {
                position = hit.intersection + Vector3.up * .003f,
                velocity = Vector3.zero,
                startSize = flakeSize,
                startLifetime = float.MaxValue,
                rotation = Random.Range(0f, 360f)
            };
            settled.Emit(flake, 1);
            capacity--;
        }
    }

    private bool InsideHouse(Vector3 point)
    {
        if (!hasHouseBounds || point.y > houseBounds.max.y ||
            point.x < houseBounds.min.x || point.x > houseBounds.max.x ||
            point.z < houseBounds.min.z || point.z > houseBounds.max.z) return false;

        // The house model includes paths and gardens. Its overall bounds are
        // only a broad-phase check, never an indoor exclusion volume.
        const float cellSize = .25f;
        var cell = new Vector2Int(Mathf.FloorToInt(point.x / cellSize), Mathf.FloorToInt(point.z / cellSize));
        if (!surfaceHeights.TryGetValue(cell, out float surfaceY))
        {
            float top = Mathf.Max(houseBounds.max.y, transform.position.y) + 5f;
            var origin = new Vector3((cell.x + .5f) * cellSize, top, (cell.y + .5f) * cellSize);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, surfaceHits,
                top - houseBounds.min.y + 100f, ~0, QueryTriggerInteraction.Ignore);
            surfaceY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = surfaceHits[i];
                if (hit.rigidbody != null || hit.collider is CharacterController) continue;
                surfaceY = Mathf.Max(surfaceY, hit.point.y);
            }
            surfaceHeights[cell] = surfaceY;
        }
        // Only remove flakes below a real roof/surface. Open-air paths and
        // lawns now receive snow, as do roof tops, without snow leaking inside.
        return point.y < surfaceY - .08f;
    }

    private void LateUpdate()
    {
        if (!hasHouseBounds) return;
        int maximum = falling.main.maxParticles;
        if (particles == null || particles.Length < maximum) particles = new ParticleSystem.Particle[maximum];
        int count = falling.GetParticles(particles);
        var main = falling.main;
        Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : transform;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            Vector3 world = main.simulationSpace == ParticleSystemSimulationSpace.World
                ? particles[i].position : space.TransformPoint(particles[i].position);
            if (!InsideHouse(world)) continue;
            particles[i].remainingLifetime = -1f;
            changed = true;
        }
        if (changed) falling.SetParticles(particles, count);
    }

    private void OnDestroy()
    {
        if (settledMaterial != null) Destroy(settledMaterial);
        if (groundMaterial != null) Destroy(groundMaterial);
        if (groundMesh != null) Destroy(groundMesh);
    }
}
