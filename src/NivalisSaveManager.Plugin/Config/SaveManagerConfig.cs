using BepInEx.Configuration;
using NivalisSaveManager.Core.Models;
using UnityEngine;

namespace NivalisSaveManager.Plugin.Config;

public sealed class SaveManagerConfig
{
    public ConfigEntry<KeyCode> ToggleKey { get; }
    public ConfigEntry<bool> PauseWhileOpen { get; }
    public ConfigEntry<bool> ShowToastNotifications { get; }
    public ConfigEntry<bool> InjectMenuButtons { get; }
    public ConfigEntry<bool> InjectSaveLoadProfileBar { get; }
    public ConfigEntry<string> ThemeName { get; }

    public ConfigEntry<bool> SteamCloudCompatibleMirror { get; }
    public ConfigEntry<string> CustomRepositoryPath { get; }
    public ConfigEntry<string> AutoSaveCustomDirectory { get; }
    public ConfigEntry<bool> MirrorAutoSavesToGameRoot { get; }
    public ConfigEntry<int> MaxAutoSaveSlotsPerProfile { get; }
    public ConfigEntry<int> MaxPreSwitchBackups { get; }
    public ConfigEntry<bool> InterceptNativeAutoSaves { get; }

    public ConfigEntry<bool> QuestTriggerEnabled { get; }
    public ConfigEntry<int> QuestCooldownSeconds { get; }
    public ConfigEntry<bool> DialogueTriggerEnabled { get; }
    public ConfigEntry<int> DialogueCooldownSeconds { get; }
    public ConfigEntry<double> MinDialogueDurationSeconds { get; }
    public ConfigEntry<bool> VenueCloseTriggerEnabled { get; }
    public ConfigEntry<int> VenueCloseCooldownSeconds { get; }
    public ConfigEntry<bool> WatchAllPlayerVenues { get; }
    public ConfigEntry<string> WatchedVenuesCsv { get; }
    public ConfigEntry<bool> RegionTriggerEnabled { get; }
    public ConfigEntry<int> RegionCooldownSeconds { get; }
    public ConfigEntry<RegionTriggerTiming> RegionTriggerMode { get; }
    public ConfigEntry<int> GlobalAutoSaveCooldownSeconds { get; }
    public ConfigEntry<int> PendingQueueExpirationSeconds { get; }

