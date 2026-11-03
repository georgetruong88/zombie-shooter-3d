using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Player controller: mouse look, WASD movement, sprint with stamina, jump, camera shake/recoil and health.
    /// Third person (default): over-the-right-shoulder orbit camera that pulls in against walls, with a
    /// visible animated survivor (<see cref="ThirdPersonBody"/>). First person: head-bob camera at eye height.
    /// V switches between them (remembered).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public const float MaxHealth = 100f;
        /// <summary>Mouse sensitivity, stored with the other options (Settings menu).</summary>
        public static float Sensitivity { get => Settings.Sensitivity; set => Settings.Sensitivity = value; }

        const float WalkSpeed = 6f, SprintSpeed = 9.5f, JumpHeight = 1.1f, Gravity = 20f;

        public float Health { get; private set; } = MaxHealth;
        public float Stamina { get; private set; } = 1f;
        public bool Dead => Health <= 0f;
        public bool Moving { get; private set; }
        public bool Sprinting { get; private set; }
        public Camera Cam { get; private set; }
        public Transform Head { get; private set; }
        public Vector3 PlanarVelocity => _planarVel;
        public ThirdPersonBody Body { get; private set; }

        /// <summary>Third-person view (true) or first-person (false); persisted.</summary>
        public static bool ThirdPerson = true;
        const string ViewPref = "ZombieShooter.ThirdPerson";
        static readonly Vector3 ShoulderOffset = new Vector3(0.8f, 0.22f, -2.4f);   // camera relative to the head pivot
        const float FpsEye = 0.7f, TpsPivot = 0.55f;
        float _camDist = 2.5f;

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
            Cam.fieldOfView = Settings.Fov;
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

            // The player's own capsule must never block shots/camera rays (they use DefaultRaycastLayers).
            gameObject.layer = 2;   // Ignore Raycast
            ThirdPerson = PlayerPrefs.GetInt(ViewPref, 1) == 1;
            Body = gameObject.AddComponent<ThirdPersonBody>();
            Body.Build(this);
            if (!Body.Ready) ThirdPerson = false;   // Asset Store packs not imported: first person only
            ApplyViewMode();
        }

        /// <summary>Switch between third and first person (V).</summary>
        public void ToggleView()
        {
            if (!Body.Ready) return;
            ThirdPerson = !ThirdPerson;
            PlayerPrefs.SetInt(ViewPref, ThirdPerson ? 1 : 0);
            ApplyViewMode();
        }

        /// <summary>Settings > Field of view changed: re-apply it for the current view.</summary>
        public void ApplyFov() { if (Cam != null) Cam.fieldOfView = ThirdPerson ? Settings.Fov - 5f : Settings.Fov; }

        void ApplyViewMode()
        {
            Head.localPosition = new Vector3(0, ThirdPerson ? TpsPivot : FpsEye, 0);
            Cam.fieldOfView = ThirdPerson ? Settings.Fov - 5f : Settings.Fov;
            Body.SetVisible(ThirdPerson);
            GetComponent<WeaponSystem>()?.SetThirdPerson(ThirdPerson);
        }

        /// <summary>Points the view at a world position (smoke-test bot aim).</summary>
        public void AimAt(Vector3 point)
        {
            // Shots travel along the camera ray, so aim from the camera (it sits off the shoulder in third person).
            var d = point - (ThirdPerson ? Cam.transform.position : Head.position);
            _yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -85f, 85f);
        }

        /// <summary>Smoke-test god mode: damage is still shown but health never drops below 1.</summary>
        public bool God;

        /// <summary>Smoke-test bot movement input (x = strafe, z = forward), added to the keyboard input.</summary>
        public Vector3 BotInput;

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
            Body.PlayHit();
            var thud = Sfx.Pick("impact_flesh");
            if (thud != null) _voice.PlayOneShot(thud, 0.6f);
            var gm = GameManager.I;
            gm.Hud.DamageFlash(amount / 40f);
            if (Dead)
            {
                var scream = Sfx.Pick("player_death");
                if (scream != null) _voice.PlayOneShot(scream, 1f);
                Body.PlayDeath();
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

            // Death: third person watches the body fall (camera drifts back); first person slumps to the ground.
            if (Dead && ThirdPerson)
            {
                _pitch = Mathf.MoveTowards(_pitch, 25f, dt * 10f);
                _camDist = Mathf.MoveTowards(_camDist, 4f, dt);
                ApplyView(dt);
                return;
            }
            if (Dead)
            {
                _deathTilt = Mathf.MoveTowards(_deathTilt, 1f, dt * 1.5f);
                Head.localPosition = Vector3.Lerp(new Vector3(0, 0.7f, 0), new Vector3(0, -0.6f, 0), _deathTilt);
                Head.localRotation = Quaternion.Euler(_pitch * (1f - _deathTilt) - 20f * _deathTilt, 0, 70f * _deathTilt);
                return;
            }

            if (!gm.InputActive) { ApplyView(dt); return; }
            if (Input.GetKeyDown(KeyCode.V)) ToggleView();

            // --- Look ---
            _yaw += Input.GetAxisRaw("Mouse X") * Sensitivity;
            _pitch -= Input.GetAxisRaw("Mouse Y") * Sensitivity * (Settings.InvertY ? -1f : 1f);
            _pitch = Mathf.Clamp(_pitch, -85f, 85f);

            // --- Move ---
            var input = new Vector3(
                (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f),
                0f,
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f));
            input += BotInput;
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
            if (!ThirdPerson)
            {
                Cam.transform.localPosition = bob + Random.insideUnitSphere * _shake;
                return;
            }

            // Over-the-shoulder: sphere-cast from the head pivot to the wanted camera spot and stop short of
            // anything in the way (walls, cars), easing back out when clear.
            float wantDist = Dead ? _camDist : ShoulderOffset.magnitude;
            var dirLocal = ShoulderOffset.normalized;
            var dirWorld = Head.TransformDirection(dirLocal);
            float allowed = wantDist;
            if (Physics.SphereCast(Head.position, 0.22f, dirWorld, out var hit, wantDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Zombie>() == null)
                allowed = Mathf.Max(0.4f, hit.distance - 0.1f);
            _camDist = allowed < _camDist ? allowed : Mathf.MoveTowards(_camDist, allowed, dt * 3f);
            Cam.transform.localPosition = dirLocal * _camDist + Random.insideUnitSphere * _shake;
            Cam.transform.localRotation = Quaternion.identity;
        }
    }
}
