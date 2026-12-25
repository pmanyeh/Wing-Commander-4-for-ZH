using System;
using System.IO;

// Everything the launcher can set. The player's ini wins over the main one, as in the patch.
internal sealed class Settings
{
    internal static readonly string[] Devices = { "鍵盤", "滑鼠", "搖桿／手把" };
    readonly string game;
    int savedDevice;
    readonly bool savedWheel;
    internal int Device, Opacity, Mouse, Stick, Range, Sensitivity;
    internal bool Invert, Wheel, Relative, Windowed, DisableIme, SmoothGui, SmoothHud, Music, SourceMovies;

    internal Settings(string folder)
    {
        game = folder;
        string player = Installation.PlayerSettings(game), main = Installation.MainSettings(game);
        Func<string, string, int, int, int, int> read = (section, name, fallback, low, high) => {
            int value;
            if (!Int32.TryParse(Installation.Get(player, section, name) ?? Installation.Get(main, section, name), out value)) value = fallback;
            return Math.Max(low, Math.Min(high, value));
        };
        Func<string, bool> on = name => (Installation.Get(main, "MAIN", name) ?? "1") != "0";
        Device = savedDevice = Installation.ReadDevice(game);
        Opacity = read("WC4_ZH", "RADIO_OPACITY", 55, 0, 100);
        Relative = read("WC4_ZH", "RELATIVE_MOUSE", 0, 0, 1) == 1;
        Sensitivity = read("WC4_ZH", "MOUSE_SENSITIVITY", 100, 25, 200);
        DisableIme = read("WC4_ZH", "DISABLE_IME", 1, 0, 1) == 1;
        Mouse = read("MOUSE", "DEAD_ZONE", 2, 0, 10);
        Range = read("MOUSE", "AXIS_LIMIT_PERCENTAGE", 100, 10, 100);
        Invert = read("MOUSE", "INVERT_Y_AXIS", 0, 0, 1) == 1;
        Wheel = savedWheel = Installation.WheelThrottle(player);
        Stick = read("MAIN", "DEAD_ZONE", 2, 0, 10);
        Windowed = read("MAIN", "WINDOWED", 0, 0, 1) == 1;
        SmoothGui = on("ENABLE_LINEAR_UPSCALING_GUI");
        SmoothHud = on("ENABLE_LINEAR_UPSCALING_COCKPIT_HUD");
        Music = on("ENABLE_MUSIC_ENHANCEMENTS");
        SourceMovies = Installation.SourceMovies(game);
    }

    static string Set(string text, string section, string name, int value) { return Installation.Set(text, section, name, value.ToString()); }
    static string Set(string text, string section, string name, bool value) { return Set(text, section, name, value ? 1 : 0); }

    internal void SaveFlight()
    {
        Installation.Idle();
        // Read again: the game may have changed other keys since the dialog opened.
        string text = Installation.PlayerSettings(game);
        text = Set(text, "WC4_ZH", "RADIO_OPACITY", Opacity);
        text = Set(text, "WC4_ZH", "RELATIVE_MOUSE", Relative);
        text = Set(text, "WC4_ZH", "MOUSE_SENSITIVITY", Sensitivity);
        text = Set(text, "MOUSE", "DEAD_ZONE", Mouse);
        text = Set(text, "MOUSE", "AXIS_LIMIT_PERCENTAGE", Range);
        text = Set(text, "MOUSE", "INVERT_Y_AXIS", Invert);
        text = Set(text, "MAIN", "DEAD_ZONE", Stick);
        text = Wheel == savedWheel ? Installation.DefaultWheel(text) : Installation.SetWheel(text, Wheel);
        if (Device != savedDevice) Installation.WriteDevice(game, savedDevice, Device);
        try { Installation.WritePlayerSettings(game, text); }
        catch
        {
            if (Device != savedDevice) Installation.WriteDevice(game, Device, savedDevice);
            throw;
        }
        savedDevice = Device;
    }

