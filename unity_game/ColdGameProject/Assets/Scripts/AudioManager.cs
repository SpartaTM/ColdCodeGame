using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class AudioManager : MonoBehaviour
{
    private const float MusicVolume = 0.28f;
    private const float FadeSeconds = 0.9f;
    private const string AudioPath = "ColdGameAudio/";

    public static AudioManager Instance { get; private set; }

    private readonly AudioSource[] music = new AudioSource[2];
    private readonly float[] gains = new float[2];
    private readonly float[] fadeStart = new float[2];
    private readonly HashSet<Button> subscribedButtons = new HashSet<Button>();
    private AudioSource sfx;
    private AudioClip click;
    private AudioClip fanfare;
    private int activeTrack = -1;
    private float fadeElapsed = FadeSeconds;
    private float duckGain = 1f;
    private double duckUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
            new GameObject(nameof(AudioManager)).AddComponent<AudioManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        for (int i = 0; i < music.Length; i++)
        {
            music[i] = CreateSource(true);
            music[i].volume = 0f;
        }

        sfx = CreateSource(false);
        sfx.volume = 0.75f;
        click = Resources.Load<AudioClip>(AudioPath + "sfx_click");
        fanfare = Resources.Load<AudioClip>(AudioPath + "sfx_fanfare");
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private AudioSource CreateSource(bool loop)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        return source;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        foreach (var button in subscribedButtons)
            if (button != null) button.onClick.RemoveListener(PlayClick);
        Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        string track = scene.name switch
        {
            "TitleScene" or "IntroCutsceneScene" => "bgm_title",
            "LobbyScene" or "MiniGame1Scene" => "bgm_game1",
            "ChimneyCutsceneScene" => "bgm_chimney",
            "MiniGame2Scene" => "bgm_game2",
            "BalloonsCutsceneScene" or "MiniGame3Scene" or "FinalScene" => "bgm_game3",
            _ => null
        };
        Crossfade(track == null ? null : Resources.Load<AudioClip>(AudioPath + track));

        subscribedButtons.RemoveWhere(button => button == null);
        foreach (var root in scene.GetRootGameObjects())
        foreach (var button in root.GetComponentsInChildren<Button>(true))
            if (subscribedButtons.Add(button)) button.onClick.AddListener(PlayClick);
    }

    private void Crossfade(AudioClip clip)
    {
        if (activeTrack >= 0 && music[activeTrack].clip == clip) return;
        int target = -1;
        if (clip != null)
        {
            target = System.Array.FindIndex(music, source => source.clip == clip && source.isPlaying);
            if (target < 0)
            {
                target = gains[0] <= gains[1] ? 0 : 1;
                music[target].Stop();
                gains[target] = 0f;
                music[target].volume = 0f;
                music[target].clip = clip;
                music[target].Play();
            }
        }

        activeTrack = target;
        gains.CopyTo(fadeStart, 0);
        fadeElapsed = 0f;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float duckTarget = AudioSettings.dspTime < duckUntil ? 0.58f : 1f;
        duckGain = Mathf.MoveTowards(duckGain, duckTarget, dt * (duckTarget < duckGain ? 5f : 2f));

        fadeElapsed = Mathf.Min(fadeElapsed + dt, FadeSeconds);
        float blend = Mathf.SmoothStep(0f, 1f, fadeElapsed / FadeSeconds);
        for (int i = 0; i < music.Length; i++)
        {
            gains[i] = Mathf.Lerp(fadeStart[i], i == activeTrack ? 1f : 0f, blend);
            music[i].volume = MusicVolume * gains[i] * duckGain;
            if (i != activeTrack && fadeElapsed >= FadeSeconds && music[i].clip != null)
            {
                music[i].Stop();
                music[i].clip = null;
            }
        }
    }

    private void PlayClick()
    {
        if (click != null) sfx.PlayOneShot(click, 0.55f);
    }

    public void PlayFanfare()
    {
        if (fanfare == null) return;
        sfx.clip = fanfare;
        sfx.Play();
        duckUntil = AudioSettings.dspTime + fanfare.length;
    }
}
