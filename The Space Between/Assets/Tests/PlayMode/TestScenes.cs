using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheSpaceBetween.Tests
{
    /// <summary>
    /// Loads a scene for a Play Mode test by name, whether or not it is in the active build profile.
    ///
    /// The Windows build profile lists only the game's own scenes and overrides the global scene list, so test scenes
    /// such as animation_Trial, Playtest_Full and Final_Playtest cannot be loaded by name in Play Mode. In the Editor a
    /// scene outside the profile is loaded from its asset instead; in a player the normal load is used.
    /// </summary>
    public static class TestScenes
    {
        public static AsyncOperation Load(string scene)
        {
#if UNITY_EDITOR
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets(scene + " t:Scene"))
                {
                    string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(path) == scene)
                    {
                        return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
                    }
                }
            }
#endif
            return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }
    }
}
