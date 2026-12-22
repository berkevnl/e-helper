namespace EHelper.Core
{
    /// <summary>Copilot tuşuna basılınca yapılacak iş. Adlar config.json'a yazılır.</summary>
    public enum CopilotKeyAction
    {
        /// <summary>Tuşa dokunulmaz; Windows'un kendi davranışı geçerlidir.</summary>
        WindowsDefault,
        OpenApp,
        OpenEHelper,
        NextPerformanceMode,
        Screenshot,
        MuteSound,
        PlayPause,
        KeyboardLight,
        Nothing
    }
}
