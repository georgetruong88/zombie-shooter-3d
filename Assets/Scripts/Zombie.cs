using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    public enum ZombieKind { Walker, Runner, Brute, Boss }

    /// <summary>
    /// A rigged, animated zombie (glTF models in Resources/Models/Zombies). Rises out of the ground,
    /// shambles or sprints toward the player with obstacle avoidance and crowd separation, telegraphs
    /// its attack with a real attack animation, flinches when shot, and plays a death animation.
    /// Body hits use the CharacterController capsule; headshots use a sphere glued to the head bone.
    /// </summary>
    public class Zombie : MonoBehaviour
    {
        public static readonly List<Zombie> Alive = new List<Zombie>();

        public ZombieKind Kind { get; private set; }
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public bool IsDead { get; private set; }

        const float BaseHeight = 1.8f;   // metres, before the per-kind scale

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

        float _speed, _damage, _scale, _attackRange, _nominalAnimSpeed, _attackDuration;
        float _attackCd, _attackT = -1f, _flinchT, _flashT, _vy, _rise, _deathT, _groanT, _curSpeed, _stepDist;
        bool _hitPending;
        Vector3 _moveDir, _knock, _riseFrom;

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
            switch (kind)
            {
                case ZombieKind.Runner:
                    _scale = Random.Range(0.92f, 1.0f); MaxHealth = 45 + w * 6; _speed = Mathf.Min(4.3f + w * 0.08f, 5.7f); _damage = 8;
                    break;
                case ZombieKind.Brute:
                    _scale = 1.3f; MaxHealth = 300 + w * 30; _speed = 1.6f + Mathf.Min(w * 0.04f, 0.8f); _damage = 28;
                    _tint = new Color(0.62f, 0.72f, 0.6f);
                    break;
                case ZombieKind.Boss:
                    _scale = 1.85f; MaxHealth = 1400 + w * 120; _speed = 2.4f; _damage = 40;
                    _tint = new Color(0.85f, 0.55f, 0.85f);
                    break;
                default:
                    _scale = Random.Range(0.95f, 1.06f); MaxHealth = 68 + w * 10; _speed = Mathf.Min(1.9f + w * 0.1f, 3.4f) * Random.Range(0.9f, 1.1f); _damage = 12;
                    _tint = Color.Lerp(Color.white, new Color(0.8f, 0.9f, 0.8f), Random.value);
                    break;
            }
            Health = MaxHealth;
            _attackRange = 0.4f + 0.3f * _scale + 0.8f * _scale;   // player radius + body + reach
            transform.localScale = Vector3.one * _scale;
            _bloodMat = Art.Mat(new Color(0.28f, 0.01f, 0.01f), 0.75f);

            BuildModel();

            _cc = gameObject.AddComponent<CharacterController>();
            _cc.height = 1.5f;
            _cc.radius = 0.3f;
            _cc.center = new Vector3(0, 0.75f, 0);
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

            // Rise out of the ground.
            _riseFrom = transform.position - Vector3.up * 2f * _scale;
            transform.position = _riseFrom;
            _rise = 0f;

            Alive.Add(this);
        }

        void BuildModel()
        {
            bool runner = Kind == ZombieKind.Runner;
            string path = runner ? "Zombies/zombie_runner" : "Zombies/zombie_walker";
            _model = Instantiate(Models.Prefab(path), transform).transform;
            _model.name = "Model";
            _model.localPosition = Vector3.zero;
            _model.localRotation = Quaternion.identity;
            _clips = Models.Clips(path);

            if (runner)
            {
                _move = Clip("Run"); _attack = Clip("Attack"); _hit = Clip("HitRecieve"); _death = Clip("Death"); _idle = Clip("Idle");
                _nominalAnimSpeed = 4.2f;   // m/s the run cycle was authored for (tuned by eye)
                _attackDuration = 0.65f;
            }
            else
            {
                _move = Clip(Kind == ZombieKind.Walker && Random.value < 0.5f ? "Walk2" : "Walk");
                _attack = Clip(Random.value < 0.75f ? "Attack" : "Headbutt");
                _hit = Clip("Hit_reaction"); _death = Clip(Random.value < 0.5f ? "Die" : "Die2"); _idle = Clip("Idle");
                _nominalAnimSpeed = _move != null && _move.name.EndsWith("Walk2") ? 1.5f : 1.0f;
                _attackDuration = Kind == ZombieKind.Walker ? 1.15f : 1.4f;
            }

            _anim = new ModelAnimator(_model.GetComponentInChildren<Animator>() ?? _model.gameObject.AddComponent<Animator>(), name);
            _anim.Play(_idle, 0f);
            _anim.Evaluate();

            // Normalise the height using the top-of-head bone, so every model stands BaseHeight * scale tall.
            var top = Models.FindDeep(_model, "HeadTop_End") ?? Models.FindDeep(_model, "Head_end") ?? Models.FindDeep(_model, "Head");
            _headBone = Models.FindDeep(_model, runner ? "Head" : "mixamorig:Head");
            if (top != null)
            {
                float h = top.position.y - transform.position.y;
                if (h > 0.05f) _model.localScale *= BaseHeight * _scale / h;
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
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = false;
            }
            _mpb = new MaterialPropertyBlock();
            ApplyTint(_tint);
        }

        AnimationClip Clip(string n) => _clips.TryGetValue(n, out var c) ? c : null;

        /// <summary>glTF shader colour multiplier; used for per-kind tint and the white-hot hit flash.</summary>
        void ApplyTint(Color c)
        {
            foreach (var r in _renderers)
            {
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor("baseColorFactor", c);
                r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Apply bullet damage. Headshots are already multiplied by the caller.</summary>
        public void TakeHit(float damage, Vector3 point, Vector3 dir, bool headshot)
        {
            if (IsDead) return;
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
            if (Health > 0f && damage >= 25f && _attackT < 0f && massFactor >= 1f && _rise >= 1f && Random.value < 0.6f)
            {
                _flinchT = 0.35f;
                _anim.Play(_hit, 0.05f, false);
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
            _anim.Play(_death, 0.1f, false);
            if (headshot && _headBone != null)
                Debris.Burst(_headBone.position, Vector3.up + dir * 0.5f, _bloodMat, 16, 4f, 0.06f);

            _voice.pitch = Kind == ZombieKind.Runner ? 1.1f : Kind == ZombieKind.Walker ? 0.95f : 0.7f;
            var clip = Kind == ZombieKind.Boss || Kind == ZombieKind.Brute ? Sfx.Pick("monster_roar") : Sfx.Pick("zombie_death");
            if (clip != null) _voice.PlayOneShot(clip, 1f);

            Decals.Pool(transform.position, _scale);
            GameManager.I.OnZombieKilled(this, headshot);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _anim.Update(dt);
            if (_flashT > 0f) { _flashT -= dt; if (_flashT <= 0f) ApplyTint(_tint); }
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
            Vector3 desired = dist > 0.01f ? to / dist : transform.forward;

            // Obstacle avoidance: if something solid (not a zombie / the player) is ahead, slide along it.
            var chest = transform.position + Vector3.up * 0.7f * _scale;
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
                _anim.Play(_attack, 0.12f, false);
                _voice.pitch = Random.Range(0.92f, 1.08f) * (_scale > 1.2f ? 0.75f : 1f);
                var a = _scale > 1.2f ? Sfx.Pick("monster_roar") : Sfx.Pick("zombie_attack");
                if (a != null) _voice.PlayOneShot(a, 1f);
            }
            if (_attackT >= 0f)
            {
                _attackT += dt / _attackDuration;
                if (_hitPending && _attackT >= 0.5f)
                {
                    _hitPending = false;
                    if (dist < _attackRange * 1.25f && !player.Dead) player.TakeDamage(_damage);
                }
                if (_attackT >= 1f) _attackT = -1f;
            }

            // --- Locomotion animation, cycle speed matched to ground speed (no foot sliding) ---
            if (_attackT < 0f && _flinchT <= 0f)
            {
                bool moving = _curSpeed > 0.15f;
                _anim.Play(moving ? _move : _idle, 0.25f);
                _anim.Speed = moving ? Mathf.Clamp(_curSpeed / (_nominalAnimSpeed * _scale), 0.4f, 2.2f) : 1f;
            }

            // --- Move ---
            if (_cc.isGrounded && _vy < 0f) _vy = -1f;
            _vy -= 20f * dt;
            _knock = Vector3.MoveTowards(_knock, Vector3.zero, dt * 8f);
            _cc.Move((_moveDir * _curSpeed + _knock + Vector3.up * _vy) * dt);

            // --- Footsteps (dragging feet on asphalt) ---
            _stepDist += _curSpeed * dt;
            float stride = (Kind == ZombieKind.Runner ? 1.4f : 0.8f) * _scale;
            if (_stepDist > stride)
            {
                _stepDist = 0f;
                var step = Sfx.Pick(Kind == ZombieKind.Runner ? "step_concrete" : "step_drag");
                if (step != null) _voice.PlayOneShot(step, Kind == ZombieKind.Runner ? 0.45f : 0.3f * _scale);
            }

            // --- Voice ---
            _groanT -= dt;
            if (_groanT <= 0f)
            {
                _groanT = Random.Range(2.5f, 7f);
                _voice.pitch = (Kind == ZombieKind.Runner ? 1.15f : _scale > 1.2f ? 0.75f : 1f) * Random.Range(0.9f, 1.1f);
                var g = _scale > 1.2f ? Sfx.Pick("monster_roar") : Sfx.Pick(Random.value < 0.6f ? "zombie_moan" : "zombie_growl");
                if (g != null) _voice.PlayOneShot(g, 0.9f);
            }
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
                Debris.Burst(_riseFrom + Vector3.up * 2f * _scale, Vector3.up, Art.Mat(new Color(0.18f, 0.15f, 0.12f)), 12, 3f, 0.08f);
                if (Kind == ZombieKind.Boss) { var r = Sfx.Pick("monster_roar"); if (r != null) _voice.PlayOneShot(r, 1f); }
            }
            _rise = Mathf.Min(1f, _rise + dt / 1.4f);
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
            if (_deathT > 4.5f) transform.position += Vector3.down * dt * 0.4f * _scale;   // sink into the ground
            if (_deathT > 7f) Destroy(gameObject);
        }

        void OnDestroy()
        {
            Alive.Remove(this);
            _anim?.Destroy();
        }
    }
}
