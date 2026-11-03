using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>Static stats plus live ammo state for one gun.</summary>
    public class WeaponDef
    {
        public string Name;
        public float Damage;           // per pellet
        public int Pellets = 1;
        public float FireInterval;     // seconds between shots
        public bool Auto;              // hold to fire
        public int MagSize;
        public int MaxReserve;         // -1 = infinite
        public float Spread;           // base cone half-angle in degrees
        public float BloomPerShot;     // spread added per shot, recovers over time
        public float ReloadTime;
        public float Recoil;           // view kick in degrees
        public float Pitch = 1f;
        public AudioClip Clip;         // synthesized fallback if the recorded set is missing
        public int UnlockWave;

        // presentation
        public string Model;           // Resources/Models path
        public float Length;           // real-world length in metres (the model is scaled to this)
        public bool MuzzleAtMinX;      // model's barrel points along -X instead of +X
        public Vector3 Hold;           // view-model position relative to the camera
        public string ShotSound, ReloadSound;
        public Color CasingColor;
        public Vector3 CasingSize;
        public float CasingDelay;      // pump/bolt actions eject later than semi-autos
        public string Rig;             // first-person arms rig (arms + gun, animated) under Resources/Models
        public string RigGun;          // name of the rig's gun renderer
        public bool ReplaceRigGun;     // hide the rig's own gun and mount Model on its gun bone instead

        // live animation state (rigs only)
        public ModelAnimator Anim;
        public AnimationClip IdleClip, ShootClip, ReloadClip;

        // live state
        public int Mag, Reserve;
        public bool Unlocked;
        public GameObject View;
        public Transform Muzzle, Ejector;              // first-person view model
        public Transform WorldGun, WorldMuzzle, WorldEjector;   // third-person gun held by the body

        public bool InfiniteReserve => MaxReserve < 0;
    }

    /// <summary>
    /// Hitscan weapons (Glock, Mossberg 590 shotgun, AKM) with real gun models and recorded sounds.
    /// Handles switching, firing, reloading, tracers, muzzle flash, ejected casings, surface impacts,
    /// bullet-hole decals, the procedural view-model animation and the weapon-mounted flashlight.
    /// </summary>
    public class WeaponSystem : MonoBehaviour
    {
        public readonly List<WeaponDef> Weapons = new List<WeaponDef>();
        public int CurrentIndex { get; private set; }
        public WeaponDef Current => Weapons[CurrentIndex];
        public bool Reloading { get; private set; }
        public float ReloadProgress => Reloading ? 1f - Mathf.Clamp01((_reloadEnd - Time.time) / Current.ReloadTime) : 0f;
        /// <summary>Effective spread in degrees (drives the dynamic crosshair).</summary>
        public float CurrentSpread => Current.Spread + _bloom + (_player.Moving ? 1.2f : 0f) + (_player.Sprinting ? 2f : 0f);
        /// <summary>Holds the trigger without a mouse (used by the smoke-test bot).</summary>
        public bool AutoTrigger;
        public bool FlashlightOn => _flashlight != null && _flashlight.enabled;

        const int MaxCasings = 40;

        PlayerController _player;
        Camera _cam;
        Transform _viewRoot;
        AudioSource _audio;
        Light _flashLight, _flashlight;
        GameObject _flashMesh;
        readonly Queue<GameObject> _casings = new Queue<GameObject>();
        float _nextFire, _reloadEnd, _bloom, _kick, _switchT = 1f, _flashT, _swayX, _swayY;

        void Awake()
        {
            _player = GetComponent<PlayerController>();
            _cam = _player.Cam;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.reverbZoneMix = 0.35f;   // recordings already carry their own outdoor tail

            _viewRoot = Art.Pivot(_cam.transform, Vector3.zero, "View Model");

            Weapons.Add(new WeaponDef
            {
                Name = "PISTOL", Damage = 34, FireInterval = 0.16f, MagSize = 15, MaxReserve = -1, Spread = 0.5f, BloomPerShot = 0.8f,
                ReloadTime = 1.4f, Recoil = 2.2f, Pitch = 1f, Clip = Sfx.Pistol, UnlockWave = 1,
                Model = "Weapons/glock", Length = 0.19f, MuzzleAtMinX = true, Hold = new Vector3(0.11f, -0.12f, 0.36f),
                Rig = "Weapons/rig_pistol", RigGun = "Glock19",
                ShotSound = "gun_pistol", ReloadSound = "reload_pistol",
                CasingColor = new Color(0.78f, 0.6f, 0.25f), CasingSize = new Vector3(0.01f, 0.0095f, 0.01f)
            });
            Weapons.Add(new WeaponDef
            {
                Name = "SHOTGUN", Damage = 20, Pellets = 9, FireInterval = 0.85f, MagSize = 6, MaxReserve = 48, Spread = 5.5f, BloomPerShot = 0f,
                ReloadTime = 2.1f, Recoil = 7f, Pitch = 1f, Clip = Sfx.Shotgun, UnlockWave = 3,
                Model = "Weapons/mossberg", Length = 0.95f, Hold = new Vector3(0.12f, -0.15f, 0.42f),
                Rig = "Weapons/rig_akm", RigGun = "AKM_model", ReplaceRigGun = true,
                ShotSound = "gun_shotgun", ReloadSound = "reload_shotgun",
                CasingColor = new Color(0.6f, 0.08f, 0.06f), CasingSize = new Vector3(0.02f, 0.034f, 0.02f), CasingDelay = 0.35f
            });
            Weapons.Add(new WeaponDef
            {
                Name = "RIFLE", Damage = 26, FireInterval = 0.1f, Auto = true, MagSize = 30, MaxReserve = 180, Spread = 0.7f, BloomPerShot = 0.32f,
                ReloadTime = 2.0f, Recoil = 1.2f, Pitch = 1f, Clip = Sfx.Rifle, UnlockWave = 5,
                Model = "Weapons/akm", Length = 0.82f, Hold = new Vector3(0.12f, -0.15f, 0.42f),
                Rig = "Weapons/rig_akm", RigGun = "AKM_model",
                ShotSound = "gun_rifle", ReloadSound = "reload_rifle",
                CasingColor = new Color(0.72f, 0.55f, 0.22f), CasingSize = new Vector3(0.011f, 0.019f, 0.011f)
            });

            foreach (var w in Weapons)
            {
                w.Mag = w.MagSize;
                w.Reserve = w.InfiniteReserve ? 0 : w.MaxReserve / 2;
                w.Unlocked = w.UnlockWave <= 1;
                BuildView(w);
            }

            // Muzzle flash: a light plus a glowing blob, both repositioned onto the active gun's muzzle.
            _flashLight = new GameObject("Muzzle Light").AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.color = new Color(1f, 0.72f, 0.38f);
            _flashLight.range = 10f;
            _flashLight.intensity = 5f;
            _flashLight.enabled = false;
            _flashMesh = Art.Prim(PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * 0.06f, Art.Mat(new Color(1f, 0.65f, 0.25f), 0f, 6f), false, "Muzzle Flash");
            _flashMesh.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _flashMesh.SetActive(false);

            // Weapon-mounted flashlight (F toggles). Soft shadows make zombies throw long shadows on walls.
            _flashlight = new GameObject("Flashlight").AddComponent<Light>();
            _flashlight.transform.SetParent(_cam.transform, false);
            _flashlight.transform.localPosition = new Vector3(0.18f, -0.12f, 0.2f);
            _flashlight.type = LightType.Spot;
            _flashlight.spotAngle = 52f;
            _flashlight.innerSpotAngle = 22f;
            _flashlight.range = 32f;
            _flashlight.intensity = 3.2f;
            _flashlight.color = new Color(1f, 0.96f, 0.88f);
            _flashlight.shadows = LightShadows.Soft;
            _flashlight.shadowStrength = 0.9f;

            foreach (var w in Weapons) BuildWorldGun(w);
            _thirdPerson = PlayerController.ThirdPerson && _player.Body != null && _player.Body.Ready;
            _viewRoot.gameObject.SetActive(!_thirdPerson);
            Equip(0);
        }

        /// <summary>Called by GameManager at the start of each wave. Returns the newly unlocked weapon, if any.</summary>
        public WeaponDef UnlockForWave(int wave)
        {
            WeaponDef unlocked = null;
            for (int i = 0; i < Weapons.Count; i++)
            {
                var w = Weapons[i];
                if (!w.Unlocked && wave >= w.UnlockWave)
                {
                    w.Unlocked = true;
                    unlocked = w;
                    Equip(i);
                }
            }
            return unlocked;
        }

        /// <summary>Ammo box: refills a share of every unlocked gun's reserve.</summary>
        public void AddAmmo(float fraction)
        {
            foreach (var w in Weapons)
                if (w.Unlocked && !w.InfiniteReserve)
                    w.Reserve = Mathf.Min(w.MaxReserve, w.Reserve + Mathf.CeilToInt(w.MaxReserve * fraction));
        }

        /// <summary>Switches to a weapon slot if it's unlocked (used by the smoke-test bot).</summary>
        public void Select(int index) { if (index != CurrentIndex) Equip(index); }

        void Equip(int index)
        {
            if (index < 0 || index >= Weapons.Count || !Weapons[index].Unlocked) return;
            CurrentIndex = index;
            Reloading = false;
            _switchT = 0f;   // view model swings up from below
            for (int i = 0; i < Weapons.Count; i++)
            {
                Weapons[i].View.SetActive(i == index);
                if (Weapons[i].WorldGun != null) Weapons[i].WorldGun.gameObject.SetActive(i == index && _thirdPerson);
            }
            PlayRig(Weapons[index], Weapons[index].IdleClip, 0f, true);
        }

        /// <summary>Plays a clip on a weapon's arm rig (no-op for weapons without a rig).</summary>
        static void PlayRig(WeaponDef w, AnimationClip clip, float fade, bool loop, float speed = 1f)
        {
            if (w.Anim == null || clip == null) return;
            w.Anim.Speed = speed;
            w.Anim.Play(clip, fade, loop);
        }

        void Update()
        {
            var gm = GameManager.I;
            float dt = Time.deltaTime;
            _bloom = Mathf.MoveTowards(_bloom, 0f, dt * 6f);
            _kick = Mathf.Lerp(_kick, 0f, dt * 14f);
            _switchT = Mathf.MoveTowards(_switchT, 1f, dt * 4f);

            if (_flashT > 0f)
            {
                _flashT -= dt;
                if (_flashT <= 0f) { _flashLight.enabled = false; _flashMesh.SetActive(false); }
            }

            bool active = gm != null && gm.InputActive && !_player.Dead;
            if (active) HandleInput();

            if (Reloading && Time.time >= _reloadEnd) FinishReload();
            var cur = Current;
            if (cur.Anim != null)
            {
                cur.Anim.Update(dt);
                if (!Reloading && cur.Anim.Current == cur.ShootClip && cur.Anim.Progress >= 0.98f) PlayRig(cur, cur.IdleClip, 0.15f, true);
            }
            AnimateView(dt, active);
        }

        void HandleInput()
        {
            // Weapon switching: number keys or scroll wheel.
            if (Input.GetKeyDown(KeyCode.Alpha1)) Equip(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Equip(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Equip(2);
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                int dir = scroll > 0 ? -1 : 1;
                for (int step = 1; step < Weapons.Count; step++)
                {
                    int i = (CurrentIndex + dir * step + Weapons.Count * 2) % Weapons.Count;
                    if (Weapons[i].Unlocked) { Equip(i); break; }
                }
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                _flashlight.enabled = !_flashlight.enabled;
                Play(Sfx.Pick("dryfire") ?? Sfx.Empty, 0.5f, 1.6f);
            }

            var w = Current;
            if (Input.GetKeyDown(KeyCode.R)) StartReload();

            bool trigger = (w.Auto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0)) || AutoTrigger;
            if (trigger && !Reloading && Time.time >= _nextFire && _switchT > 0.6f)
            {
                if (w.Mag > 0) Fire(w);
                else
                {
                    _nextFire = Time.time + 0.25f;
                    Play(Sfx.Pick("dryfire") ?? Sfx.Empty, 0.7f, 1f);
                    StartReload();
                }
            }
        }

        void Play(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;
            _audio.pitch = pitch;
            _audio.PlayOneShot(clip, volume);
        }

        void StartReload()
        {
            var w = Current;
            if (Reloading || w.Mag >= w.MagSize) return;
            if (!w.InfiniteReserve && w.Reserve <= 0) return;
            Reloading = true;
            _reloadEnd = Time.time + w.ReloadTime;
            var clip = Sfx.Pick(w.ReloadSound) ?? Sfx.Reload;
            // Stretch the recording over the reload time a little (pitch) so mag-out / mag-in line up with the animation.
            Play(clip, 0.85f, Mathf.Clamp(clip != null ? clip.length / (w.ReloadTime * 0.85f) : 1f, 0.8f, 1.2f));
            if (w.ReloadClip != null) PlayRig(w, w.ReloadClip, 0.1f, false, w.ReloadClip.length / w.ReloadTime);
            if (w.Name == "SHOTGUN") Invoke(nameof(PumpSound), w.ReloadTime * 0.8f);
        }

        void PumpSound() => Play(Sfx.Pick("reload_shotgun"), 0.85f, 0.95f);

        void FinishReload()
        {
            var w = Current;
            Reloading = false;
            int need = w.MagSize - w.Mag;
            int take = w.InfiniteReserve ? need : Mathf.Min(need, w.Reserve);
            w.Mag += take;
            if (!w.InfiniteReserve) w.Reserve -= take;
            PlayRig(w, w.IdleClip, 0.2f, true);
        }

        /// <summary>Smoke test (-shottest): pellets of the last shot that hit a zombie, and their total damage.</summary>
        public int DebugPelletsHit { get; private set; }
        public float DebugDamage { get; private set; }

        /// <summary>Smoke test: fire weapon <paramref name="index"/> once from the current aim (mag refilled, no cooldown).</summary>
        public void DebugFire(int index)
        {
            var w = Weapons[index];
            w.Mag = Mathf.Max(w.Mag, 1);
            _bloom = 0f;
            Fire(w);
        }

        void Fire(WeaponDef w)
        {
            _nextFire = Time.time + w.FireInterval;
            w.Mag--;

            Play(Sfx.Pick(w.ShotSound) ?? w.Clip, 0.95f, w.Pitch * Random.Range(0.97f, 1.03f));
            if (w.ShootClip != null) PlayRig(w, w.ShootClip, 0.02f, false, w.ShootClip.length > w.FireInterval ? w.ShootClip.length / w.FireInterval : 1f);
            _player.AddRecoil(w.Recoil);
            _player.Shake(w.Recoil * 0.004f);
            _kick = Mathf.Min(1f, _kick + w.Recoil * 0.12f);

            _flashT = 0.045f;
            _flashLight.transform.position = MuzzleOf(w).position;
            _flashLight.enabled = true;
            _flashMesh.transform.position = MuzzleOf(w).position;
            _flashMesh.transform.rotation = Random.rotation;
            _flashMesh.transform.localScale = Vector3.one * Random.Range(0.045f, 0.08f) * (w.Pellets > 1 ? 1.6f : 1f);
            _flashMesh.SetActive(true);

            if (w.CasingDelay > 0f) Invoke(nameof(EjectCurrent), w.CasingDelay);
            else EjectCasing(w);

            float spread = CurrentSpread;
            bool anyHit = false, anyHead = false;
            DebugPelletsHit = 0; DebugDamage = 0f;
            for (int p = 0; p < w.Pellets; p++)
            {
                // Random direction inside the spread cone (in camera space).
                var r = Random.insideUnitCircle * spread;
                var dir = _cam.transform.rotation * (Quaternion.Euler(r.y, r.x, 0) * Vector3.forward);
                var origin = _cam.transform.position;
                Vector3 end = origin + dir * 150f;

                if (Physics.Raycast(origin, dir, out var hit, 150f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    var z = hit.collider.GetComponentInParent<Zombie>();
                    if (z != null && !z.IsDead)
                    {
                        bool head = hit.collider.name == "Head";
                        // Falloff: shotgun pellets lose damage with range (full to ~9 m, 85% at 14 m, floor 35%).
                        float falloff = w.Pellets > 1 ? Mathf.Clamp(1.25f - hit.distance / 35f, 0.35f, 1f) : 1f;
                        z.TakeHit(w.Damage * falloff * (head ? 2f : 1f), hit.point, dir, head);
                        DebugPelletsHit++; DebugDamage += w.Damage * falloff * (head ? 2f : 1f);
                        anyHit = true;
                        anyHead |= head;
                    }
                    else if (z == null) SurfaceImpact(hit, p == 0 || Random.value < 0.35f);
                }
                if (p < 4) Tracer(MuzzleOf(w).position, end);   // a few tracers are plenty for the shotgun
            }

            _bloom = Mathf.Min(_bloom + w.BloomPerShot, 6f);
            if (anyHit) GameManager.I.Hud.HitMarker(anyHead);
            if (w.Mag == 0) StartReload();
        }

        /// <summary>Spark/dust, ricochet sound by surface type, and a bullet hole.</summary>
        void SurfaceImpact(RaycastHit hit, bool withSound)
        {
            string n = hit.collider.name.ToLowerInvariant();
            bool metal = n.Contains("car") || n.Contains("container") || n.Contains("dumpster") || n.Contains("barrel") || n.Contains("light") || n.Contains("barrier");
            bool wood = n.Contains("crate");
            if (metal)
                Debris.Burst(hit.point, hit.normal, Art.Mat(new Color(1f, 0.8f, 0.45f), 0f, 5f), 5, 6f, 0.025f);
            Debris.Burst(hit.point, hit.normal, Art.Mat(new Color(0.32f, 0.31f, 0.3f)), metal ? 1 : 4, 2.2f, 0.04f);
            if (withSound) Sfx.At(metal ? "impact_metal" : wood ? "impact_wood" : "impact_stone", hit.point, 0.55f, 0.12f, 1f);
            Decals.BulletHole(hit.point, hit.normal, hit.collider.transform);
        }

        void EjectCurrent() => EjectCasing(Current);

        /// <summary>Spent case flies out of the ejection port to the right, bounces and tinkles on the ground.</summary>
        void EjectCasing(WeaponDef w)
        {
            var ejector = _thirdPerson ? w.WorldEjector : w.Ejector;
            if (ejector == null || !ejector.gameObject.activeInHierarchy) return;
            GameObject c = _casings.Count >= MaxCasings ? _casings.Dequeue() : null;
            if (c == null)
            {
                c = Art.Prim(PrimitiveType.Cylinder, null, Vector3.zero, w.CasingSize, Art.Mat(w.CasingColor, 0.8f), true, "Casing");
                c.layer = 2;   // Ignore Raycast: shots pass through casings
                c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var rb = c.AddComponent<Rigidbody>();
                rb.mass = 0.01f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                c.AddComponent<Casing>();
                var cc = GetComponent<CharacterController>();
                if (cc != null) Physics.IgnoreCollision(c.GetComponent<Collider>(), cc);
            }
            c.transform.localScale = w.CasingSize;
            c.GetComponent<Renderer>().sharedMaterial = Art.Mat(w.CasingColor, 0.8f);
            c.transform.SetParent(GameManager.I != null ? GameManager.I.WorldRoot : null, true);
            c.transform.SetPositionAndRotation(ejector.position, ejector.rotation * Quaternion.Euler(0, 0, 90));
            var body = c.GetComponent<Rigidbody>();
            var axes = _thirdPerson ? ejector : _cam.transform;
            body.linearVelocity = axes.right * Random.Range(1.6f, 2.4f) + axes.up * Random.Range(1.2f, 2f) - axes.forward * 0.3f
                                  + GetComponent<CharacterController>().velocity;
            body.angularVelocity = Random.insideUnitSphere * 25f;
            c.GetComponent<Casing>().Arm();
            c.SetActive(true);
            _casings.Enqueue(c);
        }

        void Tracer(Vector3 from, Vector3 to)
        {
            var go = new GameObject("Tracer");
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = Art.Unlit;
            lr.positionCount = 2;
            // Start a little along the path so the tracer reads as a streak, not a laser.
            lr.SetPosition(0, Vector3.Lerp(from, to, 0.1f));
            lr.SetPosition(1, to);
            lr.startWidth = 0.02f;
            lr.endWidth = 0.006f;
            lr.startColor = new Color(1f, 0.85f, 0.55f, 0.75f);
            lr.endColor = new Color(1f, 0.7f, 0.3f, 0.05f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<AutoDestroy>().Delay = 0.035f;
        }

        /// <summary>Procedural view-model motion: mouse sway, walk bob, recoil kick, reload dip, switch raise, sprint lower.</summary>
        bool _thirdPerson;

        /// <summary>Third person hides the view model and shows the gun in the body's hands (called on V).</summary>
        public void SetThirdPerson(bool on)
        {
            _thirdPerson = on && _player.Body != null && _player.Body.Ready;
            _viewRoot.gameObject.SetActive(!_thirdPerson);
            Equip(CurrentIndex);
            if (!_thirdPerson)
            {
                _flashlight.transform.SetParent(_cam.transform, false);
                _flashlight.transform.localPosition = new Vector3(0.18f, -0.12f, 0.2f);
                _flashlight.transform.localRotation = Quaternion.identity;
            }
        }

        Transform MuzzleOf(WeaponDef w) => _thirdPerson && w.WorldMuzzle != null ? w.WorldMuzzle : w.Muzzle;

        /// <summary>Third-person gun: the same model, real length, barrel +Z, centred; muzzle/ejector pivots on it.</summary>
        void BuildWorldGun(WeaponDef w)
        {
            var prefab = Models.Prefab(w.Model);
            if (prefab == null) return;
            var root = new GameObject("World " + w.Name).transform;
            root.SetParent(transform, false);
            var model = Instantiate(prefab, root);
            model.transform.localRotation = Quaternion.Euler(0, w.MuzzleAtMinX ? 90f : -90f, 0);
            var b = LocalBounds(root, model.transform);
            model.transform.localScale *= w.Length / Mathf.Max(0.001f, b.size.z);
            b = LocalBounds(root, model.transform);
            model.transform.localPosition -= b.center;
            b = LocalBounds(root, model.transform);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            foreach (var c in root.GetComponentsInChildren<Collider>()) Destroy(c);
            w.WorldMuzzle = Art.Pivot(root, new Vector3(0, b.center.y + b.extents.y * 0.35f, b.max.z), "Muzzle");
            w.WorldEjector = Art.Pivot(root, new Vector3(b.extents.x * 0.6f, b.max.y - b.extents.y * 0.3f, b.center.z + b.extents.z * 0.15f), "Ejector");
            w.WorldGun = root;
            root.gameObject.SetActive(false);
        }

        /// <summary>Third person: put the gun in the body's hands, aimed at the crosshair; flashlight rides on the barrel.</summary>
        void LateUpdate()
        {
            if (!_thirdPerson) return;
            var w = Current;
            var body = _player.Body;
            if (w.WorldGun == null || body == null || !body.Ready) return;
            // The grip sits behind the gun's centre: ~15% of the length on long guns, ~5% on the pistol.
            float ahead = w.Length * (w.Length > 0.5f ? 0.15f : 0.05f);
            var dir = body.AimDirection;
            float reloadDip = Reloading ? Mathf.Sin(ReloadProgress * Mathf.PI) : 0f;
            w.WorldGun.SetPositionAndRotation(
                body.GripPosition + dir * (ahead - _kick * 0.06f) - Vector3.up * reloadDip * 0.12f,
                Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(-_kick * 8f + reloadDip * 35f, 0, reloadDip * -25f));
            _flashlight.transform.SetParent(null, true);
            _flashlight.transform.SetPositionAndRotation(w.WorldMuzzle.position, w.WorldGun.rotation);
        }

        void AnimateView(float dt, bool active)
        {
            if (active)
            {
                _swayX = Mathf.Lerp(_swayX, -Input.GetAxisRaw("Mouse X") * 0.01f, dt * 8f);
                _swayY = Mathf.Lerp(_swayY, -Input.GetAxisRaw("Mouse Y") * 0.01f, dt * 8f);
            }
            var w = Current;
            float t = Time.time;
            float bob = _player.Moving ? 1f : 0.15f;
            float speedMul = _player.Sprinting ? 1.6f : 1f;
            var pos = w.Hold
                      + new Vector3(_swayX + Mathf.Cos(t * 7f * speedMul) * 0.007f * bob, _swayY + Mathf.Sin(t * 14f * speedMul) * 0.005f * bob, 0)
                      + new Vector3(0, 0, -_kick * 0.07f)
                      + new Vector3(0, -(1f - _switchT) * 0.35f, 0);

            float reloadDip = Reloading ? Mathf.Sin(ReloadProgress * Mathf.PI) : 0f;
            pos += new Vector3(-reloadDip * 0.03f, -reloadDip * 0.1f, 0);
            var rot = Quaternion.Euler(-_kick * 10f + reloadDip * 30f, 0, reloadDip * -30f + (_player.Sprinting ? 22f : 0f));

            _viewRoot.localPosition = Vector3.Lerp(_viewRoot.localPosition, pos, dt * 18f);
            _viewRoot.localRotation = Quaternion.Slerp(_viewRoot.localRotation, rot, dt * 18f);
        }

        /// <summary>
        /// Loads the gun's glTF model, scales it to its real length, turns its barrel to point down +Z
        /// and finds the muzzle (front of the bounds) and ejection port (top-right, a bit behind the middle).
        /// </summary>
        void BuildView(WeaponDef w)
        {
            var root = Art.Pivot(_viewRoot, Vector3.zero, w.Name);
            var prefab = Models.Prefab(w.Model);
            if (w.Rig != null && Models.Prefab(w.Rig) != null) BuildRigView(w, root);
            else if (prefab != null)
            {
                var model = Instantiate(prefab, root);
                model.name = "Model";
                // Barrel along +Z: rotate the model's long X axis onto Z.
                model.transform.localRotation = Quaternion.Euler(0, w.MuzzleAtMinX ? 90f : -90f, 0);
                var b = LocalBounds(root, model.transform);
                float len = Mathf.Max(0.001f, b.size.z);
                model.transform.localScale *= w.Length / len;
                b = LocalBounds(root, model.transform);
                // Centre the gun on the root so Hold places it predictably.
                model.transform.localPosition -= b.center;
                b = LocalBounds(root, model.transform);
                w.Muzzle = Art.Pivot(root, new Vector3(0, b.center.y + b.extents.y * 0.35f, b.max.z), "Muzzle");
                w.Ejector = Art.Pivot(root, new Vector3(b.extents.x * 0.6f, b.max.y - b.extents.y * 0.3f, b.center.z + b.extents.z * 0.15f), "Ejector");
            }
            else
            {
                // Fallback silhouette if the model asset is missing.
                Art.Box(root, Vector3.zero, new Vector3(0.05f, 0.07f, w.Length), Art.Mat(new Color(0.12f, 0.12f, 0.13f), 0.6f));
                w.Muzzle = Art.Pivot(root, new Vector3(0, 0.02f, w.Length / 2f), "Muzzle");
                w.Ejector = Art.Pivot(root, new Vector3(0.03f, 0.03f, 0f), "Ejector");
            }
            // View models never cast shadows (they'd float on the floor) and never collide.
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            foreach (var c in root.GetComponentsInChildren<Collider>()) Destroy(c);

            w.View = root.gameObject;
            w.View.SetActive(false);
        }

        /// <summary>
        /// First-person arms: the rig (arms + gun, Blender units, barrel along -X) is rotated so the barrel
        /// points down +Z, scaled so its gun is the real length, and centred on the gun. Muzzle and ejector
        /// pivots ride on the gun bone so they follow the shoot/reload animations. For the shotgun the rig's
        /// AKM is hidden and the Mossberg is mounted on the same bone.
        /// </summary>
        void BuildRigView(WeaponDef w, Transform root)
        {
            var rig = Instantiate(Models.Prefab(w.Rig), root);
            rig.name = "Rig";
            rig.transform.localRotation = Quaternion.Euler(0, 90f, 0);
            var clips = Models.Clips(w.Rig);
            clips.TryGetValue("Idle", out w.IdleClip);
            clips.TryGetValue("Shoot", out w.ShootClip);
            clips.TryGetValue("Reload", out w.ReloadClip);
            w.Anim = new ModelAnimator(rig.GetComponentInChildren<Animator>(), "Arms " + w.Name);
            w.Anim.Play(w.IdleClip, 0f);
            w.Anim.Evaluate();

            Renderer gun = null;
            foreach (var r in rig.GetComponentsInChildren<Renderer>()) if (r.name == w.RigGun) gun = r;
            if (gun == null) { Debug.LogWarning("[Weapons] rig gun not found: " + w.RigGun); return; }

            var b = LocalBounds(root, gun.transform);
            rig.transform.localScale *= w.Length / Mathf.Max(0.001f, b.size.z);
            b = LocalBounds(root, gun.transform);
            rig.transform.localPosition -= b.center;
            b = LocalBounds(root, gun.transform);

            var gunBone = Models.FindExact(rig.transform, "Root");
            if (w.ReplaceRigGun)
            {
                gun.enabled = false;
                var model = Instantiate(Models.Prefab(w.Model), root);
                model.name = "Model";
                model.transform.localRotation = Quaternion.Euler(0, w.MuzzleAtMinX ? 90f : -90f, 0);
                var mb = LocalBounds(root, model.transform);
                model.transform.localScale *= w.Length / Mathf.Max(0.001f, mb.size.z);
                mb = LocalBounds(root, model.transform);
                // Sit the replacement where the rig's gun was (hands stay on it), a bit lower: shotguns are deeper than an AKM.
                model.transform.localPosition += b.center - mb.center + new Vector3(0, -b.extents.y * 0.1f, 0);
                if (gunBone != null) model.transform.SetParent(gunBone, true);
                b = LocalBounds(root, model.transform);
            }

            w.Muzzle = Art.Pivot(root, new Vector3(b.center.x, b.center.y + b.extents.y * 0.35f, b.max.z), "Muzzle");
            w.Ejector = Art.Pivot(root, new Vector3(b.center.x + b.extents.x * 0.6f, b.max.y - b.extents.y * 0.3f, b.center.z + b.extents.z * 0.15f), "Ejector");
            if (gunBone != null) { w.Muzzle.SetParent(gunBone, true); w.Ejector.SetParent(gunBone, true); }
        }

        /// <summary>Bounds of all renderers under <paramref name="model"/>, expressed in <paramref name="space"/>'s local coordinates.</summary>
        static Bounds LocalBounds(Transform space, Transform model)
        {
            var world = Models.RendererBounds(model);
            var b = new Bounds(space.InverseTransformPoint(world.center), Vector3.zero);
            var e = world.extents;
            for (int i = 0; i < 8; i++)
            {
                var corner = world.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                b.Encapsulate(space.InverseTransformPoint(corner));
            }
            return b;
        }

        void OnDestroy()
        {
            // The flash objects are not parented to the player, clean them up with it.
            if (_flashLight != null) Destroy(_flashLight.gameObject);
            if (_flashMesh != null) Destroy(_flashMesh);
            if (_flashlight != null) Destroy(_flashlight.gameObject);   // unparented in third person
            foreach (var c in _casings) if (c != null) Destroy(c);
            foreach (var w in Weapons) w.Anim?.Destroy();
        }
    }

    /// <summary>Spent casing: tinkles on its first couple of bounces, then disappears after a while.</summary>
    public class Casing : MonoBehaviour
    {
        int _bounces;
        float _life;

        public void Arm() { _bounces = 0; _life = 8f; }

        void Update()
        {
            _life -= Time.deltaTime;
            if (_life <= 0f) gameObject.SetActive(false);
        }

        void OnCollisionEnter(Collision c)
        {
            if (_bounces++ > 2 || c.relativeVelocity.sqrMagnitude < 0.3f) return;
            Sfx.At(Sfx.Casings[Random.Range(0, Sfx.Casings.Length)], transform.position, 0.35f / _bounces, 0.1f, 0.6f);
        }
    }
}
