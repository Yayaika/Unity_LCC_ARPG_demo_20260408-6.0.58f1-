#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 編輯器專用的保險：直接 Play 關卡場景時，若 GamingUI 沒有被載入
/// （例如按 Play 那一刻剛好在重新編譯，Editor/StagePlayBootstrap 來不及執行），
/// 就在遊戲開始後立刻疊加載入 GamingUI，並維持關卡為 Active Scene。
/// 正式流程與打包版本不受影響。
/// </summary>
public static class StageDirectPlayFallback
{
    private const string UISceneName = "GamingUI";
    private const string StagePrefix = "Stage";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void LoadUIIfMissing()
    {
        Scene stage = default;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.name == UISceneName) return; // 已經有 GamingUI，正常流程
            if (s.name.StartsWith(StagePrefix)) stage = s;
        }
        if (!stage.IsValid()) return; // 不是從關卡場景直接開始

        Debug.Log($"[StageDirectPlayFallback] 直接執行 {stage.name}，自動疊加載入 {UISceneName}");
        AsyncOperation op = SceneManager.LoadSceneAsync(UISceneName, LoadSceneMode.Additive);
        if (op != null)
        {
            op.completed += _ => { if (stage.isLoaded) SceneManager.SetActiveScene(stage); };
        }
    }
}
#endif
