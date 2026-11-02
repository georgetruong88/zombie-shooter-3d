using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZombieShooter.EditorTools
{
    /// <summary>
    /// Batch-mode helper: logs what each imported model under Assets/Resources/Models looks like
    /// (bounds, hierarchy, renderers/shaders, animation clips) so code can be wired to real data.
    /// CLI: Unity -batchmode -quit -projectPath . -executeMethod ZombieShooter.EditorTools.ModelInspector.Dump
    /// </summary>
    public static class ModelInspector
    {
        [MenuItem("Zombie Shooter/Dump Model Info")]
        public static void Dump()
        {
            var sb = new StringBuilder("[Models]\n");
            foreach (var guid in AssetDatabase.FindAssets("", new[] { "Assets/Resources/Models" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".glb")) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
                sb.AppendLine($"== {path}  importer={AssetImporter.GetAtPath(path)?.GetType().Name} main={root}");
                if (root == null) continue;

                var inst = Object.Instantiate(root);
                var rends = inst.GetComponentsInChildren<Renderer>();
                var b = rends.Length > 0 ? rends[0].bounds : new Bounds();
                foreach (var r in rends) b.Encapsulate(r.bounds);
                sb.AppendLine($"   bounds center={b.center} size={b.size}");
                sb.AppendLine("   root comps: " + string.Join(", ", inst.GetComponents<Component>().Select(c => c.GetType().Name)));
                sb.AppendLine("   children: " + string.Join(", ", inst.GetComponentsInChildren<Transform>().Take(14).Select(t => t.name + (t.localScale != Vector3.one ? $"(s{t.localScale.x:0.##})" : ""))));
                if (path.Contains("rig_") || path.Contains("survivor"))
                {
                    foreach (var r in rends) sb.AppendLine($"   R '{r.name}' parent='{r.transform.parent?.name}' bounds c={r.bounds.center} s={r.bounds.size}");
                    foreach (var t in inst.GetComponentsInChildren<Transform>().Where(t => t.GetComponent<Renderer>() == null).Take(40))
                        sb.AppendLine($"   T {t.name} pos={inst.transform.InverseTransformPoint(t.position)}");
                }
                foreach (var r in rends.Take(6))
                    sb.AppendLine($"   renderer {r.GetType().Name} '{r.name}' mats=[{string.Join(", ", r.sharedMaterials.Select(m => m ? m.name + ":" + m.shader.name + (m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") ? "+TEX" : "") : "null"))}]");
                foreach (var m in rends.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Take(3))
                    sb.AppendLine($"   texslots {m.name}: " + string.Join(", ", m.GetTexturePropertyNames().Select(n => n + "=" + (m.GetTexture(n) ? m.GetTexture(n).name : "-"))));
                var anim = inst.GetComponentInChildren<Animation>();
                var animator = inst.GetComponentInChildren<Animator>();
                sb.AppendLine($"   Animation={(anim ? anim.GetClipCount().ToString() : "none")} Animator={(animator ? (animator.runtimeAnimatorController ? animator.runtimeAnimatorController.name : "no controller") : "none")}");
                foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                    sb.AppendLine($"   clip '{clip.name}' len={clip.length:0.00}s legacy={clip.legacy} loop={clip.isLooping}");
                Object.DestroyImmediate(inst);
            }
            Debug.Log(sb.ToString());
        }
    }
}
