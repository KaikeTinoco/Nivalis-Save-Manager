using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Nivalis;
using NivalisSaveManager.Plugin.Config;
using NivalisSaveManager.Plugin.Integrations;
using NivalisSaveManager.Plugin.Patches;
using NivalisSaveManager.Plugin.Runtime;
using NivalisSaveManager.Plugin.UI;

namespace NivalisSaveManager.Plugin;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency(NivalisAutoSaveBridge.NivalisAutoSaveGuid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "com.kaikdev.nivalis.savemanager";
    public const string PluginName = "Nivalis Save Manager";
    public const string PluginVersion = "1.0.0";

    private Harmony? _harmony;

    public override void Load()
    {
        ManualLogSource log = Log;
        var config = new SaveManagerConfig(base.Config);
        var nasBridge = new NivalisAutoSaveBridge(log);
        nasBridge.Refresh();

        var runtime = new SaveManagerRuntime(log, config, nasBridge);

        var driver = AddComponent<SaveManagerDriver>();
        string uiStatePath = Path.Combine(Paths.ConfigPath, $"{PluginGuid}.ui-state.json");
        _ = new SaveManagerPanelController(log, config, runtime, driver.transform, uiStatePath);

        _harmony = new Harmony(PluginGuid);
        ApplyPatchGroup(log, "SerializationPatches", typeof(SerializationPatches));
        foreach (Type nested in typeof(TriggerPatches).GetNestedTypes())
        {
            ApplyPatchGroup(log, $"TriggerPatches.{nested.Name}", nested);
        }
        ApplyPatchGroup(log, "MainMenuPatch", typeof(MainMenuPatch));
        foreach (Type nested in typeof(SaveLoadUiPatch).GetNestedTypes())
        {
            ApplyPatchGroup(log, $"SaveLoadUiPatch.{nested.Name}", nested);
        }

        log.LogInfo($"{PluginName} {PluginVersion} loaded. Press {config.ToggleKey.Value} to open. {nasBridge.StatusSummary}");
    }

    private void ApplyPatchGroup(ManualLogSource log, string label, Type patchType)
    {
        try
        {
            _harmony?.PatchAll(patchType);
            log.LogInfo($"Applied Harmony patch group: {label}");
        }
        catch (Exception ex)
        {
            log.LogWarning($"Harmony patch group '{label}' failed (other features remain active): {ex.Message}");
        }
    }

    public override bool Unload()
    {
        _harmony?.UnpatchSelf();
        return base.Unload();
    }
}