    internal void SaveGame()
    {
        Installation.Idle();
        string before = Installation.MainSettings(game), main = before, player = Installation.PlayerSettings(game);
        main = Set(main, "MAIN", "ENABLE_LINEAR_UPSCALING_GUI", SmoothGui);
        main = Set(main, "MAIN", "ENABLE_LINEAR_UPSCALING_COCKPIT_HUD", SmoothHud);
        main = Set(main, "MAIN", "ENABLE_MUSIC_ENHANCEMENTS", Music);
        main = Installation.Set(main, "MOVIES", "PATH", (SourceMovies ? Installation.SourceFolder : Installation.UpscaledFolder) + "\\");
        player = Set(player, "MAIN", "WINDOWED", Windowed);
        player = Set(player, "WC4_ZH", "DISABLE_IME", DisableIme);
        Installation.WriteMainSettings(game, main);
        try { Installation.WritePlayerSettings(game, player); }
        catch { Installation.WriteMainSettings(game, before); throw; }
    }
}

internal static partial class Installation
{
    internal static string LogFile(string game) { return Path.Combine(game, "wc4w_en.log"); }
    internal static string MainSettings(string game) { return ReadIni(game, MainIni); }
    internal static string PlayerSettings(string game) { return ReadIni(game, PlayerIni); }
    internal static void WriteMainSettings(string game, string text) { WriteIni(game, MainIni, text); }
    internal static void WritePlayerSettings(string game, string text) { WriteIni(game, PlayerIni, text); }

    // The release puts the wheel under [MOUSE], but the patch reads [MOUSE_SPACE], so out of the
    // box the wheel does nothing. 18 and 19 are its actions for more and less throttle.
    const string WheelSection = "MOUSE_SPACE", WheelUp = "MOUSE_WHEEL_UP", WheelDown = "MOUSE_WHEEL_DOWN";

    static bool WheelSet(string player) { return (Get(player, WheelSection, WheelUp) ?? Get(player, WheelSection, WheelDown)) != null; }

    internal static bool WheelThrottle(string player)
    {
        return !WheelSet(player) || Get(player, WheelSection, WheelUp) == "18" && Get(player, WheelSection, WheelDown) == "19";
    }

    internal static string SetWheel(string player, bool on)
    {
        return Set(Set(player, WheelSection, WheelDown, on ? "19" : "0"), WheelSection, WheelUp, on ? "18" : "0");
    }

    // Leaves alone anything the player chose here or in the game's Alt+J.
    internal static string DefaultWheel(string player) { return WheelSet(player) ? player : SetWheel(player, true); }

    internal static void FixWheel(string game)
    {
        try
        {
            string player = PlayerSettings(game);
            if (!WheelSet(player)) WritePlayerSettings(game, SetWheel(player, true));
        }
        // A read-only ini must not stop the game from starting.
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // SFOSAVED.DAT holds the in-flight Alt+O options, one DWORD each. The first five are
    // keyboard, mouse, joystick, Thrustmaster and FS Pro (wc4dvd.exe 0x42DD44); one of them is set.
    static int Device(byte[] data)
    {
        if (data.Length < 128) return -1;
        int found = -1;
        for (int i = 0; i < 5; ++i)
        {
            int value = BitConverter.ToInt32(data, i * 4);
            if (value == 0) continue;
            if (value != 1 || found >= 0) return -1;
            found = Math.Min(i, 2);
        }
        return found;
    }

    internal static int ReadDevice(string game)
    {
        string path = Path.Combine(game, Options);
        return File.Exists(path) ? Device(File.ReadAllBytes(path)) : -1;
    }

    internal static void WriteDevice(string game, int from, int to)
    {
        string path = Path.Combine(game, Options);
        var data = File.ReadAllBytes(path);
        if (from < 0 || to < 0 || to > 2 || Device(data) != from)
            throw new InvalidDataException("操控設定已變更，請重新開啟飛行設定。");
        Array.Clear(data, 0, 20);
        data[to * 4] = 1;
        Replace(path, data);
    }
}
