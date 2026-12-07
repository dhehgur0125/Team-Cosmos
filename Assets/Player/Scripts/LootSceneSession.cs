using UnityEngine;
using UnityEngine.SceneManagement;
namespace VoidLast.Player
{
    public static class LootSceneSession
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() { SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded; }
        static void Loaded(Scene scene,LoadSceneMode mode)
        {
            if(Stage2NetworkBootstrap.IsOnline)return;
            int seed=Random.Range(1,int.MaxValue);
            var boxes=new System.Collections.Generic.List<LootContainer>();
            foreach(var root in scene.GetRootGameObjects())boxes.AddRange(root.GetComponentsInChildren<LootContainer>(true));
            LootContainer.SeedAll(boxes,seed);
        }
    }
}
