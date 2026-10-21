using UnityEngine;

namespace ZombieShooter
{
    public enum PickupKind { Health, Ammo }

    /// <summary>Spinning, glowing health kit or ammo box dropped by zombies. Collected by walking over it.</summary>
    public class Pickup : MonoBehaviour
    {
        const float Lifetime = 20f;

        PickupKind _kind;
        float _life = Lifetime, _seed;
        Vector3 _base;
        Transform _visual;

        public static void Drop(PickupKind kind, Vector3 pos, Transform parent)
        {
            var go = new GameObject(kind + " Pickup");
            go.transform.SetParent(parent);
            go.transform.position = new Vector3(pos.x, 0f, pos.z);
            var p = go.AddComponent<Pickup>();
            p._kind = kind;
            p.Build();
        }

        void Build()
        {
            _base = transform.position + Vector3.up * 0.55f;
            _seed = Random.value * 10f;
            _visual = Art.Pivot(transform, Vector3.up * 0.55f, "Visual");
            if (_kind == PickupKind.Health)
            {
                Art.Box(_visual, Vector3.zero, new Vector3(0.5f, 0.35f, 0.35f), Art.Mat(new Color(0.9f, 0.9f, 0.9f), 0.4f, 0.3f));
                var red = Art.Mat(new Color(1f, 0.1f, 0.1f), 0.2f, 2f);
                Art.Box(_visual, new Vector3(0, 0, 0.18f), new Vector3(0.28f, 0.08f, 0.01f), red);
                Art.Box(_visual, new Vector3(0, 0, 0.18f), new Vector3(0.08f, 0.28f, 0.01f), red);
                Art.Box(_visual, new Vector3(0, 0, -0.18f), new Vector3(0.28f, 0.08f, 0.01f), red);
                Art.Box(_visual, new Vector3(0, 0, -0.18f), new Vector3(0.08f, 0.28f, 0.01f), red);
            }
            else
            {
                Art.Box(_visual, Vector3.zero, new Vector3(0.55f, 0.3f, 0.32f), Art.Mat(new Color(0.25f, 0.3f, 0.15f), 0.3f));
                Art.Box(_visual, new Vector3(0, 0.04f, 0), new Vector3(0.56f, 0.06f, 0.33f), Art.Mat(new Color(1f, 0.8f, 0.1f), 0.2f, 2f));
            }
            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(_visual, false);
            light.type = LightType.Point;
            light.range = 3f;
            light.intensity = 1.5f;
            light.color = _kind == PickupKind.Health ? new Color(1f, 0.3f, 0.3f) : new Color(1f, 0.85f, 0.3f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _life -= dt;
            _visual.position = _base + Vector3.up * Mathf.Sin(Time.time * 3f + _seed) * 0.12f;
            _visual.Rotate(0, 90f * dt, 0, Space.World);
            // Blink during the last 5 seconds.
            if (_life < 5f) _visual.gameObject.SetActive(Mathf.Repeat(_life * 4f, 1f) > 0.3f);
            if (_life <= 0f) { Destroy(gameObject); return; }

            var gm = GameManager.I;
            var player = gm != null ? gm.Player : null;
            if (player == null || player.Dead) return;
            var d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 1.4f * 1.4f) return;

            if (_kind == PickupKind.Health)
            {
                if (!player.Heal(35f)) return;   // full health: leave it for later
                gm.Hud.Popup("+35 HEALTH", new Color(1f, 0.4f, 0.4f));
            }
            else
            {
                gm.Weapons.AddAmmo(0.35f);
                gm.Hud.Popup("+AMMO", new Color(1f, 0.85f, 0.3f));
            }
            Sfx.At(Sfx.Pickup, transform.position, 0.8f);
            Destroy(gameObject);
        }
    }
}
