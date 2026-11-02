using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// The player's visible body for third-person view: a Humanoid survivor (City People) driven by
    /// idle/walk/jog/run clips chosen from the actual ground velocity (walk plays backwards when backing up,
    /// the legs turn toward the strafe direction), with an upper body that always aims at the crosshair:
    /// chest twist + pitch, and two-bone IK putting both hands on the gun.
    /// In first person the body still casts a shadow (shadows-only renderers).
    /// </summary>
    public class ThirdPersonBody : MonoBehaviour
    {
        // Ground speeds the clips were authored for (m/s), so feet don't slide.
        const float WalkClipSpeed = 1.47f, JogClipSpeed = 3.2f, RunClipSpeed = 5.6f;
        const float Height = 1.78f;

        public bool Ready { get; private set; }
        /// <summary>Where the gun's grip sits this frame and the direction it points (crosshair).</summary>
        public Vector3 GripPosition { get; private set; }
        public Vector3 AimDirection { get; private set; } = Vector3.forward;
        /// <summary>Diagnostics: hand-to-target distance after IK (metres) and whether LateUpdate ran.</summary>
        public string DebugIK { get; private set; } = "(not run)";

        PlayerController _player;
        Transform _model, _hips, _spine, _chest, _neck;
        Transform _armR, _foreR, _handR, _armL, _foreL, _handL;
        ModelAnimator _anim;
        ZombieRoster _roster;
        Renderer[] _renderers;
        float _legYaw, _hitT = -1f;
        bool _dead, _visible = true;

        public void Build(PlayerController player)
        {
            _player = player;
            _roster = ZombieRoster.Instance;
            if (_roster == null || _roster.PlayerPrefab == null || _roster.PlayerIdle == null) return;

            _model = Instantiate(_roster.PlayerPrefab, transform).transform;
            _model.name = "Body";
            // CharacterController is centred on the root: feet are half its height below.
            _model.localPosition = new Vector3(0f, -0.9f, 0f);
            _model.localRotation = Quaternion.identity;
            foreach (var mb in _model.GetComponentsInChildren<MonoBehaviour>()) DestroyImmediate(mb);   // demo autoplayer
            foreach (var c in _model.GetComponentsInChildren<Collider>()) Destroy(c);

            var animator = _model.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) { Destroy(_model.gameObject); return; }
            animator.runtimeAnimatorController = null;
            _anim = new ModelAnimator(animator, "Player Body");
            _anim.Play(_roster.PlayerIdle, 0f);
            _anim.Evaluate();

            Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
            _hips = B(HumanBodyBones.Hips); _spine = B(HumanBodyBones.Spine);
            _chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? _spine;
            _neck = B(HumanBodyBones.Neck);
            _armR = B(HumanBodyBones.RightUpperArm); _foreR = B(HumanBodyBones.RightLowerArm); _handR = B(HumanBodyBones.RightHand);
            _armL = B(HumanBodyBones.LeftUpperArm); _foreL = B(HumanBodyBones.LeftLowerArm); _handL = B(HumanBodyBones.LeftHand);

            // Normalise height (head bone ~0.89 of standing height).
            var head = B(HumanBodyBones.Head);
            float feet = _model.position.y;
            if (head != null && head.position.y - feet > 0.1f) _model.localScale *= 0.89f * Height / (head.position.y - feet);

            _renderers = _model.GetComponentsInChildren<Renderer>();
            foreach (var r in _renderers) if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            Ready = true;
        }

        /// <summary>Third person: fully visible. First person: shadow only (you still see your shadow).</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (_renderers == null) return;
            foreach (var r in _renderers)
                r.shadowCastingMode = visible ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        public void PlayHit()
        {
            if (!Ready || _dead || _roster.Hit.Length == 0) return;
            _hitT = 0.35f;
        }

        public void PlayDeath()
        {
            if (!Ready || _dead) return;
            _dead = true;
            var clip = ZombieRoster.Pick(_roster.Death);
            _anim.Speed = 1f;
            if (clip != null) _anim.Play(clip, 0.15f, false);
        }

        void Update()
        {
            if (!Ready) return;
            float dt = Time.deltaTime;
            _anim.Update(dt);
            if (_dead) return;

            // Locomotion from the controller's actual planar velocity, in the body's facing frame.
            var vel = _player.PlanarVelocity;
            float speed = vel.magnitude;
            var local = transform.InverseTransformDirection(vel);
            bool backwards = local.z < -0.3f * speed;
            // Legs turn toward the strafe direction (upper body counter-twists in LateUpdate to keep aiming).
            float targetLeg = 0f;
            if (speed > 0.3f)
            {
                float ang = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                if (backwards) ang = Mathf.DeltaAngle(180f, ang);
                targetLeg = Mathf.Clamp(ang, -70f, 70f);
            }
            _legYaw = Mathf.MoveTowardsAngle(_legYaw, targetLeg, dt * 360f);
            _model.localRotation = Quaternion.Euler(0f, _legYaw, 0f);

            AnimationClip clip; float rate;
            if (speed < 0.3f) { clip = _roster.PlayerIdle; rate = 1f; }
            else if (speed < 4.5f) { clip = _roster.PlayerWalk; rate = speed / WalkClipSpeed; }
            else if (speed < 7.5f) { clip = _roster.PlayerJog ?? _roster.PlayerWalk; rate = speed / JogClipSpeed; }
            else { clip = _roster.PlayerRun ?? _roster.PlayerJog; rate = speed / RunClipSpeed; }
            _anim.Play(clip, 0.2f);
            _anim.Speed = (backwards ? -1f : 1f) * Mathf.Clamp(rate, 0.3f, 2.5f);
            _hitT -= dt;
        }

        /// <summary>After animation: aim the upper body at the crosshair and put both hands on the gun.</summary>
        void LateUpdate()
        {
            if (!Ready || _dead || _chest == null) return;
            var cam = _player.Cam.transform;
            var w = _player.GetComponent<WeaponSystem>();
            bool longGun = w != null && w.Current.Length > 0.5f;

            // Aim point: what the crosshair is on (or far ahead).
            Vector3 aimPoint = Physics.Raycast(cam.position, cam.forward, out var hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point : cam.position + cam.forward * 200f;

            // Torso: undo the legs' strafe turn and tilt with the aim pitch (split over spine and chest).
            var fwdFlat = Vector3.ProjectOnPlane(aimPoint - _chest.position, Vector3.up);
            float pitch = Vector3.SignedAngle(fwdFlat, aimPoint - _chest.position, transform.right);
            var twist = Quaternion.AngleAxis(-_legYaw * 0.5f, Vector3.up);
            if (_spine != null && _spine != _chest) _spine.rotation = twist * Quaternion.AngleAxis(pitch * 0.4f, transform.right) * _spine.rotation;
            _chest.rotation = twist * Quaternion.AngleAxis(pitch * 0.6f, transform.right) * _chest.rotation;
            if (_hitT > 0f) _chest.rotation = Quaternion.AngleAxis(-12f * _hitT / 0.35f, transform.right) * _chest.rotation;   // flinch

            // Gun hold: grip in front of the right shoulder, pointing at the aim point.
            var right = transform.right;
            var shoulderLine = _chest.position + right * 0.17f + Vector3.up * 0.08f;
            AimDirection = (aimPoint - shoulderLine).normalized;
            float reach = longGun ? 0.25f : 0.42f;   // rifles tucked to the shoulder, pistol extended (arms are ~0.52 m)
            GripPosition = shoulderLine + AimDirection * reach - Vector3.up * (longGun ? 0.04f : 0.02f);
            var leftTarget = longGun ? GripPosition + AimDirection * (w.Current.Length * 0.28f) - right * 0.05f
                                     : GripPosition - right * 0.04f + AimDirection * 0.02f;

            var down = Vector3.down;
            TwoBone(_armR, _foreR, _handR, GripPosition, _armR.position + down * 0.4f + right * 0.25f - AimDirection * 0.1f);
            TwoBone(_armL, _foreL, _handL, leftTarget, _armL.position + down * 0.4f - right * 0.3f);
            if (SmokeTest.Active) DebugIK = $"R err={Vector3.Distance(_handR.position, GripPosition):0.00} L err={Vector3.Distance(_handL.position, leftTarget):0.00} " +
                      $"armLen={Vector3.Distance(_armR.position, _foreR.position) + Vector3.Distance(_foreR.position, _handR.position):0.00} " +
                      $"shoulderToGrip={Vector3.Distance(_armR.position, GripPosition):0.00} handY={_handR.position.y - transform.position.y:0.00}";
        }

        /// <summary>
        /// Analytic two-bone IK: bend the elbow toward <paramref name="hint"/> so the end bone reaches <paramref name="target"/>.
        /// </summary>
        static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
        {
            if (upper == null || lower == null || end == null) return;
            var s = upper.position;
            float a = Vector3.Distance(s, lower.position), b = Vector3.Distance(lower.position, end.position);
            var toT = target - s;
            float d = Mathf.Clamp(toT.magnitude, 0.01f, a + b - 0.001f);
            var dir = toT.normalized;
            var axis = Vector3.Cross(dir, hint - s);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(dir, Vector3.down);
            axis.Normalize();
            float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            var elbow = s + Quaternion.AngleAxis(Mathf.Acos(cosA) * Mathf.Rad2Deg, axis) * dir * a;
            upper.rotation = Quaternion.FromToRotation(lower.position - s, elbow - s) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, s + dir * d - lower.position) * lower.rotation;
        }

        void OnDestroy() => _anim?.Destroy();
    }
}
