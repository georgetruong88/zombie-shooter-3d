using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    public enum ZombieKind { Walker, Runner, Brute, Boss }

    /// <summary>
    /// A blocky zombie built from primitives. Rises from the ground, shambles toward the player
    /// with simple obstacle avoidance and crowd separation, telegraphs a two-handed slam,
    /// takes body/headshot damage, and topples over and sinks when killed.
    /// </summary>
    public class Zombie : MonoBehaviour
    {
        public static readonly List<Zombie> Alive = new List<Zombie>();

        public ZombieKind Kind { get; private set; }
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public bool IsDead { get; private set; }

        CharacterController _cc;
        Collider _headCol;
        Transform _head, _armL, _armR, _legL, _legR, _torso;
        Renderer[] _renderers;
        Material[] _materials;
        Material _flashMat, _bloodMat;
        AudioSource _voice;

        float _speed, _damage, _scale, _attackRange;
        float _attackCd, _attackAnim = -1f, _flashT, _animT, _vy, _rise, _deathT, _groanT, _curSpeed;
        bool _hitPending;
        Vector3 _moveDir, _knock, _riseFrom;
        Quaternion _deathStart;

        /// <summary>Creates a zombie of <paramref name="kind"/> with stats scaled by <paramref name="wave"/>.</summary>
        public static Zombie Spawn(ZombieKind kind, Vector3 feetPos, int wave, Transform parent)
        {
            var go = new GameObject(kind + " Zombie");
            go.transform.SetParent(parent);
            go.transform.position = feetPos;
            var z = go.AddComponent<Zombie>();
            z.Setup(kind, wave);
            return z;
        }

        void Setup(ZombieKind kind, int wave)
        {
            Kind = kind;
            float w = wave - 1;
            Color skin, shirt, pants, eyes;
            switch (kind)
            {
                case ZombieKind.Runner:
                    _scale = 0.92f; MaxHealth = 45 + w * 6; _speed = Mathf.Min(4.3f + w * 0.08f, 5.7f); _damage = 8;
                    skin = new Color(0.55f, 0.6f, 0.45f); shirt = new Color(0.45f, 0.1f, 0.1f); pants = new Color(0.15f, 0.15f, 0.2f); eyes = new Color(1f, 0.15f, 0.1f);
                    break;
                case ZombieKind.Brute:
                    _scale = 1.35f; MaxHealth = 300 + w * 30; _speed = 1.6f + Mathf.Min(w * 0.04f, 0.8f); _damage = 28;
                    skin = new Color(0.38f, 0.45f, 0.35f); shirt = new Color(0.2f, 0.22f, 0.15f); pants = new Color(0.12f, 0.1f, 0.08f); eyes = new Color(1f, 0.5f, 0f);
                    break;
                case ZombieKind.Boss:
                    _scale = 1.9f; MaxHealth = 1400 + w * 120; _speed = 2.4f; _damage = 40;
                    skin = new Color(0.4f, 0.32f, 0.45f); shirt = new Color(0.1f, 0.05f, 0.12f); pants = new Color(0.08f, 0.06f, 0.1f); eyes = new Color(0.8f, 0.2f, 1f);
                    break;
                default:
                    _scale = Random.Range(0.95f, 1.08f); MaxHealth = 68 + w * 10; _speed = Mathf.Min(1.9f + w * 0.1f, 3.4f) * Random.Range(0.9f, 1.1f); _damage = 12;
                    skin = new Color(0.45f, 0.55f, 0.4f) * Random.Range(0.85f, 1.1f); shirt = Color.HSVToRGB(Random.value, 0.4f, 0.3f); pants = new Color(0.18f, 0.2f, 0.28f); eyes = new Color(1f, 0.9f, 0.3f);
                    break;
            }
            Health = MaxHealth;
            // Centre-to-centre reach: player radius + zombie radius + arm length.
            _attackRange = 0.4f + 0.33f * _scale + 0.75f * _scale;
            transform.localScale = Vector3.one * _scale;

            BuildBody(skin, shirt, pants, eyes);

            _cc = gameObject.AddComponent<CharacterController>();
            _cc.height = 1.45f;
            _cc.radius = 0.33f;
            _cc.center = new Vector3(0, 0.725f, 0);
            _cc.stepOffset = 0.3f;
            _cc.minMoveDistance = 0f;
            _cc.enabled = false;   // enabled once fully risen

            _voice = gameObject.AddComponent<AudioSource>();
            _voice.spatialBlend = 1f;
            _voice.minDistance = 2f;
            _voice.maxDistance = 30f;
            _voice.rolloffMode = AudioRolloffMode.Linear;
            _groanT = Random.Range(0.5f, 3f);

            // Rise out of the ground.
            _riseFrom = transform.position - Vector3.up * 1.95f * _scale;
            transform.position = _riseFrom;
            _rise = 0f;

            Alive.Add(this);
        }

        void BuildBody(Color skin, Color shirt, Color pants, Color eyes)
        {
            var skinM = Art.Mat(skin, 0.15f);
            var shirtM = Art.Mat(shirt, 0.05f);
            var pantsM = Art.Mat(pants, 0.05f);
            var eyeM = Art.Mat(eyes, 0f, 4f);
            _flashMat = Art.Mat(new Color(1f, 0.9f, 0.9f), 0f, 1.2f);
            _bloodMat = Art.Mat(new Color(0.35f, 0.02f, 0.02f), 0.6f);

            var t = transform;
            _legL = Art.Pivot(t, new Vector3(-0.12f, 0.8f, 0), "LegL");
            _legR = Art.Pivot(t, new Vector3(0.12f, 0.8f, 0), "LegR");
            Art.Box(_legL, new Vector3(0, -0.4f, 0), new Vector3(0.17f, 0.8f, 0.19f), pantsM);
            Art.Box(_legR, new Vector3(0, -0.4f, 0), new Vector3(0.17f, 0.8f, 0.19f), pantsM);

            _torso = Art.Box(t, new Vector3(0, 1.15f, 0), new Vector3(0.52f, 0.66f, 0.3f), shirtM, false, "Torso").transform;
            Art.Box(t, new Vector3(0.08f, 1.05f, 0.155f), new Vector3(0.18f, 0.2f, 0.01f), _bloodMat);   // wound

            _armL = Art.Pivot(t, new Vector3(-0.34f, 1.42f, 0), "ArmL");
            _armR = Art.Pivot(t, new Vector3(0.34f, 1.42f, 0), "ArmR");
            Art.Box(_armL, new Vector3(0, -0.32f, 0), new Vector3(0.13f, 0.66f, 0.13f), skinM);
            Art.Box(_armR, new Vector3(0, -0.32f, 0), new Vector3(0.13f, 0.66f, 0.13f), skinM);

            // The head keeps its sphere collider: it's the headshot hitbox, sitting above the body capsule.
            var headGo = Art.Prim(PrimitiveType.Sphere, t, new Vector3(0, 1.68f, 0.03f), Vector3.one * 0.36f, skinM, true, "Head");
            _head = headGo.transform;
            _headCol = headGo.GetComponent<Collider>();
            Art.Box(_head, new Vector3(-0.22f, 0.08f, 0.42f), new Vector3(0.16f, 0.09f, 0.08f), eyeM);
            Art.Box(_head, new Vector3(0.22f, 0.08f, 0.42f), new Vector3(0.16f, 0.09f, 0.08f), eyeM);
            Art.Box(_head, new Vector3(0, -0.3f, 0.38f), new Vector3(0.4f, 0.1f, 0.1f), _bloodMat);       // mouth

            if (Kind == ZombieKind.Boss || Kind == ZombieKind.Brute)
            {
                // Hunched shoulder mass so big zombies read differently at a distance.
                Art.Box(t, new Vector3(0, 1.45f, -0.05f), new Vector3(0.75f, 0.2f, 0.35f), shirtM);
            }

            _renderers = GetComponentsInChildren<Renderer>();
            _materials = new Material[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++) _materials[i] = _renderers[i].sharedMaterial;
        }

        /// <summary>Apply bullet damage. Headshots are already multiplied by the caller.</summary>
        public void TakeHit(float damage, Vector3 point, Vector3 dir, bool headshot)
        {
            if (IsDead) return;
            Health -= damage;
            _flashT = 0.06f;
            SetMaterials(true);

            var flat = new Vector3(dir.x, 0, dir.z).normalized;
            float massFactor = Kind == ZombieKind.Boss ? 0.1f : Kind == ZombieKind.Brute ? 0.3f : 1f;
            _knock += flat * damage / 25f * massFactor;

            Debris.Burst(point, -dir, _bloodMat, headshot ? 7 : 4, 3f, 0.06f);
            if (Random.value < 0.5f) Sfx.At(Sfx.Hit, point, 0.6f);

            if (Health <= 0f) Die(headshot);
        }

        void Die(bool headshot)
        {
            IsDead = true;
            Alive.Remove(this);
            _cc.enabled = false;
            _headCol.enabled = false;
            _deathStart = transform.rotation;
            _deathT = 0f;
            SetMaterials(false);

            if (headshot && Kind != ZombieKind.Boss)
            {
                Debris.Burst(_head.position, Vector3.up, _bloodMat, 14, 4f, 0.08f);
                _head.gameObject.SetActive(false);
            }
            _voice.pitch = Kind == ZombieKind.Runner ? 1.2f : Kind == ZombieKind.Walker ? 1f : 0.7f;
            _voice.PlayOneShot(Sfx.Death, 1f);

            // Blood pool decal.
            var pool = Art.Prim(PrimitiveType.Cylinder, transform.parent, transform.position + Vector3.up * 0.01f,
                                new Vector3(1.2f, 0.003f, 1.2f) * _scale, _bloodMat, false, "Blood");
            pool.transform.position += transform.forward * -0.9f * _scale;
            pool.AddComponent<AutoDestroy>().Delay = 25f;

            GameManager.I.OnZombieKilled(this, headshot);
        }

        void SetMaterials(bool flash)
        {
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].sharedMaterial = flash ? _flashMat : _materials[i];
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_flashT > 0f) { _flashT -= dt; if (_flashT <= 0f) SetMaterials(false); }

            if (IsDead) { DeathUpdate(dt); return; }
            if (_rise < 1f) { RiseUpdate(dt); return; }

            var gm = GameManager.I;
            var player = gm != null ? gm.Player : null;
            if (player == null) return;

            // --- Steering ---
            Vector3 to = player.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            Vector3 desired = dist > 0.01f ? to / dist : transform.forward;

            // Obstacle avoidance: if something solid (not a zombie / the player) is ahead, slide along it.
            var eye = transform.position + Vector3.up * 0.7f * _scale;
            if (Physics.SphereCast(eye, 0.3f * _scale, desired, out var hit, 1.8f * _scale, ~0, QueryTriggerInteraction.Ignore)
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
            float targetSpeed = (inRange || _attackAnim >= 0f) ? 0f : _speed;
            _curSpeed = Mathf.MoveTowards(_curSpeed, targetSpeed, dt * 8f);

            // Face the player when close, otherwise face where we're walking.
            var face = inRange ? desired : _moveDir;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), dt * 6f);

            // --- Attack ---
            _attackCd -= dt;
            if (inRange && _attackCd <= 0f && _attackAnim < 0f)
            {
                _attackAnim = 0f;
                _hitPending = true;
                _attackCd = Kind == ZombieKind.Runner ? 0.8f : 1.3f;
                _voice.pitch = Random.Range(0.9f, 1.1f);
                _voice.PlayOneShot(Sfx.Swipe, 0.8f);
            }
            if (_attackAnim >= 0f)
            {
                _attackAnim += dt * (Kind == ZombieKind.Runner ? 2.6f : 1.9f);
                // Damage lands at the slam frame, and only if the player hasn't backed off — so you can dodge.
                if (_hitPending && _attackAnim >= 0.55f)
                {
                    _hitPending = false;
                    if (dist < _attackRange * 1.25f && !player.Dead) player.TakeDamage(_damage);
                }
                if (_attackAnim >= 1f) _attackAnim = -1f;
            }

            // --- Move ---
            if (_cc.isGrounded && _vy < 0f) _vy = -1f;
            _vy -= 20f * dt;
            _knock = Vector3.MoveTowards(_knock, Vector3.zero, dt * 8f);
            _cc.Move((_moveDir * _curSpeed + _knock + Vector3.up * _vy) * dt);

            // --- Groans ---
            _groanT -= dt;
            if (_groanT <= 0f)
            {
                _groanT = Random.Range(3f, 8f);
                _voice.pitch = (Kind == ZombieKind.Runner ? 1.3f : Kind == ZombieKind.Walker ? 1f : 0.65f) * Random.Range(0.9f, 1.1f);
                _voice.PlayOneShot(Sfx.Groans[Random.Range(0, Sfx.Groans.Length)], 0.8f);
            }

            Animate(dt);
        }

        void RiseUpdate(float dt)
        {
            if (_rise == 0f) Debris.Burst(_riseFrom + Vector3.up * 1.95f * _scale, Vector3.up, Art.Mat(new Color(0.22f, 0.18f, 0.14f)), 10, 3f, 0.1f);
            _rise = Mathf.Min(1f, _rise + dt / 1.3f);
            float e = 1f - (1f - _rise) * (1f - _rise);
            transform.position = _riseFrom + Vector3.up * 1.95f * _scale * e;
            // Arms claw upward while climbing out.
            _armL.localRotation = Quaternion.Euler(-160f + Mathf.Sin(_rise * 20f) * 20f, 0, 0);
            _armR.localRotation = Quaternion.Euler(-160f + Mathf.Cos(_rise * 20f) * 20f, 0, 0);
            if (_rise >= 1f)
            {
                _cc.enabled = true;
                // Ignore-collision pairs reset when a collider is toggled, so set it after enabling.
                Physics.IgnoreCollision(_cc, _headCol);
            }
        }

        void Animate(float dt)
        {
            float moveAmt = Mathf.Clamp01(_curSpeed / Mathf.Max(0.1f, _speed));
            _animT += dt * (2f + _speed * 1.4f);
            float swing = Mathf.Sin(_animT) * 32f * moveAmt;
            _legL.localRotation = Quaternion.Euler(swing, 0, 0);
            _legR.localRotation = Quaternion.Euler(-swing, 0, 0);

            // Classic zombie reach (arms forward), with lazy sway.
            float reachL = -80f + Mathf.Sin(_animT * 0.5f) * 8f;
            float reachR = -80f + Mathf.Cos(_animT * 0.5f) * 8f;
            if (_attackAnim >= 0f)
            {
                // Wind up overhead, then slam down.
                float a = _attackAnim;
                float ang = a < 0.4f ? Mathf.Lerp(-80f, -160f, a / 0.4f) : Mathf.Lerp(-160f, -30f, Mathf.Clamp01((a - 0.4f) / 0.3f));
                reachL = reachR = ang;
            }
            _armL.localRotation = Quaternion.Slerp(_armL.localRotation, Quaternion.Euler(reachL, 0, -6f), dt * 14f);
            _armR.localRotation = Quaternion.Slerp(_armR.localRotation, Quaternion.Euler(reachR, 0, 6f), dt * 14f);
            _torso.localRotation = Quaternion.Euler(8f + moveAmt * 6f, 0, Mathf.Sin(_animT * 0.5f) * 5f);
            _head.localRotation = Quaternion.Euler(Mathf.Sin(_animT * 0.7f) * 8f, 0, Mathf.Sin(_animT * 0.35f) * 14f);
        }

        void DeathUpdate(float dt)
        {
            _deathT += dt;
            // Topple backward around the feet with an ease-in fall.
            float t = Mathf.Clamp01(_deathT / 0.6f);
            transform.rotation = _deathStart * Quaternion.Euler(-88f * t * t, 0, 0);
            _armL.localRotation = Quaternion.Slerp(_armL.localRotation, Quaternion.Euler(-170f, 0, -30f), dt * 5f);
            _armR.localRotation = Quaternion.Slerp(_armR.localRotation, Quaternion.Euler(-170f, 0, 30f), dt * 5f);
            if (_deathT > 3f) transform.position += Vector3.down * dt * 0.5f * _scale;   // sink into the ground
            if (_deathT > 5.5f) Destroy(gameObject);
        }

        void OnDestroy() => Alive.Remove(this);
    }
}
