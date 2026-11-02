using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Humanoid zombie bodies and shared zombie animations imported from the Unity Asset Store packs
    /// (see CREDITS.md). All are Mecanim Humanoid rigs, so any clip plays on any body via retargeting.
    /// Lives at Assets/Resources/ZombieRoster.asset; filled by Editor/AssetStoreSetup.
    /// </summary>
    public class ZombieRoster : ScriptableObject
    {
        [System.Serializable]
        public class Body
        {
            public string Name;            // bestiary label, e.g. "ELDERLY WOMAN"
            public GameObject Prefab;
            public bool Female;
            public ZombieAge Age;          // Adult unless the body itself is a child or elderly person
            public bool Civilian;          // freshly turned person (gets the corpse-pallor tint)
            public float Height = 1f;      // relative to an adult (children ~0.7)
        }

        public Body[] Bodies = new Body[0];
        public AnimationClip[] Walk = new AnimationClip[0], Run = new AnimationClip[0], Attack = new AnimationClip[0],
                               Hit = new AnimationClip[0], Death = new AnimationClip[0], Idle = new AnimationClip[0];
        /// <summary>Steady human slow walks (City People); zombified in code with a hunch and reaching arms.</summary>
        public AnimationClip[] ShambleMale = new AnimationClip[0], ShambleFemale = new AnimationClip[0];

        /// <summary>Third-person player character (a City People survivor) and its human locomotion clips.</summary>
        public GameObject PlayerPrefab;
        public AnimationClip PlayerIdle, PlayerWalk, PlayerJog, PlayerRun;

        static ZombieRoster _instance;
        static bool _loaded;

        /// <summary>The roster, or null if the Asset Store packs haven't been imported.</summary>
        public static ZombieRoster Instance
        {
            get
            {
                if (!_loaded) { _instance = Resources.Load<ZombieRoster>("ZombieRoster"); _loaded = true; }
                return _instance != null && _instance.Bodies.Length > 0 && _instance.Walk.Length > 0 ? _instance : null;
            }
        }

        public static AnimationClip Pick(AnimationClip[] clips) => clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;
    }
}