    public SaveManagerConfig(ConfigFile config)
    {
        ToggleKey = config.Bind("General", "ToggleKey", KeyCode.F8,
            "Hotkey to toggle the Nivalis Save Manager panel.");
        PauseWhileOpen = config.Bind("General", "PauseWhileOpen", false,
            "Pause in-game time while the Save Manager panel is open.");
        ShowToastNotifications = config.Bind("General", "ShowToastNotifications", true,
            "Show a compact notification toast when an autosave or profile action completes.");
        InjectMenuButtons = config.Bind("General", "InjectMenuButtons", true,
            "Add a 'Save Profiles' button to the Title and Pause menus.");
        InjectSaveLoadProfileBar = config.Bind("General", "InjectSaveLoadProfileBar", true,
            "Add an Active Profile switcher bar inside the native Save and Load screens.");
        ThemeName = config.Bind("General", "Theme", "Obsidian",
            "Dark UI theme name: Obsidian, Amber, Cyan, Emerald, Crimson, Violet, Mono.");

        SteamCloudCompatibleMirror = config.Bind("Storage", "SteamCloudCompatibleMirror", false,
            "OPTIONAL: Keep repository inside the game's save folder (<persistentDataPath>/NivalisSaveManager) for Steam Cloud sync. Leave FALSE for offline/non-Steam isolated storage in BepInEx/NivalisSaveManagerData.");
        CustomRepositoryPath = config.Bind("Storage", "CustomRepositoryPath", "",
            "Optional custom directory for all profiles and backups. Leave empty to use the default based on SteamCloudCompatibleMirror.");
        AutoSaveCustomDirectory = config.Bind("Storage", "AutoSaveCustomDirectory", "",
            "Optional custom directory for autosaves (Nivalis Auto Save, native autosaves, and triggers). Leave empty to store inside each profile's autosaves/ folder.");
        MirrorAutoSavesToGameRoot = config.Bind("Storage", "MirrorAutoSavesToGameRoot", false,
            "When AutoSaveCustomDirectory is set, also mirror active profile autosaves into the game's save folder so they appear in the native LoadUI.");
        MaxAutoSaveSlotsPerProfile = config.Bind("Storage", "MaxAutoSaveSlotsPerProfile", 5,
            new ConfigDescription("Maximum autosaves retained per profile (manual saves are never pruned).", new AcceptableValueRange<int>(1, 20)));
        MaxPreSwitchBackups = config.Bind("Storage", "MaxPreSwitchBackups", 5,
            new ConfigDescription("Maximum rolling pre-switch backups retained.", new AcceptableValueRange<int>(1, 15)));
        InterceptNativeAutoSaves = config.Bind("Storage", "InterceptNativeAutoSaves", true,
            "Route native game AUTOSAVE_* files through the configured autosave target profile and storage directory.");

        QuestTriggerEnabled = config.Bind("Triggers", "QuestCompletedEnabled", true,
            "Create an autosave when a quest is completed.");
        QuestCooldownSeconds = config.Bind("Triggers", "QuestCooldownSeconds", 30,
            new ConfigDescription("Minimum seconds between quest autosaves.", new AcceptableValueRange<int>(5, 600)));

        DialogueTriggerEnabled = config.Bind("Triggers", "DialogueCompletedEnabled", true,
            "Create an autosave when a conversation finishes.");
        DialogueCooldownSeconds = config.Bind("Triggers", "DialogueCooldownSeconds", 45,
            new ConfigDescription("Minimum seconds between dialogue autosaves.", new AcceptableValueRange<int>(5, 600)));
        MinDialogueDurationSeconds = config.Bind("Triggers", "MinDialogueDurationSeconds", 0.0,
            new ConfigDescription("Ignore dialogues shorter than this duration (seconds). 0 saves after all dialogues.", new AcceptableValueRange<double>(0.0, 120.0)));

        VenueCloseTriggerEnabled = config.Bind("Triggers", "VenueCloseEnabled", true,
            "Create an autosave when selected player venue(s) close (end of working hours).");
        VenueCloseCooldownSeconds = config.Bind("Triggers", "VenueCloseCooldownSeconds", 60,
            new ConfigDescription("Minimum seconds between venue closing autosaves.", new AcceptableValueRange<int>(5, 600)));
        WatchAllPlayerVenues = config.Bind("Triggers", "WatchAllPlayerVenues", false,
            "Trigger on closing hours for ALL player-owned venues instead of only WatchedVenuesCsv.");
        WatchedVenuesCsv = config.Bind("Triggers", "WatchedVenuesCsv", "Ramen Noir",
            "Comma-separated list of venue names or IDs to watch for closing hours.");

        RegionTriggerEnabled = config.Bind("Triggers", "RegionChangedEnabled", true,
            "Create an autosave when traveling to a different region.");
        RegionCooldownSeconds = config.Bind("Triggers", "RegionCooldownSeconds", 20,
            new ConfigDescription("Minimum seconds between region change autosaves.", new AcceptableValueRange<int>(5, 600)));
        RegionTriggerMode = config.Bind("Triggers", "RegionTriggerMode", RegionTriggerTiming.Auto,
            "When to save on region change: Auto (AfterArrival if NivalisAutoSave SaveBeforeTravel is ON, else BeforeTravel), BeforeTravel, AfterArrival, or Both.");

        GlobalAutoSaveCooldownSeconds = config.Bind("Triggers", "GlobalAutoSaveCooldownSeconds", 15,
            new ConfigDescription("Global anti-duplicate cooldown (seconds) across all autosave sources including Nivalis Auto Save.", new AcceptableValueRange<int>(0, 180)));
        PendingQueueExpirationSeconds = config.Bind("Triggers", "PendingQueueExpirationSeconds", 30,
            new ConfigDescription("Seconds to wait for game save locks to release before dropping a queued trigger autosave.", new AcceptableValueRange<int>(5, 120)));
    }

    public TriggerSettings BuildTriggerSettings()
    {
        var venues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(WatchedVenuesCsv.Value))
        {
            foreach (string item in WatchedVenuesCsv.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!string.IsNullOrWhiteSpace(item))
                    venues.Add(item);
            }
        }

        return new TriggerSettings
        {
            QuestCompletedEnabled = QuestTriggerEnabled.Value,
            QuestCooldownSeconds = QuestCooldownSeconds.Value,
            DialogueCompletedEnabled = DialogueTriggerEnabled.Value,
            DialogueCooldownSeconds = DialogueCooldownSeconds.Value,
            MinDialogueDurationSeconds = MinDialogueDurationSeconds.Value,
            VenueCloseEnabled = VenueCloseTriggerEnabled.Value,
            VenueCloseCooldownSeconds = VenueCloseCooldownSeconds.Value,
            WatchAllPlayerVenues = WatchAllPlayerVenues.Value,
            WatchedVenues = venues,
            RegionChangedEnabled = RegionTriggerEnabled.Value,
            RegionChangedCooldownSeconds = RegionCooldownSeconds.Value,
            RegionTriggerMode = RegionTriggerMode.Value,
            GlobalAutoSaveCooldownSeconds = GlobalAutoSaveCooldownSeconds.Value,
            PendingQueueExpirationSeconds = PendingQueueExpirationSeconds.Value
        };
    }

    public AutoSaveRoutingSettings BuildRoutingSettings() => new()
    {
        InterceptNativeAutoSaves = InterceptNativeAutoSaves.Value,
        MaxAutoSaveSlotsPerProfile = MaxAutoSaveSlotsPerProfile.Value,
        MirrorAutoSavesToGameRoot = MirrorAutoSavesToGameRoot.Value
    };

    public void SetWatchedVenues(IEnumerable<string> venueNames)
    {
        WatchedVenuesCsv.Value = string.Join(", ", venueNames.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase));
    }
}
