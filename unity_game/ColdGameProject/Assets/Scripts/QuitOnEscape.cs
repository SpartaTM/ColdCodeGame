using UnityEngine;
using UnityEngine.InputSystem;

public sealed class QuitOnEscape : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        var shortcut = new GameObject(nameof(QuitOnEscape));
        DontDestroyOnLoad(shortcut);
        shortcut.AddComponent<QuitOnEscape>();
    }

    private void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame != true)
            return;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
