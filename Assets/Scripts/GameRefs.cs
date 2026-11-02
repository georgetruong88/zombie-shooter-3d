using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace ZombieShooter
{
    /// <summary>
    /// Asset references that runtime-built objects need but cannot find on their own in a player build.
    /// Lives at Assets/Resources/GameRefs.asset (created by Editor/ProjectSetup).
    /// </summary>
    public class GameRefs : ScriptableObject
    {
        /// <summary>Shaders/textures used by the post-processing stack; a PostProcessLayer added from code must be given these.</summary>
        public PostProcessResources PostProcessResources;
    }
}
