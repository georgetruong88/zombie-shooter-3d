using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ZombieShooter
{
    /// <summary>
    /// Loads the imported glTF models from Assets/Resources/Models and places them in the world at a
    /// sensible size: every model comes with a different unit scale and pivot, so we measure its
    /// renderer bounds and re-centre / re-scale it under a clean parent.
    /// </summary>
    public static class Models
    {
        static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();

        public static GameObject Prefab(string path)
        {
            if (!Prefabs.TryGetValue(path, out var p))
            {
                p = Resources.Load<GameObject>("Models/" + path);
                if (p == null) Debug.LogWarning("[Models] missing Models/" + path);
                Prefabs[path] = p;
            }
            return p;
        }

        /// <summary>All animation clips imported with a model, keyed by short name ("Armature|Walk" -> "Walk").</summary>
        public static Dictionary<string, AnimationClip> Clips(string path)
        {
            var map = new Dictionary<string, AnimationClip>();
            foreach (var c in Resources.LoadAll<AnimationClip>("Models/" + path))
            {
                string n = c.name;
                int bar = n.LastIndexOf('|');
                if (bar >= 0) n = n.Substring(bar + 1);
                map[n] = c;
            }
            return map;
        }

        /// <summary>World-space bounds of every renderer under a transform.</summary>
        public static Bounds RendererBounds(Transform t)
        {
            var rends = t.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b;
        }

        /// <summary>
        /// Instantiates a static prop so its bottom-centre sits on <paramref name="pos"/>.
        /// <paramref name="fit"/> scales the largest horizontal dimension (or height when <paramref name="fitHeight"/>) to that size in metres.
        /// Adds a box collider around it unless <paramref name="collider"/> is false.
        /// </summary>
        public static GameObject Prop(string path, Transform parent, Vector3 pos, float yaw, float fit = 0f,
                                      bool fitHeight = false, bool collider = true, bool castShadows = true)
        {
            var prefab = Prefab(path);
            var root = new GameObject(System.IO.Path.GetFileName(path));
            root.transform.SetParent(parent, false);
            if (prefab == null) return root;

            var model = Object.Instantiate(prefab, root.transform);
            model.name = "Model";
            var b = RendererBounds(model.transform);
            if (fit > 0f)
            {
                float current = fitHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
                if (current > 0.0001f) model.transform.localScale *= fit / current;
                b = RendererBounds(model.transform);
            }
            // Move the model so the bounds' bottom-centre is at the root's origin.
            model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            if (collider)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0, b.size.y / 2f, 0);
                box.size = b.size;
            }
            if (!castShadows)
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            return root;
        }

        /// <summary>Finds a descendant with exactly this name.</summary>
        public static Transform FindExact(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindExact(t.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>Finds a descendant whose name contains <paramref name="part"/> (case-insensitive).</summary>
        public static Transform FindDeep(Transform t, string part)
        {
            if (t.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), part);
                if (r != null) return r;
            }
            return null;
        }
    }

    /// <summary>
    /// Minimal animation player on the Playables API: plays generic clips on an Animator without an
    /// AnimatorController, with cross-fading between two mixer slots. One-shot clips hold their last frame.
    /// </summary>
    public class ModelAnimator
    {
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        AnimationClipPlayable _a, _b;          // _a = current, _b = previous (fading out)
        float _fade, _fadeTime;
        bool _loop;
        public AnimationClip Current { get; private set; }
        public float Speed { get; set; } = 1f;

        public ModelAnimator(Animator animator, string name)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            _graph = PlayableGraph.Create(name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(_graph, "Anim", animator);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            output.SetSourcePlayable(_mixer);
            _graph.Play();
        }

        /// <summary>Cross-fades to <paramref name="clip"/>. Replaying the current clip only updates its loop mode.</summary>
        public void Play(AnimationClip clip, float fade = 0.2f, bool loop = true, float startTime = 0f)
        {
            if (clip == null || !_graph.IsValid()) return;
            if (clip == Current && loop) { _loop = true; return; }

            // Drop the oldest clip, shift current -> previous, put the new clip in slot 0.
            if (_b.IsValid()) { _graph.Disconnect(_mixer, 1); _b.Destroy(); }
            if (_a.IsValid()) { _graph.Disconnect(_mixer, 0); _b = _a; _graph.Connect(_b, 0, _mixer, 1); }
            _a = AnimationClipPlayable.Create(_graph, clip);
            _a.SetTime(startTime);
            _a.SetApplyFootIK(false);
            _graph.Connect(_a, 0, _mixer, 0);
            Current = clip;
            _loop = loop;
            _fadeTime = Mathf.Max(0.0001f, fade);
            _fade = _b.IsValid() ? 0f : 1f;
            Apply();
        }

        /// <summary>Normalised progress of the current clip (0..1, can exceed 1 for looping clips).</summary>
        public float Progress => _a.IsValid() && Current != null && Current.length > 0 ? (float)_a.GetTime() / Current.length : 0f;

        /// <summary>Advance fades and hold one-shot clips on their last frame. Call every frame.</summary>
        public void Update(float dt)
        {
            if (!_graph.IsValid() || !_a.IsValid()) return;
            _a.SetSpeed(Speed);
            if (_loop && Current != null && Current.length > 0f && !Current.isLooping && _a.GetTime() >= Current.length)
                _a.SetTime(_a.GetTime() % Current.length);   // clips imported without Loop Time would otherwise freeze
            if (!_loop && Current != null && _a.GetTime() >= Current.length - 0.02f)
            {
                _a.SetTime(Current.length - 0.02f);
                _a.SetSpeed(0);
            }
            if (_fade < 1f) { _fade = Mathf.Min(1f, _fade + dt / _fadeTime); Apply(); }
        }

        /// <summary>Forces an immediate pose evaluation (used for measuring the model before the first frame).</summary>
        public void Evaluate() { if (_graph.IsValid()) _graph.Evaluate(0f); }

        void Apply()
        {
            _mixer.SetInputWeight(0, _fade);
            _mixer.SetInputWeight(1, _b.IsValid() ? 1f - _fade : 0f);
        }

        public void Destroy() { if (_graph.IsValid()) _graph.Destroy(); }
    }
}
