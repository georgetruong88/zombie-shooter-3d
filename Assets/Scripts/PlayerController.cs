using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// First-person controller: mouse look, WASD movement, sprint with stamina, jump,
    /// head-bob, camera shake/recoil, and player health.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public const float MaxHealth = 100f;
        public static float Sensitivity = 2f;   // adjustable from the pause menu with +/- keys

        const float WalkSpeed = 6f, SprintSpeed = 9.5f, JumpHeight = 1.1f, Gravity = 20f;

        public float Health { get; private set; } = MaxHealth;
        public float Stamina { get; private set; } = 1f;
        public bool Dead => Health <= 0f;
        public bool Moving { get; private set; }
        public bool Sprinting { get; private set; }
        public Camera Cam { get; private set; }
        public Transform Head { get; private set; }

        CharacterController _cc;
        AudioSource _voice;
        float _yaw, _pitch, _vy, _recoil, _shake, _bobT, _deathTilt, _nextHurtVoice, _breathT, _stepPhase;
        AudioSource _feet;
        Vector3 _planarVel;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _cc.height = 1.8f;
            _cc.radius = 0.4f;
            _cc.center = Vector3.zero;
            _cc.stepOffset = 0.4f;
            _cc.slopeLimit = 50f;

            // Head pivot (pitch) -> camera (bob/shake offsets).
            Head = Art.Pivot(transform, new Vector3(0, 0.7f, 0), "Head");
            var camGo = new GameObject("Player Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(Head, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.fieldOfView = 75f;
            Cam.nearClipPlane = 0.03f;
            Cam.farClipPlane = 160f;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = Arena.FogColor;
            Cam.allowHDR = true;   // needed for bloom / ACES tonemapping
            // Deferred shading: lots of point lights (lamps, fires, strobes, flashlight, muzzle) stay cheap.
            Cam.renderingPath = GameManager.LowGraphics ? RenderingPath.Forward : RenderingPath.DeferredShading;
            camGo.AddComponent<AudioListener>();

            _voice = gameObject.AddComponent<AudioSource>();
            _voice.spatialBlend = 0f;
            _feet = gameObject.AddComponent<AudioSource>();
            _feet.spatialBlend = 0f;
            _feet.reverbZoneMix = 0.6f;
            _yaw = transform.eulerAngles.y;
        }

        /// <summary>Points the view at a world position (smoke-test bot aim).</summary>
        public void AimAt(Vector3 point)
        {
            var d = point - Head.position;
            _yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -85f, 85f);
        }

        /// <summary>Smoke-test god mode: damage is still shown but health never drops below 1.</summary>
        public bool God;

        /// <summary>Kicks the view upward (weapon recoil); recovers automatically.</summary>
        public void AddRecoil(float degrees) => _recoil = Mathf.Min(_recoil + degrees, 12f);

        /// <summary>Camera shake amplitude in metres.</summary>
        public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        public void TakeDamage(float amount)
        {
            if (Dead) return;
            Health = Mathf.Max(God ? 1f : 0f, Health - amount);
            Shake(0.12f);
            _voice.pitch = Random.Range(0.9f, 1.1f);
            // Recorded pain cry (not on every hit, so it doesn't turn into noise), plus a meaty body hit.
            if (Time.time > _nextHurtVoice)
            {
                _nextHurtVoice = Time.time + 0.8f;
                _voice.PlayOneShot(Sfx.Pick("player_hurt") ?? Sfx.Hurt, 0.8f);
            }
            var thud = Sfx.Pick("impact_flesh");
            if (thud != null) _voice.PlayOneShot(thud, 0.6f);
            var gm = GameManager.I;
            gm.Hud.DamageFlash(amount / 40f);
            if (Dead)
            {
                var scream = Sfx.Pick("player_death");
                if (scream != null) _voice.PlayOneShot(scream, 1f);
                gm.GameOver();
            }
        }

        public bool Heal(float amount)
        {
            if (Health >= MaxHealth) return false;
            Health = Mathf.Min(MaxHealth, Health + amount);
            return true;
        }

        void Update()
        {
            var gm = GameManager.I;
            float dt = Time.deltaTime;
            if (gm == null) return;

            if (gm.State == GameManager.GameState.Bestiary) { ApplyView(dt); return; }

            // Title screen: slow cinematic pan of the arena.
            if (gm.State == GameManager.GameState.Title)
            {
                _yaw += dt * 6f;
                _pitch = 5f;
                ApplyView(dt);
                return;
            }

            // Death: camera slumps to the ground.
            if (Dead)
            {
                _deathTilt = Mathf.MoveTowards(_deathTilt, 1f, dt * 1.5f);
                Head.localPosition = Vector3.Lerp(new Vector3(0, 0.7f, 0), new Vector3(0, -0.6f, 0), _deathTilt);
                Head.localRotation = Quaternion.Euler(_pitch * (1f - _deathTilt) - 20f * _deathTilt, 0, 70f * _deathTilt);
                return;
            }

            if (!gm.InputActive) { ApplyView(dt); return; }

            // --- Look ---
            _yaw += Input.GetAxisRaw("Mouse X") * Sensitivity;
            _pitch -= Input.GetAxisRaw("Mouse Y") * Sensitivity;
            _pitch = Mathf.Clamp(_pitch, -85f, 85f);

            // --- Move ---
            var input = new Vector3(
                (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f),
                0f,
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f));
            if (input.sqrMagnitude > 1f) input.Normalize();

            Sprinting = Input.GetKey(KeyCode.LeftShift) && input.z > 0.1f && Stamina > 0.02f;
            Stamina = Sprinting ? Mathf.Max(0f, Stamina - dt * 0.22f) : Mathf.Min(1f, Stamina + dt * 0.15f);

            var target = Quaternion.Euler(0, _yaw, 0) * input * (Sprinting ? SprintSpeed : WalkSpeed);
            _planarVel = Vector3.MoveTowards(_planarVel, target, (_cc.isGrounded ? 60f : 12f) * dt);

            if (_cc.isGrounded)
            {
                if (_vy < 0f) _vy = -2f;   // stick to ground
                if (Input.GetKeyDown(KeyCode.Space)) _vy = Mathf.Sqrt(2f * JumpHeight * Gravity);
            }
            _vy -= Gravity * dt;
            _cc.Move((_planarVel + Vector3.up * _vy) * dt);

            Moving = _cc.isGrounded && _planarVel.magnitude > 0.5f;
            UpdateBodySounds(dt);
            ApplyView(dt);
        }

        /// <summary>
        /// Footsteps on concrete, synced to the head-bob cycle (one step per half bob period), and panicked
        /// breathing that speeds up as health drops below 35. Also drives the red pain vignette.
        /// </summary>
        void UpdateBodySounds(float dt)
        {
            if (Moving)
            {
                float phase = Mathf.Floor(_bobT / Mathf.PI);
                if (phase != _stepPhase)
                {
                    _stepPhase = phase;
                    var step = Sfx.Pick("step_concrete");
                    if (step != null)
                    {
                        _feet.pitch = Random.Range(0.92f, 1.08f);
                        _feet.PlayOneShot(step, Sprinting ? 0.55f : 0.35f);
                    }
                }
            }

            float low = Mathf.Clamp01(1f - Health / 35f);
            _breathT -= dt;
            if (low > 0f && _breathT <= 0f && !Dead)
            {
                var b = Sfx.Pick("breath_scared");
                if (b != null) _voice.PlayOneShot(b, 0.35f + 0.4f * low);
                _breathT = Mathf.Lerp(2.6f, 1.2f, low);
            }
            PostFX.SetPain(Mathf.Max(low * 0.7f, GameManager.I.Hud.DamageAmount));
        }

        /// <summary>Applies yaw/pitch/recoil to the body and head, and bob/shake to the camera.</summary>
        void ApplyView(float dt)
        {
            _recoil = Mathf.Lerp(_recoil, 0f, dt * 9f);
            transform.rotation = Quaternion.Euler(0, _yaw, 0);
            Head.localRotation = Quaternion.Euler(_pitch - _recoil, 0, 0);

            float speed = _planarVel.magnitude;
            if (Moving) _bobT += dt * speed * 1.7f;
            float bobAmt = Moving ? Mathf.Clamp01(speed / WalkSpeed) : 0f;
            var bob = new Vector3(Mathf.Cos(_bobT) * 0.035f, Mathf.Abs(Mathf.Sin(_bobT)) * 0.05f, 0) * bobAmt;

            _shake = Mathf.MoveTowards(_shake, 0f, dt * 0.6f);
            Cam.transform.localPosition = bob + Random.insideUnitSphere * _shake;
        }
    }
}
