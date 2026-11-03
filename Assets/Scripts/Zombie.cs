using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZombieShooter
{
    public enum ZombieKind { Walker, Runner, Crawler, Brute, Boss }
    public enum ZombieAge { Adult, Young, Old }

    /// <summary>
    /// A rigged, animated zombie (glTF models in Resources/Models/Zombies). Rises out of the ground,
    /// shambles, sprints or crawls toward the player with obstacle avoidance and crowd separation,
    /// telegraphs its attack with a real attack animation, flinches when shot, and plays a death animation.
    /// Body hits use the CharacterController capsule; headshots use a sphere glued to the head bone.
    ///
    /// Bodies: the office-worker zombie (walker, crawler, brute, boss - with tints and two walk styles),
    /// the slim Quaternius runner, nine turned civilians (men and women: businessman, workers, casual, dresses,
    /// a hoodie teen) in teen / adult / elderly variants with a procedural zombie posture, and
    /// "The Butcher" boss (a giant crimson walker with glowing eyes and a red aura).
    /// </summary>
    public class Zombie : MonoBehaviour
    {
        public static readonly List<Zombie> Alive = new List<Zombie>();

        public ZombieKind Kind { get; private set; }
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public bool IsDead { get; private set; }
        /// <summary>Bestiary/showcase zombie: animates in place, no AI, not counted as alive.</summary>
        public bool Display { get; private set; }
        public bool Enraged { get; private set; }
        public ZombieAge Age { get; private set; }
        /// <summary>HUD/bestiary label, e.g. "WALKER · ELDERLY WOMAN".</summary>
        public string Label { get; private set; }
        public string Description => Age == ZombieAge.Young ? "Teen: smaller, quicker, weaker"
                                   : Age == ZombieAge.Old ? "Elderly: stooped and slow"
                                   : DescriptionOf(Kind);

        /// <summary>A turned civilian body. Human = the female pack (HumanArmature, Female_* clips).</summary>
        public class Civilian
        {
            public string Path, Who;
            public bool Female, Human;
        }

        public static readonly Civilian[] Civilians =
        {
            new Civilian { Path = "Zombies/civ_businessman", Who = "BUSINESSMAN" },
            new Civilian { Path = "Zombies/civ_casual_m", Who = "MAN" },
            new Civilian { Path = "Zombies/civ_worker_m", Who = "CONSTRUCTION WORKER" },
            new Civilian { Path = "Zombies/civ_hoodie", Who = "BOY" },
            new Civilian { Path = "Zombies/civ_dress_f", Who = "WOMAN", Female = true },
            new Civilian { Path = "Zombies/civ_casual_f", Who = "GIRL", Female = true },
            new Civilian { Path = "Zombies/civ_worker_f", Who = "WORKER", Female = true },
            new Civilian { Path = "Zombies/civ_casual2_f", Who = "WOMAN", Female = true, Human = true },
            new Civilian { Path = "Zombies/civ_reddress_f", Who = "WOMAN", Female = true, Human = true },
        };

        Civilian _civ;
        ZombieRoster.Body _stock;   // Asset Store humanoid body (realistic zombies, city people incl. kids/elderly)
        float _voicePitch = 1f, _hunch;
        Transform _upperL, _upperR, _lowerL, _lowerR, _abdomen, _neck;
        float _poseWeight, _headTilt;

        public static string NameOf(ZombieKind k) => k switch
        {
            ZombieKind.Runner => "RUNNER",
            ZombieKind.Crawler => "CRAWLER",
            ZombieKind.Brute => "BRUTE",
            ZombieKind.Boss => "THE BUTCHER",
            _ => "WALKER",
        };

        public static string DescriptionOf(ZombieKind k) => k switch
        {
            ZombieKind.Runner => "Fast and fragile. Wave 2+",
            ZombieKind.Crawler => "Low, quick, bites ankles. Hard to hit. Wave 3+",
            ZombieKind.Brute => "Huge, slow, hits hard. Wave 4+",
            ZombieKind.Boss => "Every 5th wave. Glowing red eyes. Enrages at half health",
            _ => "Slow, but there are many",
        };

        const float BaseHeight = 1.8f;   // metres, before the per-kind scale
        const string WalkerPath = "Zombies/zombie_walker";

        CharacterController _cc;
        SphereCollider _headCol;
        Transform _model, _headBone;
        ModelAnimator _anim;
        Dictionary<string, AnimationClip> _clips;
        AnimationClip _move, _attack, _hit, _death, _idle;
        Renderer[] _renderers;
        MaterialPropertyBlock _mpb;
        Color _tint = Color.white;
        AudioSource _voice;
        AudioLowPassFilter _lowPass;
        Material _bloodMat;
        Light _auraLight;
        Quaternion _deathStart;

        float _speed, _damage, _scale, _attackRange, _nominalAnimSpeed, _attackDuration;
        Transform _hipsLock;      // root-motion walks (office zombie): hips pinned forward/back so the body doesn't slide and snap
        Vector3 _hipsRest;
        Transform _stabHips, _stabSpine, _stabChest;
        bool _walking;
        NavMeshPath _path;        // route to the player around cover (recomputed every ~0.5 s)
        int _corner = -1;
        float _repathT;   // locomotion state with hysteresis (no idle/walk flicker near zero speed)   // torso stabiliser: counter-rolls the spine on lurching walks
        Transform[] _postureBones; // civilian posture bones; their animated pose is restored each frame so the offsets never accumulate
        Quaternion[] _postureRest;
        float _attackCd, _attackT = -1f, _flinchT, _flashT, _vy, _rise, _deathT, _groanT, _curSpeed, _stepDist;
        bool _hitPending;
        Vector3 _moveDir, _knock, _riseFrom;

        /// <summary>Creates a zombie of <paramref name="kind"/> with stats scaled by <paramref name="wave"/>.</summary>
        /// <param name="civilian">-2 = random body, -1 = office zombie, 0.. = index into <see cref="Civilians"/>.</param>
        /// <param name="age">null = random (walkers/runners only).</param>
        public static Zombie Spawn(ZombieKind kind, Vector3 feetPos, int wave, Transform parent, bool display = false,
                                   int civilian = -2, ZombieAge? age = null, int stock = -2)
        {
            var go = new GameObject(kind + " Zombie");
            go.transform.SetParent(parent);
            go.transform.position = feetPos;
            var z = go.AddComponent<Zombie>();
            z.Display = display;
            z.ChooseBody(kind, civilian, age, stock);
            z.Setup(kind, wave);
            return z;
        }

        /// <summary>Walkers: 70% turned civilians; runners: 45% sprinting teens. Ages: 20% young, 20% elderly.</summary>
        void ChooseBody(ZombieKind kind, int civilian, ZombieAge? age, int stock = -2)
        {
            // Asset Store humanoid bodies (if imported): most walkers and runners, all brutes.
            var roster = ZombieRoster.Instance;
            if (roster != null && stock == -2 && civilian == -2)
            {
                float p = kind == ZombieKind.Walker ? 0.75f : kind == ZombieKind.Runner ? 0.6f : kind == ZombieKind.Brute ? 1f : 0f;
                if (Random.value < p)
                {
                    // Brutes are the big realistic zombies only (no children or city people).
                    var pool = System.Array.FindAll(roster.Bodies, b => kind != ZombieKind.Brute || !b.Civilian);
                    stock = System.Array.IndexOf(roster.Bodies, pool[Random.Range(0, pool.Length)]);
                }
            }
            if (roster != null && stock >= 0 && stock < roster.Bodies.Length)
            {
                _stock = roster.Bodies[stock];
                if (_stock.Age != ZombieAge.Adult) Age = _stock.Age;
                else
                {
                    float r = Random.value;
                    Age = age ?? (kind == ZombieKind.Walker && _stock.Civilian && r < 0.15f ? ZombieAge.Old : ZombieAge.Adult);
                }
                string body = _stock.Name;
                if (_stock.Age == ZombieAge.Adult && Age == ZombieAge.Old) body = "ELDERLY " + (_stock.Female ? "WOMAN" : "MAN");
                Label = NameOf(kind) + (kind <= ZombieKind.Runner || kind == ZombieKind.Brute ? "  ·  " + body : "");
                return;
            }

            if (kind == ZombieKind.Walker)
            {
                if (civilian == -2) civilian = Random.value < 0.7f ? Random.Range(0, Civilians.Length) : -1;
                float r = Random.value;
                Age = age ?? (r < 0.2f ? ZombieAge.Young : r < 0.4f ? ZombieAge.Old : ZombieAge.Adult);
            }
            else if (kind == ZombieKind.Runner)
            {
                if (civilian == -2) civilian = Random.value < 0.45f ? new[] { 3, 5, 1 }[Random.Range(0, 3)] : -1;
                Age = age ?? (civilian >= 0 ? ZombieAge.Young : ZombieAge.Adult);
            }
            else civilian = -1;
            if (civilian >= 0 && civilian < Civilians.Length) _civ = Civilians[civilian];
            if (_civ != null && _civ.Human && kind == ZombieKind.Runner) _civ = Civilians[5];   // female pack has no zombie run feel; use casual girl

            string who = _civ != null ? _civ.Who : kind == ZombieKind.Walker ? "OFFICE WORKER" : "";
            if (_civ != null && Age == ZombieAge.Young) who = _civ.Female ? "TEEN GIRL" : "TEEN BOY";
            else if (Age == ZombieAge.Old) who = "ELDERLY " + (_civ != null && _civ.Female ? "WOMAN" : "MAN");
            Label = NameOf(kind) + (who.Length > 0 && kind <= ZombieKind.Runner ? "  ·  " + who : "");
        }

        void Setup(ZombieKind kind, int wave)
        {
            Kind = kind;
            float w = wave - 1;
            switch (kind)
            {
                case ZombieKind.Runner:
                    _scale = Random.Range(0.92f, 1.0f); MaxHealth = 45 + w * 6; _speed = Mathf.Min(4.3f + w * 0.08f, 5.7f); _damage = 8;
                    break;
                case ZombieKind.Crawler:
                    _scale = Random.Range(0.95f, 1.05f); MaxHealth = 40 + w * 5; _speed = Mathf.Min(2.8f + w * 0.06f, 3.8f); _damage = 7;
                    _tint = new Color(0.85f, 0.78f, 0.75f);
                    break;
                case ZombieKind.Brute:
                    _scale = 1.4f; MaxHealth = 300 + w * 30; _speed = 1.6f + Mathf.Min(w * 0.04f, 0.8f); _damage = 28;
                    _tint = new Color(0.42f, 0.5f, 0.4f);   // bloated, grey-green
                    break;
                case ZombieKind.Boss:
                    _scale = 2.4f; MaxHealth = 800 + w * 45;   // ~7 close shotgun blasts on map 1, ~13 on the rooftop _speed = 2.1f; _damage = 40;
                    _tint = new Color(0.85f, 0.25f, 0.22f);   // flayed crimson
                    break;
                default:
                    _scale = Random.Range(0.94f, 1.07f); MaxHealth = 68 + w * 10; _speed = Mathf.Min(1.9f + w * 0.1f, 3.4f) * Random.Range(0.9f, 1.1f); _damage = 12;
                    _tint = WalkerTints[Random.Range(0, WalkerTints.Length)];
                    break;
            }
            if (_civ != null) _tint = CivilianTints[Random.Range(0, CivilianTints.Length)];
            bool intrinsicAge = _stock != null && _stock.Age != ZombieAge.Adult;   // a real child/elderly model: no extra shrink
            if (_stock != null) _tint = _stock.Civilian ? CivilianTints[Random.Range(0, CivilianTints.Length)]
                                       : kind == ZombieKind.Brute ? new Color(0.62f, 0.68f, 0.6f) : StockTints[Random.Range(0, StockTints.Length)];
            switch (Age)
            {
                case ZombieAge.Young:   // smaller, quicker, weaker, higher voice
                    if (!intrinsicAge) _scale *= 0.82f; _speed *= 1.15f; MaxHealth *= 0.8f; _voicePitch = 1.35f;
                    break;
                case ZombieAge.Old:     // stooped, slow, ashen, deeper voice
                    if (!intrinsicAge) _scale *= 0.95f;
                    _speed *= 0.72f; MaxHealth *= 0.85f; _voicePitch = 0.85f; _hunch = 14f;
                    _tint = Color.Lerp(_tint, new Color(0.72f, 0.72f, 0.7f), 0.6f);
                    break;
            }
            if ((_civ != null && _civ.Female) || (_stock != null && _stock.Female)) _voicePitch *= 1.22f;
            _hunch += _civ != null ? Random.Range(6f, 14f) : 0f;
            _headTilt = Random.Range(-22f, 22f);
            Health = MaxHealth;
            _attackRange = 0.4f + 0.3f * _scale + 0.8f * _scale;   // player radius + body + reach
            transform.localScale = Vector3.one * _scale;
            _bloodMat = Art.Mat(new Color(0.28f, 0.01f, 0.01f), 0.75f);

            BuildModel();
            if (kind == ZombieKind.Boss) BuildBossExtras();
            if (kind == ZombieKind.Walker || kind == ZombieKind.Brute)
            {
                // Shamble at 1.0-1.35x the clip's own pace (faster in later waves), so the stride covers the ground.
                float rate = Random.Range(1.0f, 1.35f) * (1f + Mathf.Min(w * 0.04f, 0.4f));
                if (Age == ZombieAge.Old) rate *= 0.75f; else if (Age == ZombieAge.Young) rate *= 1.15f;
                _speed = Mathf.Clamp(_nominalAnimSpeed * _scale * rate, 0.6f, 2.4f);
            }

            _cc = gameObject.AddComponent<CharacterController>();
            bool low = kind == ZombieKind.Crawler;
            _cc.height = low ? 0.7f : 1.5f;
            _cc.radius = low ? 0.35f : 0.3f;
            _cc.center = new Vector3(0, _cc.height / 2f, 0);
            _cc.stepOffset = 0.3f;
            _cc.minMoveDistance = 0f;
            _cc.enabled = false;   // enabled once fully risen

            _voice = gameObject.AddComponent<AudioSource>();
            _voice.spatialBlend = 1f;
            _voice.rolloffMode = AudioRolloffMode.Logarithmic;
            _voice.minDistance = 2.5f * _scale;
            _voice.maxDistance = 45f;
            _voice.dopplerLevel = 0f;
            _voice.reverbZoneMix = 1f;
            _lowPass = gameObject.AddComponent<AudioLowPassFilter>();   // muffles distant zombies
            _groanT = Random.Range(0.5f, 3f);

            if (Display) { _rise = 1f; return; }

            // Rise out of the ground.
            _riseFrom = transform.position - Vector3.up * 2f * _scale;
            transform.position = _riseFrom;
            _rise = 0f;
            Alive.Add(this);
        }

        // Civilian pallor (multiplied over clothes and skin alike): grey-green, corpse grey, bloodied, bruised.
        static readonly Color[] CivilianTints =
        {
            new Color(0.72f, 0.86f, 0.68f), new Color(0.78f, 0.8f, 0.8f), new Color(0.88f, 0.72f, 0.68f), new Color(0.74f, 0.74f, 0.86f),
        };

        // Realistic zombie textures are already gory; only nudge them (neutral, sickly green, bruised blue, ashen).
        static readonly Color[] StockTints =
        {
            Color.white, Color.white, new Color(0.88f, 0.96f, 0.86f), new Color(0.86f, 0.88f, 0.98f), new Color(0.82f, 0.82f, 0.8f),
        };

        // Skin/clothes variations multiplied over the texture: fresh, rotting green, bloody, drowned blue, jaundiced, ashen.
        static readonly Color[] WalkerTints =
        {
            Color.white, new Color(0.82f, 0.95f, 0.82f), new Color(0.95f, 0.82f, 0.78f),
            new Color(0.78f, 0.82f, 0.95f), new Color(0.92f, 0.9f, 0.72f), new Color(0.7f, 0.7f, 0.7f),
        };

        void BuildModel()
        {
            if (_stock != null) { BuildStockModel(); return; }
            bool runner = Kind == ZombieKind.Runner && _civ == null;
            string path = _civ != null ? _civ.Path : runner ? "Zombies/zombie_runner" : WalkerPath;
            _model = Instantiate(Models.Prefab(path), transform).transform;
            _model.name = "Model";
            _model.localPosition = Vector3.zero;
            _model.localRotation = Quaternion.identity;

            _clips = Models.Clips(path);

            if (_civ != null)
            {
                // Turned civilian: its own human clips, zombified by LateUpdate's posture.
                string pre = _civ.Human ? "Female_" : "";
                bool run = Kind == ZombieKind.Runner;
                _move = Clip(pre + (run ? "Run" : "Walk"));
                _attack = Clip(_civ.Human ? "Female_Punch" : (Random.value < 0.5f ? "Punch_Right" : "Punch_Left"));
                _hit = _civ.Human ? null : Clip("HitRecieve");
                _death = Clip(pre + "Death");
                _idle = Clip(pre + "Idle");
                _nominalAnimSpeed = ClipSpeed(_move);
                _attackDuration = run ? 0.7f : 1.0f;
            }
            else if (runner)
            {
                // Quaternius "Animated Zombie": run / bite / idle (no hit or death clips; death is a procedural topple).
                _move = Clip("ZombieRun"); _attack = Clip("ZombieBite"); _hit = null; _death = null; _idle = Clip("ZombieIdle");
                _nominalAnimSpeed = ClipSpeed(_move);
                _attackDuration = 0.65f;
            }
            else if (Kind == ZombieKind.Crawler)
            {
                _move = Clip("Running_Crawl"); _attack = Clip("Bite_ground"); _hit = Clip("Running_Crawl"); _death = Clip("Die2"); _idle = Clip("Crawl");
                _nominalAnimSpeed = ClipSpeed(_move);
                _attackDuration = 0.9f;
            }
            else
            {
                _move = Clip(Kind == ZombieKind.Walker && Random.value < 0.5f ? "Walk2" : "Walk");
                _attack = Clip(Kind == ZombieKind.Boss || Random.value < 0.25f ? "Headbutt" : "Attack");
                _hit = Clip("Hit_reaction"); _death = Clip(Random.value < 0.5f ? "Die" : "Die2"); _idle = Clip("Idle");
                _nominalAnimSpeed = ClipSpeed(_move);
                _attackDuration = Kind == ZombieKind.Walker ? 1.15f : 1.4f;
            }

            _anim = new ModelAnimator(_model.GetComponentInChildren<Animator>() ?? _model.gameObject.AddComponent<Animator>(), name);
            _anim.Play(Kind == ZombieKind.Crawler ? _move : _idle, 0f);
            _anim.Evaluate();

            // Normalise the height using the top-of-head bone, so every model stands BaseHeight * scale tall.
            // (Crawlers are measured in their standing idle pose before switching to the crawl.)
            if (Kind == ZombieKind.Crawler) { _anim.Play(_clips.TryGetValue("Idle", out var stand) ? stand : _idle, 0f); _anim.Evaluate(); }
            var top = _civ != null ? Models.FindExact(_model, "Head_end")
                : Models.FindDeep(_model, "HeadTop_End") ?? Models.FindDeep(_model, "Head_end") ?? Models.FindDeep(_model, "Head");
            _headBone = _civ != null ? Models.FindExact(_model, "Head") : Models.FindDeep(_model, runner ? "Head" : "mixamorig:Head");
            if (_civ != null)
            {
                _upperL = Models.FindExact(_model, "UpperArm.L"); _upperR = Models.FindExact(_model, "UpperArm.R");
                _lowerL = Models.FindExact(_model, "LowerArm.L"); _lowerR = Models.FindExact(_model, "LowerArm.R");
                _abdomen = Models.FindExact(_model, "Abdomen"); _neck = Models.FindExact(_model, "Neck");
            }
            if (top != null)
            {
                float h = top.position.y - transform.position.y;
                if (h > 0.05f) _model.localScale *= BaseHeight * _scale / h;
            }
            if (Kind == ZombieKind.Crawler) _anim.Play(_move, 0f);
            if (_civ == null && !runner)
            {
                _hipsLock = Models.FindExact(_model, "mixamorig:Hips");
                if (_hipsLock != null) _hipsRest = transform.InverseTransformPoint(_hipsLock.position);
                if (Kind != ZombieKind.Crawler)
                {
                    _stabHips = _hipsLock;
                    _stabSpine = Models.FindExact(_model, "mixamorig:Spine");
                    _stabChest = Models.FindExact(_model, "mixamorig:Spine2");
                }
            }
            if (_civ != null)
            {
                _postureBones = new[] { _abdomen, _neck, _upperL, _upperR, _lowerL, _lowerR };
                _postureRest = new Quaternion[_postureBones.Length];
                for (int i = 0; i < _postureBones.Length; i++) if (_postureBones[i] != null) _postureRest[i] = _postureBones[i].localRotation;
            }

            // Headshot hitbox follows the animated head.
            if (_headBone != null)
            {
                var hb = new GameObject("Head");
                hb.transform.SetParent(_headBone, false);
                float boneScale = Mathf.Max(0.0001f, _headBone.lossyScale.x);
                hb.transform.localPosition = Vector3.up * (0.08f * _scale / boneScale);
                _headCol = hb.AddComponent<SphereCollider>();
                _headCol.radius = 0.15f * _scale / boneScale;
            }

            _renderers = _model.GetComponentsInChildren<Renderer>();
            foreach (var r in _renderers)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = Display;
            }
            _mpb = new MaterialPropertyBlock();
            ApplyTint(_tint);
        }

        /// <summary>
        /// Asset Store humanoid body: the prefab's own Animator/avatar, driven by the shared Humanoid zombie
        /// clips (Kevin Iglesias + Pxltiger) through Mecanim retargeting. Scaled so the head sits at the
        /// right height for its age, with the headshot sphere on the avatar's Head bone.
        /// </summary>
        void BuildStockModel()
        {
            var roster = ZombieRoster.Instance;
            _model = Instantiate(_stock.Prefab, transform).transform;
            _model.name = "Model";
            _model.localPosition = Vector3.zero;
            _model.localRotation = Quaternion.identity;
            // Demo prefabs may carry physics parts; the zombie's own colliders handle hits.
            foreach (var rb in _model.GetComponentsInChildren<Rigidbody>()) Destroy(rb);
            foreach (var col in _model.GetComponentsInChildren<Collider>()) Destroy(col);
            // Demo scripts (e.g. City People's random-clip autoplayer) would fight the zombie animation; keep only eye glow.
            foreach (var mb in _model.GetComponentsInChildren<MonoBehaviour>())
                if (!mb.GetType().Name.Contains("EyesGlow")) DestroyImmediate(mb);

            var animator = _model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = null;   // the Playables graph drives it
            _clips = new Dictionary<string, AnimationClip>();
            bool run = Kind == ZombieKind.Runner;
            var walks = System.Array.FindAll(roster.Walk, c => ClipSpeed(c) >= 0.5f);   // skip the near-stationary shuffles
            var shamble = roster.ShambleMale;   // steadiest gait for every body (the female clips swing the hips 12-24 deg)
            bool steady = !run && shamble != null && shamble.Length > 0 && Random.value < 0.85f;
            _move = run ? ZombieRoster.Pick(roster.Run)
                  : steady ? ZombieRoster.Pick(shamble)
                  : ZombieRoster.Pick(walks.Length > 0 ? walks : roster.Walk);
            _attack = ZombieRoster.Pick(roster.Attack);
            _hit = ZombieRoster.Pick(roster.Hit);
            _death = ZombieRoster.Pick(roster.Death);
            _idle = ZombieRoster.Pick(roster.Idle);
            _nominalAnimSpeed = ClipSpeed(_move);
            _attackDuration = run ? 0.8f : Kind == ZombieKind.Brute ? 1.4f : 1.2f;

            _anim = new ModelAnimator(animator, name);
            _anim.Play(_idle, 0f);
            _anim.Evaluate();

            _headBone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : Models.FindDeep(_model, "Head");
            if (!steady && !run && animator.isHuman)
            {
                _stabHips = animator.GetBoneTransform(HumanBodyBones.Hips);
                _stabSpine = animator.GetBoneTransform(HumanBodyBones.Spine);
                _stabChest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }
            if (steady && animator.isHuman)
            {
                // A calm human walk becomes a zombie shamble: hunched spine, lolling head, arms reaching forward.
                _abdomen = animator.GetBoneTransform(HumanBodyBones.Spine); _neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                _upperL = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm); _upperR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _lowerL = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm); _lowerR = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _postureBones = new[] { _abdomen, _neck, _upperL, _upperR, _lowerL, _lowerR };
                _postureRest = new Quaternion[_postureBones.Length];
                for (int i = 0; i < _postureBones.Length; i++) if (_postureBones[i] != null) _postureRest[i] = _postureBones[i].localRotation;
                _hunch = Mathf.Max(_hunch, Random.Range(8f, 16f));
            }
            if (_headBone != null)
            {
                // The head bone sits ~0.89 of standing height (base of skull).
                float h = _headBone.position.y - transform.position.y;
                if (h > 0.05f) _model.localScale *= 0.89f * BaseHeight * _scale * _stock.Height / h;
                var hb = new GameObject("Head");
                hb.transform.SetParent(_headBone, false);
                float boneScale = Mathf.Max(0.0001f, _headBone.lossyScale.x);
                hb.transform.localPosition = Vector3.up * (0.09f * _scale * _stock.Height / boneScale);
                _headCol = hb.AddComponent<SphereCollider>();
                _headCol.radius = 0.15f * _scale * Mathf.Sqrt(_stock.Height) / boneScale;
            }

            _renderers = _model.GetComponentsInChildren<Renderer>();
            foreach (var r in _renderers)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = Display;
            }
            _mpb = new MaterialPropertyBlock();
            ApplyTint(_tint);
        }

        /// <summary>
        /// The Butcher: glowing red eyes on the head bone and a red aura light, so the silhouette reads from
        /// anywhere in the dark lot.
        /// </summary>
        void BuildBossExtras()
        {
            if (_headBone == null) return;
            var eyeMat = Art.Mat(new Color(1f, 0.08f, 0.02f), 0f, 8f);
            var fwd = transform.forward;
            var right = transform.right;
            foreach (float side in new[] { -1f, 1f })
            {
                var eye = Art.Prim(PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * 0.045f * _scale, eyeMat, false, "Eye");
                eye.transform.position = _headBone.position + Vector3.up * 0.06f * _scale + fwd * 0.1f * _scale + right * side * 0.035f * _scale;
                eye.transform.SetParent(_headBone, true);
                eye.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _auraLight = new GameObject("Boss Aura").AddComponent<Light>();
            _auraLight.transform.SetParent(transform, false);
            _auraLight.transform.localPosition = new Vector3(0, 1.4f, 0.35f);
            _auraLight.type = LightType.Point;
            _auraLight.color = new Color(1f, 0.12f, 0.05f);
            _auraLight.range = 9f;
            _auraLight.intensity = 3.5f;
        }

        /// <summary>
        /// Ground speed each locomotion clip was authored for (m/s at scale 1), measured with -animcheck from
        /// the planted foot. Playback speed = ground speed / this, so feet stay planted instead of gliding.
        /// Root-motion clips (office zombie walks, crawl) were measured from their hip travel.
        /// </summary>
        static float ClipSpeed(AnimationClip c)
        {
            if (c == null) return 1f;
            string n = c.name;
            if (n.Contains("slowWalk")) return 0.55f;         // City People slow walk (steadiest: no bob, ~4 deg roll)
            if (n.Contains("basicWalk")) return 1.47f;        // City People normal walk
            if (n.Contains("Walk01")) return 0.85f;           // Kevin Iglesias zombie lurch
            if (n.Contains("Z_Walk")) return 0.22f;           // Pxltiger shuffles
            if (n.Contains("Z_Run")) return 3.5f;             // Pxltiger run
            if (n.Contains("ZombieRun")) return 3.3f;         // Quaternius runner
            if (n.Contains("Running_Crawl")) return 2.45f;
            if (n.EndsWith("Walk2")) return 0.6f;             // office zombie, Mixamo (root motion)
            if (n.EndsWith("Armature|Walk")) return 0.37f;
            if (n.Contains("Female_Walk")) return 1.6f;
            if (n.Contains("Walk")) return 1.1f;              // Quaternius civilian walk
            if (n.Contains("Run")) return 3.5f;
            return 1f;
        }

        AnimationClip Clip(string n) => _clips.TryGetValue(n, out var c) ? c : null;

        /// <summary>glTF shader colour multiplier; used for per-kind tint and the white-hot hit flash.</summary>
        void ApplyTint(Color c)
        {
            // Per material slot, multiplied with that material's own colour: untextured civilian models keep
            // their clothing colours in baseColorFactor, so overwriting it would turn them all one flat colour.
            foreach (var r in _renderers)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    // glTF materials use baseColorFactor; the Asset Store bodies use Standard's _Color.
                    string prop = mats[i] != null && mats[i].HasProperty("baseColorFactor") ? "baseColorFactor"
                                : mats[i] != null && mats[i].HasProperty("_Color") ? "_Color" : null;
                    if (prop == null) continue;
                    var baseCol = mats[i].GetColor(prop);
                    r.GetPropertyBlock(_mpb, i);
                    _mpb.SetColor(prop, baseCol * c);
                    r.SetPropertyBlock(_mpb, i);
                }
            }
        }

        /// <summary>Apply bullet damage. Headshots are already multiplied by the caller.</summary>
        public void TakeHit(float damage, Vector3 point, Vector3 dir, bool headshot)
        {
            if (IsDead || Display) return;
            Health -= damage;
            _flashT = 0.07f;
            ApplyTint(_tint * 1.9f + new Color(0.4f, 0f, 0f));

            var flat = new Vector3(dir.x, 0, dir.z).normalized;
            float massFactor = Kind == ZombieKind.Boss ? 0.1f : Kind == ZombieKind.Brute ? 0.3f : 1f;
            _knock += flat * damage / 25f * massFactor;

            Debris.Burst(point, -dir, _bloodMat, headshot ? 9 : 5, 3.2f, 0.05f);
            Decals.Blood(point, dir, _scale);
            Sfx.At(headshot ? "impact_headshot" : "impact_flesh", point, headshot ? 1f : 0.8f);

            // Heavy hits make walkers/runners flinch (not mid-attack, not the big ones).
            if (Health > 0f && damage >= 25f && _attackT < 0f && massFactor >= 1f && _rise >= 1f && Kind != ZombieKind.Crawler && _hit != null && Random.value < 0.6f)
            {
                _flinchT = 0.35f;
                _anim.Play(_hit, 0.05f, false);
            }

            // The Butcher enrages at half health: faster, roars, aura flares.
            if (Kind == ZombieKind.Boss && !Enraged && Health <= MaxHealth * 0.5f && Health > 0f)
            {
                Enraged = true;
                _speed *= 1.6f;
                _attackDuration *= 0.75f;
                if (_auraLight != null) { _auraLight.intensity = 6f; _auraLight.range = 12f; }
                var roar = Sfx.Pick("monster_roar");
                if (roar != null) { _voice.pitch = 0.6f; _voice.PlayOneShot(roar, 1f); }
                GameManager.I.Player.Shake(0.25f);
                GameManager.I.Hud.Banner("THE BUTCHER IS ENRAGED", "", 2f);
            }

            if (Health <= 0f) Die(headshot, flat);
        }

        void Die(bool headshot, Vector3 dir)
        {
            IsDead = true;
            Alive.Remove(this);
            if (_cc.enabled) _cc.enabled = false;
            if (_headCol != null) _headCol.enabled = false;
            _deathT = 0f;
            _flashT = 0f;
            ApplyTint(_tint);

            _anim.Speed = 1f;
            if (_death != null) _anim.Play(_death, 0.1f, false);
            else _anim.Speed = 0f;   // freeze the pose; DeathUpdate topples the body
            _deathStart = transform.rotation;
            if (headshot && _headBone != null)
                Debris.Burst(_headBone.position, Vector3.up + dir * 0.5f, _bloodMat, 16, 4f, 0.06f);

            _voice.pitch = (Kind == ZombieKind.Runner ? 1.1f : Kind == ZombieKind.Walker ? 0.95f : 0.65f) * _voicePitch;
            var clip = Kind == ZombieKind.Boss || Kind == ZombieKind.Brute ? Sfx.Pick("monster_roar") : Sfx.Pick("zombie_death");
            if (clip != null) _voice.PlayOneShot(clip, 1f);
            if (_auraLight != null) _auraLight.intensity = 1.5f;

            Decals.Pool(transform.position, _scale);
            GameManager.I.OnZombieKilled(this, headshot);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_postureBones != null)
                for (int i = 0; i < _postureBones.Length; i++) if (_postureBones[i] != null) _postureBones[i].localRotation = _postureRest[i];
            _anim.Update(dt);
            if (_flashT > 0f) { _flashT -= dt; if (_flashT <= 0f) ApplyTint(_tint); }
            if (_auraLight != null && !IsDead) _auraLight.intensity = (Enraged ? 6f : 3.5f) * (0.85f + 0.15f * Mathf.Sin(Time.time * 3f));
            if (Display) return;
            UpdateAudioFilter();

            if (IsDead) { DeathUpdate(dt); return; }
            if (_rise < 1f) { RiseUpdate(dt); return; }

            var gm = GameManager.I;
            var player = gm != null ? gm.Player : null;
            if (player == null) return;

            // --- Steering ---
            Vector3 to = player.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            // Head for the next corner of the NavMesh path (falls back to a straight line if there's no path).
            var waypoint = NextWaypoint(player.transform.position, dt);
            Vector3 toWp = waypoint - transform.position;
            toWp.y = 0f;
            Vector3 desired = toWp.sqrMagnitude > 0.0001f ? toWp.normalized : (dist > 0.01f ? to / dist : transform.forward);

            // Obstacle avoidance: if something solid (not a zombie / the player) is ahead, slide along it.
            var chest = transform.position + Vector3.up * (Kind == ZombieKind.Crawler ? 0.35f : 0.7f) * _scale;
            if (Physics.SphereCast(chest, 0.3f * _scale, desired, out var hit, 1.8f * _scale, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Zombie>() == null && hit.collider.GetComponent<PlayerController>() == null)
            {
                var side = Vector3.Cross(Vector3.up, hit.normal);
                if (Vector3.Dot(side, desired) < 0f) side = -side;
                desired = (desired * 0.25f + side).normalized;
            }

            // Separation so the horde spreads out instead of stacking in a line.
            Vector3 sep = Vector3.zero;
            foreach (var other in Alive)
            {
                if (other == this) continue;
                var d = transform.position - other.transform.position;
                d.y = 0f;
                float m = d.magnitude;
                float r = 0.9f * (_scale + other._scale) * 0.5f;
                if (m > 0.001f && m < r) sep += d / m * (r - m) / r;
            }
            desired = (desired + sep * 1.5f).normalized;
            _moveDir = Vector3.Slerp(_moveDir.sqrMagnitude < 0.01f ? desired : _moveDir, desired, dt * 5f);

            bool inRange = dist < _attackRange && !player.Dead;
            _flinchT -= dt;
            float targetSpeed = (inRange || _attackT >= 0f || _flinchT > 0f) ? 0f : _speed;
            _curSpeed = Mathf.MoveTowards(_curSpeed, targetSpeed, dt * 8f);

            var face = inRange ? desired : _moveDir;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), dt * 6f);

            // --- Attack: real attack animation, damage lands at the strike frame (dodgeable) ---
            _attackCd -= dt;
            if (inRange && _attackCd <= 0f && _attackT < 0f && _flinchT <= 0f)
            {
                _attackT = 0f;
                _hitPending = true;
                _attackCd = _attackDuration + (Kind == ZombieKind.Runner ? 0.3f : 0.5f);
                _anim.Speed = _attack != null ? _attack.length / _attackDuration : 1f;
                // Crawlers bite: start at the lunge part of the long ground-bite clip.
                _anim.Play(_attack, 0.12f, false, Kind == ZombieKind.Crawler && _attack != null ? _attack.length * 0.3f : 0f);
                _voice.pitch = Random.Range(0.92f, 1.08f) * (_scale > 1.2f ? 0.7f : 1f) * _voicePitch;
                var a = _scale > 1.2f ? Sfx.Pick("monster_roar") : Sfx.Pick("zombie_attack");
                if (a != null) _voice.PlayOneShot(a, 1f);
            }
            if (_attackT >= 0f)
            {
                _attackT += dt / _attackDuration;
                if (_hitPending && _attackT >= 0.5f)
                {
                    _hitPending = false;
                    if (dist < _attackRange * 1.25f && !player.Dead)
                    {
                        player.TakeDamage(_damage);
                        if (Kind == ZombieKind.Boss) player.Shake(0.3f);
                    }
                }
                if (_attackT >= 1f) _attackT = -1f;
            }

            // --- Locomotion animation, cycle speed matched to ground speed (no foot sliding) ---
            if (_attackT < 0f && _flinchT <= 0f)
            {
                // Hysteresis: start walking above 0.25 m/s, stop below 0.1, so a blocked zombie doesn't flicker idle<->walk.
                if (_walking ? _curSpeed < 0.1f : _curSpeed > 0.25f) _walking = !_walking;
                bool moving = _walking;
                _anim.Play(moving || Kind == ZombieKind.Crawler ? _move : _idle, 0.25f);
                _anim.Speed = moving ? Mathf.Clamp(_curSpeed / (_nominalAnimSpeed * _scale), 0.3f, 3f) : (Kind == ZombieKind.Crawler ? 0.2f : 1f);
            }

            // --- Move ---
            if (_cc.isGrounded && _vy < 0f) _vy = -1f;
            _vy -= 20f * dt;
            _knock = Vector3.MoveTowards(_knock, Vector3.zero, dt * 8f);
            _cc.Move((_moveDir * _curSpeed + _knock + Vector3.up * _vy) * dt);

            // --- Footsteps (dragging feet on asphalt; the Butcher's shake the ground) ---
            _stepDist += _curSpeed * dt;
            float stride = (Kind == ZombieKind.Runner ? 1.4f : Kind == ZombieKind.Crawler ? 0.6f : 0.8f) * _scale;
            if (_stepDist > stride)
            {
                _stepDist = 0f;
                if (Kind == ZombieKind.Boss)
                {
                    var thud = Sfx.Pick("impact_stone");
                    if (thud != null) { _voice.pitch = 0.35f; _voice.PlayOneShot(thud, 1f); }
                    if (dist < 18f) player.Shake(0.06f * (1f - dist / 18f));
                }
                else
                {
                    var step = Sfx.Pick(Kind == ZombieKind.Runner ? "step_concrete" : "step_drag");
                    if (step != null) _voice.PlayOneShot(step, Kind == ZombieKind.Runner ? 0.45f : 0.3f * _scale);
                }
            }

            // --- Voice ---
            _groanT -= dt;
            if (_groanT <= 0f)
            {
                _groanT = Random.Range(2.5f, 7f) * (Kind == ZombieKind.Boss ? 0.7f : 1f);
                _voice.pitch = (Kind == ZombieKind.Runner ? 1.15f : Kind == ZombieKind.Crawler ? 1.25f : _scale > 1.2f ? 0.7f : 1f) * Random.Range(0.9f, 1.1f) * _voicePitch;
                var g = _scale > 1.2f ? Sfx.Pick("monster_roar") : Sfx.Pick(Random.value < 0.6f ? "zombie_moan" : "zombie_growl");
                if (g != null) _voice.PlayOneShot(g, 0.9f);
            }
        }

        /// <summary>
        /// Turns a normal human walk into a zombie shamble: hunched spine, lolling head, and both arms
        /// reaching forward. Blended out while attacking, flinching or dying so those clips read clearly.
        /// Runs in LateUpdate, after the Playables graph has posed the skeleton.
        /// </summary>
        void LateUpdate()
        {
            if (_hipsLock != null && !IsDead)
            {
                var lp = transform.InverseTransformPoint(_hipsLock.position);
                lp.x = _hipsRest.x;   // drop the clip's forward travel and sideways drift
                lp.z = _hipsRest.z;
                if (_attackT < 0f) lp.y = _hipsRest.y + (lp.y - _hipsRest.y) * 0.5f;   // halve the walk's bounce
                _hipsLock.position = transform.TransformPoint(lp);
            }
            if (_stabSpine != null && _stabHips != null && _stabChest != null && !IsDead && _attackT < 0f)
            {
                // Side-to-side lean of the hips->chest line in the zombie's own frame; rotate the spine back by 75%.
                var v = transform.InverseTransformDirection(_stabChest.position - _stabHips.position);
                float roll = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
                _stabSpine.rotation = Quaternion.AngleAxis(roll * 0.75f, transform.forward) * _stabSpine.rotation;
            }
            if (_postureBones == null || _upperL == null) return;
            // Remember the animated pose; Update restores it before the next animation pass, so bones the clip
            // doesn't key (or frames where the animator is culled) can't pile up rotations (the "rolling torso" bug).
            for (int i = 0; i < _postureBones.Length; i++) if (_postureBones[i] != null) _postureRest[i] = _postureBones[i].localRotation;
            bool free = !IsDead && _attackT < 0f && _flinchT <= 0f;
            _poseWeight = Mathf.MoveTowards(_poseWeight, free ? 1f : 0f, Time.deltaTime * 4f);
            if (_poseWeight <= 0.001f) return;

            var fwd = transform.forward;
            var right = transform.right;
            if (_abdomen != null) _abdomen.rotation = Quaternion.AngleAxis(_hunch * _poseWeight, right) * _abdomen.rotation;
            if (_neck != null) _neck.rotation = Quaternion.AngleAxis(_headTilt * _poseWeight, fwd) * Quaternion.AngleAxis(12f * _poseWeight, right) * _neck.rotation;
            float sway = Mathf.Sin(Time.time * 1.7f + _headTilt) * 0.08f;
            Reach(_upperL, _lowerL, (fwd - Vector3.up * (0.25f + sway) - right * 0.12f).normalized);
            Reach(_upperR, _lowerR, (fwd - Vector3.up * (0.25f - sway) + right * 0.12f).normalized);
        }

        /// <summary>Rotates the upper arm (then straightens the forearm) toward a world direction, weighted by the pose blend.</summary>
        void Reach(Transform upper, Transform lower, Vector3 dir)
        {
            if (upper == null || lower == null) return;
            var cur = lower.position - upper.position;
            if (cur.sqrMagnitude < 1e-8f) return;
            upper.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, dir), _poseWeight) * upper.rotation;
            if (lower.childCount > 0)
            {
                var c2 = lower.GetChild(0).position - lower.position;
                if (c2.sqrMagnitude > 1e-8f)
                    lower.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(c2, dir), _poseWeight * 0.8f) * lower.rotation;
            }
        }

        /// <summary>
        /// Path following: recompute a NavMesh path to the player every 0.4-0.7 s (staggered per zombie) and
        /// return the next corner, advancing as corners are reached. Close to the player, go straight at them.
        /// </summary>
        Vector3 NextWaypoint(Vector3 target, float dt)
        {
            var flat = target - transform.position; flat.y = 0f;
            if (flat.sqrMagnitude < 4f * 4f) { _corner = -1; return target; }
            _repathT -= dt;
            if (_repathT <= 0f)
            {
                _repathT = Random.Range(0.4f, 0.7f);
                _path ??= new NavMeshPath();
                _corner = -1;
                if (NavMesh.SamplePosition(transform.position, out var from, 2.5f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(target, out var to, 3f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path)
                    && _path.status != NavMeshPathStatus.PathInvalid && _path.corners.Length > 1)
                    _corner = 1;
            }
            if (_corner < 0) return target;
            var corners = _path.corners;
            while (_corner < corners.Length - 1)
            {
                var d = corners[_corner] - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.9f * 0.9f) break;
                _corner++;
            }
            return corners[Mathf.Min(_corner, corners.Length - 1)];
        }

        /// <summary>Distance-based low-pass: close zombies are crisp, far ones muffled (air absorption).</summary>
        void UpdateAudioFilter()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Player == null) return;
            float d = Vector3.Distance(gm.Player.transform.position, transform.position);
            _lowPass.cutoffFrequency = Mathf.Lerp(22000f, 1800f, Mathf.Clamp01((d - 3f) / 35f));
        }

        void RiseUpdate(float dt)
        {
            if (_rise == 0f)
            {
                Debris.Burst(_riseFrom + Vector3.up * 2f * _scale, Vector3.up, Art.Mat(new Color(0.18f, 0.15f, 0.12f)), Kind == ZombieKind.Boss ? 40 : 12, 3f, 0.08f * (Kind == ZombieKind.Boss ? 2f : 1f));
                if (Kind == ZombieKind.Boss) { var r = Sfx.Pick("monster_roar"); if (r != null) { _voice.pitch = 0.6f; _voice.PlayOneShot(r, 1f); } }
            }
            _rise = Mathf.Min(1f, _rise + dt / (Kind == ZombieKind.Boss ? 2.6f : 1.4f));
            float e = 1f - (1f - _rise) * (1f - _rise);
            transform.position = _riseFrom + Vector3.up * 2f * _scale * e;
            if (_rise >= 1f)
            {
                _cc.enabled = true;
                // Ignore-collision pairs reset when a collider is toggled, so set it after enabling.
                if (_headCol != null) Physics.IgnoreCollision(_cc, _headCol);
                if (Kind == ZombieKind.Boss && _clips.TryGetValue("Scream", out var scream))
                {
                    _flinchT = scream.length * 0.8f;
                    _anim.Play(scream, 0.2f, false);
                }
            }
        }

        void DeathUpdate(float dt)
        {
            _deathT += dt;
            if (_death == null)
            {
                // No death clip: fall backward around the feet with an ease-in.
                float t = Mathf.Clamp01(_deathT / 0.6f);
                transform.rotation = _deathStart * Quaternion.Euler(-85f * t * t, 0, 0);
            }
            if (_deathT > 4.5f) transform.position += Vector3.down * dt * 0.4f * _scale;   // sink into the ground
            if (_deathT > 7f) Destroy(gameObject);
        }

        /// <summary>Bestiary pose: loop a characterful clip in place.</summary>
        /// <summary>Diagnostics: loop the locomotion clip in place at the zombie's own ground speed.</summary>
        public void DebugPlayMove()
        {
            _anim.Play(_move, 0f);
            _anim.Speed = 1f;   // native clip speed: animcheck measures the clip's own ground speed
        }

        /// <summary>Diagnostics: hips, feet and chest bones (Humanoid avatar or by name for glTF rigs).</summary>
        public Transform[] DebugBones()
        {
            var animator = _model.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
                return new[] { animator.GetBoneTransform(HumanBodyBones.Hips), animator.GetBoneTransform(HumanBodyBones.LeftFoot),
                               animator.GetBoneTransform(HumanBodyBones.RightFoot), animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine) };
            Transform F(params string[] names) { foreach (var n in names) { var t = Models.FindExact(_model, n); if (t != null) return t; } return null; }
            return new[] { F("mixamorig:Hips", "Hips", "Root"), F("mixamorig:LeftFoot", "LeftFoot", "Foot.L"),
                           F("mixamorig:RightFoot", "RightFoot", "Foot.R"), F("mixamorig:Spine2", "Spine2", "Chest", "Torso", "Body", "Abdomen") };
        }

        /// <summary>Tougher boss on later maps (multiplies max and current health).</summary>
        public void ScaleHealth(float m)
        {
            MaxHealth *= m;
            Health = MaxHealth;
        }

        /// <summary>Diagnostics: one-line state dump (used by the smoke test to find stuck zombies).</summary>
        public string DebugState => $"{Label} pos={transform.position:F1} speed={_speed:0.00} cur={_curSpeed:0.00} rise={_rise:0.0} cc={(_cc != null && _cc.enabled)} grounded={(_cc != null && _cc.enabled && _cc.isGrounded)} attackT={_attackT:0.0} flinch={_flinchT:0.0} moveDir={_moveDir:F2} walking={_walking}";

        public string DebugName => (_stock != null ? "stock:" + _stock.Name : _civ != null ? "civ:" + _civ.Path : Kind + ":" + (_model != null ? "glTF" : "?"))
                                   + " move=" + (_move != null ? _move.name : "-");

        public void PlayShowcase()
        {
            if (Kind == ZombieKind.Boss && _clips.TryGetValue("Scream", out var scream)) _anim.Play(scream, 0.2f);
            else _anim.Play(Kind == ZombieKind.Crawler || Kind == ZombieKind.Runner ? _move : _idle, 0.2f);
            _anim.Speed = Kind == ZombieKind.Crawler ? 0.6f : 1f;
        }

        /// <summary>World position just above the head, for HUD labels and the boss bar.</summary>
        public Vector3 LabelPoint => (_headBone != null ? _headBone.position : transform.position + Vector3.up * BaseHeight * _scale) + Vector3.up * 0.35f * _scale;

        void OnDestroy()
        {
            Alive.Remove(this);
            _anim?.Destroy();
        }
    }
}
