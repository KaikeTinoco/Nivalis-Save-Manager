using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace NivalisSaveManager.Plugin.Integrations;

/// <summary>
/// Optional soft-dependency bridge for Nivalis Auto Save (pineapple54.nivalisautosave).
/// Reads only the public BepInEx config file; never touches obfuscated plugin internals.
/// </summary>
public sealed class NivalisAutoSaveBridge
{
    public const string NivalisAutoSaveGuid = "pineapple54.nivalisautosave";
    private const string ConfigFileName = "pineapple54.nivalisautosave.cfg";

    private readonly ManualLogSource _log;

    public bool IsInstalled { get; private set; }
    public bool Enabled { get; private set; }
    public float IntervalMinutes { get; private set; } = 10f;
    public int AutoSaveSlots { get; private set; } = 3;
    public bool SaveBeforeTravel { get; private set; }

    public string StatusSummary => !IsInstalled
        ? "Nivalis Auto Save: Não instalado (modo standalone)"
        : $"Nivalis Auto Save: Conectado ({(Enabled ? "ON" : "OFF")} · {IntervalMinutes:0}m · {AutoSaveSlots} slots · SaveBeforeTravel: {(SaveBeforeTravel ? "ON" : "OFF")})";

    public NivalisAutoSaveBridge(ManualLogSource log)
    {
        _log = log;
    }

    public void Refresh()
    {
        try
        {
            IsInstalled = IL2CPPChainloader.Instance.Plugins.ContainsKey(NivalisAutoSaveGuid);
            if (!IsInstalled)
            {
                Enabled = false;
                SaveBeforeTravel = false;
                return;
            }

            string cfgPath = Path.Combine(Paths.ConfigPath, ConfigFileName);
            if (!File.Exists(cfgPath))
            {
                Enabled = true;
                SaveBeforeTravel = true;
                return;
            }

            foreach (string rawLine in File.ReadAllLines(cfgPath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith('['))
                    continue;

                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;

                string key = line[..eq].Trim();
                string val = line[(eq + 1)..].Trim();

                switch (key)
                {
                    case "Enabled":
                        if (bool.TryParse(val, out bool enabled)) Enabled = enabled;
                        break;
                    case "IntervalMinutes":
                        if (float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mins))
                            IntervalMinutes = mins;
                        break;
                    case "AutoSaveSlots":
                        if (int.TryParse(val, out int slots)) AutoSaveSlots = slots;
                        break;
                    case "SaveBeforeTravel":
                        if (bool.TryParse(val, out bool sbt)) SaveBeforeTravel = sbt;
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning($"Failed reading Nivalis Auto Save config: {ex.Message}");
        }
    }
}
