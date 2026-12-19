using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

/// <summary>
/// 編輯器專用：直接按 Play 執行 Stage 關卡場景時，若 GamingUI 沒有開著，
/// 就在進入 Play 之前自動把 GamingUI 疊加開啟，離開 Play 後再自動關閉。
///
/// 為什麼要在進入 Play「之前」開：
/// 1. 關卡相機輸出到 GameView.renderTexture，要靠 GamingUI 才顯示到畫面。
/// 2. PlayerCtrl.OnEnable 會在生成當下抓取 GameManager.UpdatePlayerHPBar，
///    GamingUI 的血條必須比玩家先註冊，否則之後血條不會更新。
/// 3. SettingsManager 也在 GamingUI 裡。
///
/// 正式流程（主選單 → LoadCover → GamingUI + Stage）不受影響，打包後也不會包含此腳本。
/// 可從選單 Tools/Stage Play 自動載入 GamingUI 開關。
/// </summary>
[InitializeOnLoad]
public static class StagePlayBootstrap
{
    private const string UIScenePath = "Assets/Scenes/GamingUI.unity";
    private const string StagePrefix = "Stage";
    private const string MenuPath = "Tools/Stage Play 自動載入 GamingUI";
    private const string EnabledKey = "StagePlayBootstrap.Enabled";
    private const string AddedKey = "StagePlayBootstrap.AddedUIScene";

    private static bool Enabled
    {
        get => EditorPrefs.GetBool(EnabledKey, true);
        set => EditorPrefs.SetBool(EnabledKey, value);
    }

    static StagePlayBootstrap()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem(MenuPath)]
    private static void Toggle() => Enabled = !Enabled;

    [MenuItem(MenuPath, true)]
    private static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            SessionState.SetBool(AddedKey, false);
            if (!Enabled || !IsAnyStageOpen() || IsSceneOpen(UIScenePath)) return;

            Scene active = SceneManager.GetActiveScene();
            Scene ui = EditorSceneManager.OpenScene(UIScenePath, OpenSceneMode.Additive);
            if (!ui.IsValid()) return;

            // 和正式流程一樣：GamingUI 在前，關卡維持為 Active Scene
            EditorSceneManager.MoveSceneBefore(ui, SceneManager.GetSceneAt(0));
            SceneManager.SetActiveScene(active);
            SessionState.SetBool(AddedKey, true);
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            if (!SessionState.GetBool(AddedKey, false)) return;
            SessionState.SetBool(AddedKey, false);

            Scene ui = SceneManager.GetSceneByPath(UIScenePath);
            if (ui.IsValid() && ui.isLoaded && !ui.isDirty && SceneManager.sceneCount > 1)
            {
                EditorSceneManager.CloseScene(ui, true);
            }
        }
    }

    private static bool IsAnyStageOpen()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.isLoaded && s.name.StartsWith(StagePrefix)) return true;
        }
        return false;
    }

    private static bool IsSceneOpen(string path)
    {
        Scene s = SceneManager.GetSceneByPath(path);
        return s.IsValid() && s.isLoaded;
    }
}
