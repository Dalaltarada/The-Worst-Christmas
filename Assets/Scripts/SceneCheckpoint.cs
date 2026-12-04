using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fungus;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Opt in only durable gameplay fields; references use scene IDs, never Unity instance IDs.
[AttributeUsage(AttributeTargets.Class)]
public sealed class CheckpointStateAttribute : Attribute
{
    public readonly string[] Fields;
    public CheckpointStateAttribute(params string[] fields) { Fields = fields; }
}

public interface ICheckpointParticipant
{
    bool CanSaveCheckpoint { get; }
    void OnCheckpointRestored();
}

public sealed class SceneCheckpoint
{
    [Serializable] public sealed class Data
    {
        public List<ObjectState> objects = new List<ObjectState>();
        public List<ComponentState> components = new List<ComponentState>();
        public List<Value> environment = new List<Value>();
        public float[] ambientProbe;
    }
    [Serializable] public sealed class ObjectState
    {
        public string id, parent;
        public bool destroyed, active, worldSpace;
        public Vector3 position, scale;
        public Quaternion rotation;
    }
    [Serializable] public sealed class ComponentState
    {
        public string id;
        public List<Value> values = new List<Value>();
        public bool playing;
        public float audioTime;
        public int[] animationStates;
        public float[] animationTimes;
        public List<Value> animationParameters;
    }
    [Serializable] public sealed class Value
    {
        public string name, text;
        public bool boolean;
        public long integer;
        public float number;
        public Vector4 vector;
        public Vector3[] points;
    }
    private sealed class Entry
    {
        public GameObject target;
        public bool alwaysCapture;
        public ObjectState initial;
    }
    private sealed class Binding
    {
        public string name;
        public Type type;
        public FieldInfo field;
        public PropertyInfo property;
        public object Read(object target) => field != null ? field.GetValue(target) : property.GetValue(target, null);
        public void Write(object target, object value)
        {
            if (field != null) field.SetValue(target, value);
            else property.SetValue(target, value, null);
        }
    }
    private readonly Dictionary<string, Object> byId = new Dictionary<string, Object>();
    private readonly Dictionary<Object, string> ids = new Dictionary<Object, string>();
    private readonly List<Entry> entries = new List<Entry>();
    private readonly Dictionary<string, Component> components = new Dictionary<string, Component>();
    private readonly Dictionary<Type, List<Binding>> bindings = new Dictionary<Type, List<Binding>>();
    private readonly Dictionary<string, Object> assets = new Dictionary<string, Object>();
    private readonly HashSet<Transform> transientUI = new HashSet<Transform>();
    private readonly Dictionary<Component, bool> initialEnabled = new Dictionary<Component, bool>();
    private readonly List<GameObject> dynamicComponentHosts = new List<GameObject>();
    private bool registeredComponents;
    public readonly Scene Scene;
    public IEnumerable<Component> Components => components.Values.Where(c => c != null);
    private static readonly string[] EnvironmentFields = {
        "ambientMode", "ambientIntensity", "ambientLight", "ambientSkyColor", "ambientEquatorColor",
        "ambientGroundColor", "reflectionIntensity", "fog", "fogMode", "fogColor", "fogDensity",
        "fogStartDistance", "fogEndDistance", "skybox", "subtractiveShadowColor", "defaultReflectionMode", "customReflection", "sun" };

    public SceneCheckpoint(Scene scene)
    {
        Scene = scene;
        var roots = scene.GetRootGameObjects();
        foreach (var menu in roots.SelectMany(g => g.GetComponentsInChildren<PauseMenu>(true)))
        {
            foreach (string name in new[] { "saveNotice", "overlay" })
            {
                var ui = Member(typeof(PauseMenu), name).Read(menu) as GameObject;
                if (ui != null) transientUI.Add(ui.transform);
            }
        }
        // Canvas layouts are computed for the current display. Loading a saved
        // local position back into an anchored RectTransform can move it off-screen.
        foreach (var dialog in roots.SelectMany(g => g.GetComponentsInChildren<SayDialog>(true)))
            transientUI.Add(dialog.transform);
        foreach (var face in roots.SelectMany(g => g.GetComponentsInChildren<FaceMonsterEncounter>(true)))
            if (face.ChargePanel != null) transientUI.Add(face.ChargePanel.transform);

        RegisterChildren(roots.Select(g => g.transform), "");
        RefreshComponents();
        foreach (var entry in entries) entry.initial = CaptureObject(entry.target);
        foreach (var renderer in Components.OfType<Renderer>()) initialEnabled[renderer] = renderer.enabled;
    }

