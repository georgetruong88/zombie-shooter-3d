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
        public AudioClip Clip;
        public int UnlockWave;

        // live state
        public int Mag, Reserve;
        public bool Unlocked;
        public GameObject View;
        public Transform Muzzle;

        public bool InfiniteReserve => MaxReserve < 0;
    }

    /// <summary>
    /// Hitscan weapons: pistol, shotgun, assault rifle. Handles switching, firing, reloading,
    /// tracers, muzzle flash, impacts and the procedural view-model animation.
    /// </summary>
    public class WeaponSystem : MonoBehaviour
    {
        public readonly List<WeaponDef> Weapons = new List<WeaponDef>();
        public int CurrentIndex { get; private set; }
        public WeaponDef Current => Weapons[CurrentIndex];
        public bool Reloading { get; private set; }
        /// <summary>Holds the trigger without a mouse (used by the smoke-test bot).</summary>
        public bool AutoTrigger;
        /// <summary>Switches to a weapon slot if it's unlocked (used by the smoke-test bot).</summary>
        public void Select(int index) { if (index != CurrentIndex) Equip(index); }
        public float ReloadProgress => Reloading ? 1f - Mathf.Clamp01((_reloadEnd - Time.time) / Current.ReloadTime) : 0f;
        /// <summary>Effective spread in degrees (drives the dynamic crosshair).</summary>
        public float CurrentSpread => Current.Spread + _bloom + (_player.Moving ? 1.2f : 0f) + (_player.Sprinting ? 2f : 0f);

        static readonly Vector3 ViewBase = new Vector3(0.2f, -0.2f, 0.42f);

        PlayerController _player;
        Camera _cam;
        Transform _viewRoot;
        AudioSource _audio;
        Light _flashLight;
        GameObject _flashMesh;
        float _nextFire, _reloadEnd, _bloom, _kick, _switchT = 1f, _flashT, _swayX, _swayY;

        void Awake()
        {
            _player = GetComponent<PlayerController>();
            _cam = _player.Cam;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;

            _viewRoot = Art.Pivot(_cam.transform, ViewBase, "View Model");

            Weapons.Add(new WeaponDef { Name = "PISTOL", Damage = 34, FireInterval = 0.16f, MagSize = 12, MaxReserve = -1, Spread = 0.5f, BloomPerShot = 0.8f, ReloadTime = 1.1f, Recoil = 1.8f, Pitch = 1.1f, Clip = Sfx.Pistol, UnlockWave = 1 });
            Weapons.Add(new WeaponDef { Name = "SHOTGUN", Damage = 17, Pellets = 9, FireInterval = 0.8f, MagSize = 6, MaxReserve = 36, Spread = 5.5f, BloomPerShot = 0f, ReloadTime = 1.9f, Recoil = 6.5f, Pitch = 0.85f, Clip = Sfx.Shotgun, UnlockWave = 3 });
            Weapons.Add(new WeaponDef { Name = "RIFLE", Damage = 26, FireInterval = 0.095f, Auto = true, MagSize = 30, MaxReserve = 180, Spread = 0.7f, BloomPerShot = 0.32f, ReloadTime = 1.6f, Recoil = 1.1f, Pitch = 1f, Clip = Sfx.Rifle, UnlockWave = 5 });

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
            _flashLight.color = new Color(1f, 0.75f, 0.4f);
            _flashLight.range = 9f;
            _flashLight.intensity = 4f;
            _flashLight.enabled = false;
            _flashMesh = Art.Prim(PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * 0.05f, Art.Mat(new Color(1f, 0.6f, 0.2f), 0f, 2.5f), false, "Muzzle Flash");
            _flashMesh.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _flashMesh.SetActive(false);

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

        void Equip(int index)
        {
            if (index < 0 || index >= Weapons.Count || !Weapons[index].Unlocked) return;
            CurrentIndex = index;
            Reloading = false;
            _switchT = 0f;   // view model swings up from below
            for (int i = 0; i < Weapons.Count; i++) Weapons[i].View.SetActive(i == index);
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

            var w = Current;
            if (Input.GetKeyDown(KeyCode.R)) StartReload();

            bool trigger = (w.Auto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0)) || AutoTrigger;
            if (trigger && !Reloading && Time.time >= _nextFire && _switchT > 0.6f)
            {
                if (w.Mag > 0) Fire(w);
                else
                {
                    _nextFire = Time.time + 0.25f;
                    _audio.PlayOneShot(Sfx.Empty, 0.6f);
                    StartReload();
                }
            }
        }

        void StartReload()
        {
            var w = Current;
            if (Reloading || w.Mag >= w.MagSize) return;
            if (!w.InfiniteReserve && w.Reserve <= 0) return;
            Reloading = true;
            _reloadEnd = Time.time + w.ReloadTime;
            _audio.PlayOneShot(Sfx.Reload, 0.7f);
        }

        void FinishReload()
        {
            var w = Current;
            Reloading = false;
            int need = w.MagSize - w.Mag;
            int take = w.InfiniteReserve ? need : Mathf.Min(need, w.Reserve);
            w.Mag += take;
            if (!w.InfiniteReserve) w.Reserve -= take;
        }

        void Fire(WeaponDef w)
        {
            _nextFire = Time.time + w.FireInterval;
            w.Mag--;

            _audio.pitch = w.Pitch * Random.Range(0.95f, 1.05f);
            _audio.PlayOneShot(w.Clip, 0.8f);
            _player.AddRecoil(w.Recoil);
            _player.Shake(w.Recoil * 0.004f);
            _kick = Mathf.Min(1f, _kick + w.Recoil * 0.12f);

            _flashT = 0.05f;
            _flashLight.transform.position = w.Muzzle.position;
            _flashLight.enabled = true;
            _flashMesh.transform.position = w.Muzzle.position;
            _flashMesh.transform.rotation = Random.rotation;
            _flashMesh.SetActive(true);

            float spread = CurrentSpread;
            bool anyHit = false, anyHead = false;
            for (int p = 0; p < w.Pellets; p++)
            {
                // Random direction inside the spread cone (in camera space).
                var r = Random.insideUnitCircle * spread;
                var dir = _cam.transform.rotation * (Quaternion.Euler(r.y, r.x, 0) * Vector3.forward);
                var origin = _cam.transform.position;
                Vector3 end = origin + dir * 120f;

                if (Physics.Raycast(origin, dir, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    var z = hit.collider.GetComponentInParent<Zombie>();
                    if (z != null && !z.IsDead)
                    {
                        bool head = hit.collider.name == "Head";
                        // Falloff: shotgun pellets lose damage with range.
                        float falloff = w.Pellets > 1 ? Mathf.Clamp(1.2f - hit.distance / 25f, 0.25f, 1f) : 1f;
                        z.TakeHit(w.Damage * falloff * (head ? 2f : 1f), hit.point, dir, head);
                        anyHit = true;
                        anyHead |= head;
                    }
                    else
                    {
                        // Spark + dust on the environment.
                        Debris.Burst(hit.point, hit.normal, Art.Mat(new Color(1f, 0.85f, 0.5f), 0f, 3f), 3, 4f, 0.04f);
                        Debris.Burst(hit.point, hit.normal, Art.Mat(new Color(0.4f, 0.38f, 0.35f)), 2, 2f, 0.06f);
                    }
                }
                if (p < 4) Tracer(w.Muzzle.position, end);   // a few tracers are plenty for the shotgun
            }

            _bloom = Mathf.Min(_bloom + w.BloomPerShot, 6f);
            if (anyHit) GameManager.I.Hud.HitMarker(anyHead);
            if (w.Mag == 0) StartReload();
        }

        void Tracer(Vector3 from, Vector3 to)
        {
            var go = new GameObject("Tracer");
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = Art.Unlit;
            lr.positionCount = 2;
            // Start a little along the path so the tracer reads as a streak, not a laser.
            lr.SetPosition(0, Vector3.Lerp(from, to, 0.08f));
            lr.SetPosition(1, to);
            lr.startWidth = 0.025f;
            lr.endWidth = 0.008f;
            lr.startColor = new Color(1f, 0.9f, 0.6f, 0.9f);
            lr.endColor = new Color(1f, 0.7f, 0.3f, 0.1f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<AutoDestroy>().Delay = 0.045f;
        }

        /// <summary>Procedural view-model motion: mouse sway, walk bob, recoil kick, reload dip, switch raise.</summary>
        void AnimateView(float dt, bool active)
        {
            if (active)
            {
                _swayX = Mathf.Lerp(_swayX, -Input.GetAxisRaw("Mouse X") * 0.012f, dt * 8f);
                _swayY = Mathf.Lerp(_swayY, -Input.GetAxisRaw("Mouse Y") * 0.012f, dt * 8f);
            }
            float t = Time.time;
            float bob = _player.Moving ? 1f : 0.15f;
            float speedMul = _player.Sprinting ? 1.6f : 1f;
            var pos = ViewBase
                      + new Vector3(_swayX + Mathf.Cos(t * 7f * speedMul) * 0.008f * bob, _swayY + Mathf.Sin(t * 14f * speedMul) * 0.006f * bob, 0)
                      + new Vector3(0, 0, -_kick * 0.08f)
                      + new Vector3(0, -(1f - _switchT) * 0.35f, 0);

            float reloadDip = Reloading ? Mathf.Sin(ReloadProgress * Mathf.PI) : 0f;
            pos += new Vector3(0, -reloadDip * 0.12f, 0);
            var rot = Quaternion.Euler(-_kick * 12f + reloadDip * 35f, 0, reloadDip * -25f + (_player.Sprinting ? 18f : 0f));

            _viewRoot.localPosition = Vector3.Lerp(_viewRoot.localPosition, pos, dt * 18f);
            _viewRoot.localRotation = Quaternion.Slerp(_viewRoot.localRotation, rot, dt * 18f);
        }

        /// <summary>Builds a blocky gun model under the view root; each gun gets its own silhouette.</summary>
        void BuildView(WeaponDef w)
        {
            var root = Art.Pivot(_viewRoot, Vector3.zero, w.Name);
            var metal = Art.Mat(new Color(0.12f, 0.12f, 0.13f), 0.6f);
            var steel = Art.Mat(new Color(0.3f, 0.31f, 0.33f), 0.7f);
            var wood = Art.Mat(new Color(0.35f, 0.2f, 0.1f), 0.3f);
            var sight = Art.Mat(new Color(0.2f, 1f, 0.3f), 0f, 2f);
            float muzzleZ;

            switch (w.Name)
            {
                case "PISTOL":
                    Art.Box(root, new Vector3(0, 0.02f, 0.05f), new Vector3(0.05f, 0.055f, 0.22f), steel);
                    Art.Box(root, new Vector3(0, -0.06f, -0.02f), new Vector3(0.045f, 0.12f, 0.06f), metal).transform.localRotation = Quaternion.Euler(15, 0, 0);
                    Art.Box(root, new Vector3(0, 0.055f, 0.14f), new Vector3(0.01f, 0.012f, 0.01f), sight);
                    muzzleZ = 0.17f;
                    break;
                case "SHOTGUN":
                    Art.Box(root, new Vector3(0, 0.02f, 0.1f), new Vector3(0.06f, 0.06f, 0.55f), metal);
                    Art.Box(root, new Vector3(0, -0.025f, 0.2f), new Vector3(0.07f, 0.05f, 0.18f), wood);   // pump
                    Art.Box(root, new Vector3(0, -0.03f, -0.22f), new Vector3(0.06f, 0.09f, 0.25f), wood);  // stock
                    Art.Box(root, new Vector3(0, 0.055f, 0.36f), new Vector3(0.012f, 0.012f, 0.012f), sight);
                    muzzleZ = 0.39f;
                    break;
                default: // RIFLE
                    Art.Box(root, new Vector3(0, 0.01f, 0.05f), new Vector3(0.06f, 0.08f, 0.38f), metal);
                    Art.Box(root, new Vector3(0, 0.02f, 0.32f), new Vector3(0.025f, 0.025f, 0.2f), steel);  // barrel
                    Art.Box(root, new Vector3(0, -0.09f, 0.1f), new Vector3(0.04f, 0.12f, 0.06f), steel).transform.localRotation = Quaternion.Euler(-12, 0, 0); // mag
                    Art.Box(root, new Vector3(0, -0.02f, -0.2f), new Vector3(0.05f, 0.08f, 0.16f), metal);   // stock
                    Art.Box(root, new Vector3(0, 0.07f, 0.02f), new Vector3(0.03f, 0.03f, 0.1f), metal);     // scope rail
                    Art.Box(root, new Vector3(0, 0.07f, 0.075f), new Vector3(0.012f, 0.012f, 0.004f), sight);
                    muzzleZ = 0.43f;
                    break;
            }
            // View models never cast shadows (they'd look like floating bricks on the floor).
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            w.Muzzle = Art.Pivot(root, new Vector3(0, 0.02f, muzzleZ), "Muzzle");
            w.View = root.gameObject;
            w.View.SetActive(false);
        }

        void OnDestroy()
        {
            // The flash objects are not parented to the player, clean them up with it.
            if (_flashLight != null) Destroy(_flashLight.gameObject);
            if (_flashMesh != null) Destroy(_flashMesh);
        }
    }
}
