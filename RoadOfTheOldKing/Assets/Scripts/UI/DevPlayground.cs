#if UNITY_EDITOR || DEVELOPMENT_BUILD || ROTOK_DEV_TOOLS
using System.Collections;
using RoadOfTheOldKing.Progression;
using UnityEngine;

namespace RoadOfTheOldKing.UI
{
    // The editor-only playground (Scenes/Development/Playground, outside the build): a plain scene for testing movement,
    // combat and other development work.
    // Its GameSession keeps its own save slot; on arrival the hero gets the axe, Recall and the rope kit, so everything
    // can be tried at once. Resting at its fire brings the enemies back.
    public sealed class DevPlayground : MonoBehaviour
    {
        private IEnumerator Start()
        {
            while (DevRuntimeCommands.Instance == null || GameSession.Instance == null || GameSession.Instance.IsLoading ||
                   !DevRuntimeCommands.Instance.Alive) yield return null;
            var commands = DevRuntimeCommands.Instance;
            var progress = GameSession.Instance.Progress;
            if (!progress.recallUnlocked) commands.UnlockRecall(); // equips the axe first
            else if (!progress.hasAxe) commands.GiveAxe();
            if (!progress.OwnsTool(WorldTool.RopeKit)) commands.GiveTool(WorldTool.RopeKit);
        }
    }
}
#endif