    // Ordinals count only equally named siblings, so unrelated additions don't invalidate saves.
    private void RegisterChildren(IEnumerable<Transform> children, string parent)
    {
        var counts = new Dictionary<string, int>();
        foreach (var child in children)
        {
            int ordinal; counts.TryGetValue(child.name, out ordinal); counts[child.name] = ordinal + 1;
            if (transientUI.Contains(child)) continue;
            string id = parent + "/" + Uri.EscapeDataString(child.name) + "[" + ordinal + "]";
            Register(child.gameObject, id);
            entries.Add(new Entry { target = child.gameObject, alwaysCapture = child.parent == null ||
                child.GetComponent<Light>() != null || child.GetComponent<Camera>() != null ||
                child.GetComponent<UnityStandardAssets.Characters.FirstPerson.FirstPersonController>() != null });
            RegisterChildren(child.Cast<Transform>(), id);
        }
    }

    private void Register(Object target, string id) { ids[target] = id; byId[id] = target; }
    public string Id(Object target) => target != null && ids.TryGetValue(target, out var id) ? id : null;
    public T Resolve<T>(string id) where T : Object => !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var target) ? target as T : null;

    public void RefreshComponents(bool discoverAll = false)
    {
        if (!registeredComponents || discoverAll)
        {
            dynamicComponentHosts.Clear();
            foreach (var entry in entries)
            {
                if (entry.target == null) continue;
                RegisterComponents(entry.target, ids[entry.target], true);
            }
            registeredComponents = true;
        }
        else foreach (var target in dynamicComponentHosts)
            if (target != null) RegisterComponents(target, ids[target]);
        // Fungus creates its persistent music player at runtime, outside the gameplay scene.
        var music = Object.FindObjectOfType<MusicManager>();
        if (music != null) RegisterComponents(music.gameObject, "$music");
        foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>()) RegisterAsset(clip);
        foreach (var material in Resources.FindObjectsOfTypeAll<Material>()) RegisterAsset(material);
        foreach (var cubemap in Resources.FindObjectsOfTypeAll<Cubemap>()) RegisterAsset(cubemap);
    }

    private void RegisterComponents(GameObject target, string id, bool initial = false)
    {
        var counts = new Dictionary<Type, int>();
        bool dynamic = false;
        foreach (var component in target.GetComponents<Component>())
        {
            if (component == null) continue;
            Type type = component.GetType();
            dynamic |= component is MonoBehaviour || component is Animator || component is AudioSource || component is Rigidbody;
            int ordinal; counts.TryGetValue(type, out ordinal); counts[type] = ordinal + 1;
            string key = id + ":" + type.FullName + "[" + ordinal + "]";
            Register(component, key);
            if (GetBindings(type).Count > 0 || component is Animator || component is AudioSource)
                components[key] = component;
        }
        if (initial && dynamic) dynamicComponentHosts.Add(target);
    }

    private string RegisterAsset(Object asset)
    {
        if (asset == null) return null;
        string key = "$asset/" + asset.GetType().FullName + "/" + asset.name;
        assets[key] = asset;
        return key;
    }

    private static Binding Member(Type type, string name)
    {
        for (Type search = type; search != null; search = search.BaseType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var field = search.GetField(name, flags) ?? search.GetField("<" + name + ">k__BackingField", flags);
            if (field != null) return new Binding { name = name, type = field.FieldType, field = field };
            var prop = search.GetProperty(name, flags);
            if (prop != null && prop.CanRead && prop.CanWrite) return new Binding { name = name, type = prop.PropertyType, property = prop };
        }
        throw new InvalidOperationException("Checkpoint field not found: " + type.Name + "." + name);
    }

    private List<Binding> GetBindings(Type type)
    {
        if (bindings.TryGetValue(type, out var found)) return found;
        var names = new List<string>();
        if (typeof(Behaviour).IsAssignableFrom(type) || typeof(Renderer).IsAssignableFrom(type) || typeof(Collider).IsAssignableFrom(type)) names.Add("enabled");
        var state = (CheckpointStateAttribute)Attribute.GetCustomAttribute(type, typeof(CheckpointStateAttribute));
        if (state != null) names.AddRange(state.Fields);
        if (typeof(Light).IsAssignableFrom(type)) names.AddRange(new[] { "intensity", "range", "color", "spotAngle", "innerSpotAngle", "shadows", "shadowStrength", "colorTemperature", "useColorTemperature", "cullingMask", "bounceIntensity", "renderMode" });
        if (typeof(Camera).IsAssignableFrom(type)) names.AddRange(new[] { "fieldOfView", "backgroundColor", "clearFlags", "nearClipPlane", "farClipPlane" });
        if (typeof(Collider).IsAssignableFrom(type)) names.Add("isTrigger");
        if (typeof(CharacterController).IsAssignableFrom(type)) names.AddRange(new[] { "height", "center" });
        if (typeof(Rigidbody).IsAssignableFrom(type)) names.AddRange(new[] { "isKinematic", "useGravity", "constraints", "velocity", "angularVelocity" });
        if (typeof(AudioSource).IsAssignableFrom(type)) names.AddRange(new[] { "clip", "volume", "pitch", "loop", "mute" });
        if (typeof(Text).IsAssignableFrom(type)) names.Add("text");
        if (typeof(Animator).IsAssignableFrom(type)) names.AddRange(new[] { "speed", "applyRootMotion" });
        if (typeof(Block).IsAssignableFrom(type) || typeof(Say).IsAssignableFrom(type)) names.Add("executionCount");
        if (typeof(Variable).IsAssignableFrom(type)) names.Add("Value");
        if (type.Name == "GlobalFog") names.AddRange(new[] { "distanceFog", "heightFog", "height", "heightDensity", "startDistance" });
        found = names.Distinct().Select(n => Member(type, n)).ToList();
        bindings[type] = found;
        return found;
    }

    private Value Encode(string name, object value, Type type)
    {
        var result = new Value { name = name };
        if (typeof(Object).IsAssignableFrom(type))
        {
            var obj = value as Object;
            result.text = Id(obj) ?? RegisterAsset(obj);
        }
        else if (type == typeof(bool)) result.boolean = (bool)value;
        else if (type.IsEnum || type == typeof(int) || type == typeof(long)) result.integer = Convert.ToInt64(value);
        else if (type == typeof(float)) result.number = (float)value;
        else if (type == typeof(string)) result.text = (string)value;
        else if (type == typeof(Vector3)) result.vector = (Vector3)value;
        else if (type == typeof(Vector2)) result.vector = (Vector2)value;
        else if (type == typeof(Vector4)) result.vector = (Vector4)value;
        else if (type == typeof(Color)) result.vector = (Color)value;
        else if (type == typeof(Quaternion)) { var q = (Quaternion)value; result.vector = new Vector4(q.x, q.y, q.z, q.w); }
        else if (type == typeof(Queue<Vector3>)) result.points = ((Queue<Vector3>)value).ToArray();
        else throw new InvalidOperationException("Unsupported checkpoint type: " + type);
        return result;
    }

    private object Decode(Value value, Type type)
    {
        if (typeof(Object).IsAssignableFrom(type))
        {
            if (string.IsNullOrEmpty(value.text)) return null;
            return byId.TryGetValue(value.text, out var obj) ? obj : assets.TryGetValue(value.text, out obj) ? obj : null;
        }
        if (type == typeof(bool)) return value.boolean;
        if (type.IsEnum) return Enum.ToObject(type, value.integer);
        if (type == typeof(int)) return (int)value.integer;
        if (type == typeof(long)) return value.integer;
        if (type == typeof(float)) return value.number;
        if (type == typeof(string)) return value.text;
        if (type == typeof(Vector3)) return (Vector3)value.vector;
        if (type == typeof(Vector2)) return (Vector2)value.vector;
        if (type == typeof(Vector4)) return value.vector;
        if (type == typeof(Color)) return (Color)value.vector;
        if (type == typeof(Quaternion)) return new Quaternion(value.vector.x, value.vector.y, value.vector.z, value.vector.w);
        if (type == typeof(Queue<Vector3>)) return new Queue<Vector3>(value.points ?? new Vector3[0]);
        throw new InvalidOperationException("Unsupported checkpoint type: " + type);
    }

    private ObjectState CaptureObject(GameObject target)
    {
        var t = target.transform;
        bool world = t.parent != null && Id(t.parent.gameObject) == null;
        return new ObjectState { id = Id(target), active = target.activeSelf, parent = t.parent == null ? null : Id(t.parent.gameObject),
            worldSpace = world, position = world ? t.position : t.localPosition, rotation = world ? t.rotation : t.localRotation, scale = world ? t.lossyScale : t.localScale };
    }

    public Data Capture()
    {
        var result = new Data();
        foreach (var entry in entries)
        {
            if (entry.target == null) { result.objects.Add(new ObjectState { id = entry.initial.id, destroyed = true }); continue; }
            var current = CaptureObject(entry.target);
            var initial = entry.initial;
            if (entry.alwaysCapture || current.active != initial.active || current.parent != initial.parent || current.worldSpace ||
                current.position != initial.position || current.rotation != initial.rotation || current.scale != initial.scale)
                result.objects.Add(current);
        }
        foreach (var pair in components)
        {
            var component = pair.Value;
            if (component == null) continue;
            // Thousands of static pillows never change renderer state. Their authored
            // materials/instancing/occlusion remain in the scene, not in every save.
            if (component is Renderer unchanged && initialEnabled.TryGetValue(component, out var original) && unchanged.enabled == original) continue;
            var audio = component as AudioSource;
            if (audio != null && !audio.loop && !pair.Key.StartsWith("$music")) continue; // Never replay a one-shot scare.
            var data = new ComponentState { id = pair.Key };
            foreach (var binding in GetBindings(component.GetType())) data.values.Add(Encode(binding.name, binding.Read(component), binding.type));
            if (audio != null) { data.playing = audio.isPlaying; data.audioTime = audio.time; }
            var animator = component as Animator;
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null && animator.isInitialized)
            {
                data.animationStates = new int[animator.layerCount]; data.animationTimes = new float[animator.layerCount];
                for (int i = 0; i < animator.layerCount; i++) { var s = animator.GetCurrentAnimatorStateInfo(i); data.animationStates[i] = s.fullPathHash; data.animationTimes[i] = s.normalizedTime; }
                data.animationParameters = new List<Value>();
                foreach (var p in animator.parameters)
                {
                    if (p.type == AnimatorControllerParameterType.Trigger) continue;
                    data.animationParameters.Add(new Value { name = p.name, integer = p.type == AnimatorControllerParameterType.Int ? animator.GetInteger(p.nameHash) : 0,
                        boolean = p.type == AnimatorControllerParameterType.Bool && animator.GetBool(p.nameHash), number = p.type == AnimatorControllerParameterType.Float ? animator.GetFloat(p.nameHash) : 0 });
                }
            }
            result.components.Add(data);
        }
        foreach (string name in EnvironmentFields) { var binding = Member(typeof(RenderSettings), name); result.environment.Add(Encode(name, binding.Read(null), binding.type)); }
        result.ambientProbe = new float[27];
        var probe = RenderSettings.ambientProbe;
        for (int channel = 0; channel < 3; channel++)
            for (int coefficient = 0; coefficient < 9; coefficient++) result.ambientProbe[channel * 9 + coefficient] = probe[channel, coefficient];
        return result;
    }

    public void PrepareRestore(Data data)
    {
        // Restore Fungus counters before enabling scene objects / their Start handlers.
        foreach (var saved in data.components)
        {
            var component = Resolve<Component>(saved.id);
            if (component is Block || component is Say || component is Variable) ApplyValues(component, saved, false);
        }
        foreach (var handler in Components.OfType<GameStarted>())
            if (handler.ParentBlock != null && handler.ParentBlock.GetExecutionCount() > 0) { handler.StopAllCoroutines(); handler.enabled = false; }
        ApplyObjects(data, false);
    }

    public void Restore(Data data)
    {
        if (data.components.Any(c => c.id.StartsWith("$music"))) { var manager = FungusManager.Instance; }
        RefreshComponents(true); // Components created in Start now exist (ending present, music, etc.).
        ApplyObjects(data, true);
        foreach (var saved in data.components)
        {
            var component = Resolve<Component>(saved.id);
            if (component == null) continue;
            ApplyValues(component, saved, true);
            var animator = component as Animator;
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null && saved.animationStates != null)
            {
                foreach (var p in animator.parameters)
                {
                    var v = saved.animationParameters?.Find(x => x.name == p.name);
                    if (v == null) continue;
                    if (p.type == AnimatorControllerParameterType.Bool) animator.SetBool(p.nameHash, v.boolean);
                    else if (p.type == AnimatorControllerParameterType.Int) animator.SetInteger(p.nameHash, (int)v.integer);
                    else if (p.type == AnimatorControllerParameterType.Float) animator.SetFloat(p.nameHash, v.number);
                }
                for (int i = 0; i < saved.animationStates.Length && i < animator.layerCount; i++)
                    if (animator.HasState(i, saved.animationStates[i])) animator.Play(saved.animationStates[i], i, saved.animationTimes[i]);
                animator.Update(0);
            }
            var audio = component as AudioSource;
            if (audio != null)
            {
                audio.Stop();
                if (saved.playing && audio.clip != null && audio.isActiveAndEnabled)
                { audio.time = Mathf.Clamp(saved.audioTime, 0, Mathf.Max(0, audio.clip.length - .02f)); audio.Play(); }
            }
        }
        foreach (var value in data.environment) { var binding = Member(typeof(RenderSettings), value.name); binding.Write(null, Decode(value, binding.type)); }
        if (data.ambientProbe != null && data.ambientProbe.Length == 27)
        {
            var probe = new UnityEngine.Rendering.SphericalHarmonicsL2();
            for (int channel = 0; channel < 3; channel++)
                for (int coefficient = 0; coefficient < 9; coefficient++) probe[channel, coefficient] = data.ambientProbe[channel * 9 + coefficient];
            RenderSettings.ambientProbe = probe;
        }
        Physics.SyncTransforms();
    }

    private void ApplyValues(Component component, ComponentState data, bool enabledState)
    {
        foreach (var binding in GetBindings(component.GetType()))
        {
            // Startup-only shortcuts must stay suppressed after restoration. Re-enabling
            // one here schedules its first Start for the following frame, after IsRestoring
            // clears, and would teleport the player / apply night lighting a second time.
            if (binding.name == "enabled" && (!enabledState || component is GameStarted || component is MazeTestingCheckpoint)) continue;
            var value = data.values.Find(v => v.name == binding.name);
            if (value == null) continue;
            if (binding.type == typeof(Queue<Vector3>))
            {
                var queue = (Queue<Vector3>)binding.Read(component); queue.Clear();
                foreach (var point in value.points ?? new Vector3[0]) queue.Enqueue(point);
            }
            else binding.Write(component, Decode(value, binding.type));
        }
    }

    private void ApplyObjects(Data data, bool transforms)
    {
        // Parenting first, activation second: held items can live under a now-hidden house.
        foreach (var saved in data.objects)
        {
            var target = Resolve<GameObject>(saved.id);
            if (target == null || saved.destroyed) continue;
            var parent = Resolve<GameObject>(saved.parent);
            target.transform.SetParent(parent != null ? parent.transform : null, true);
            if (!transforms) continue;
            if (saved.worldSpace) target.transform.SetPositionAndRotation(saved.position, saved.rotation);
            else { target.transform.localPosition = saved.position; target.transform.localRotation = saved.rotation; }
            target.transform.localScale = saved.scale;
        }
        foreach (var saved in data.objects)
        {
            var target = Resolve<GameObject>(saved.id);
            if (target == null) continue;
            target.SetActive(!saved.destroyed && saved.active);
            if (transforms && saved.destroyed) Object.Destroy(target);
        }
    }
}
