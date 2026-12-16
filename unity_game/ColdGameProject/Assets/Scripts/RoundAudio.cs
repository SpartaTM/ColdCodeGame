public static class RoundAudio
{
    public static void PlayFanfare()
    {
        var audio = AudioManager.Instance;
        if (audio != null) audio.PlayFanfare();
    }
}
