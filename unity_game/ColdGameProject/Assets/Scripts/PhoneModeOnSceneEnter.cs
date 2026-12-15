using UnityEngine;

[DisallowMultipleComponent]
public sealed class PhoneModeOnSceneEnter : MonoBehaviour
{
    private void Start()
    {
        string mode = gameObject.scene.name switch
        {
            SceneNames.MiniGame1 => "game1",
            SceneNames.MiniGame2 => "game2",
            SceneNames.MiniGame3 => "game3",
            _ => null
        };

        if (mode != null)
            NetworkManager.EnsureExists().SendModeToPhones(mode);
    }
}
