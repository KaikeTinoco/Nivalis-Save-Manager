using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Storage;

namespace NivalisSaveManager.Core.Services;

public sealed record SaveRoutePlan(
    string OriginalSaveName,
    string EffectiveSaveName,
    string TargetProfileId,
    string ActiveProfileId,
    SaveKind Kind,
    bool IsCrossProfileRedirect,
    bool ShouldIntercept,
    TriggerKind? TriggerKind,
    string? TriggerContext);

public sealed record CompletedSaveResult(
    bool Success,
    string FinalSaveName,
    string TargetProfileId,
    string StoredDirectory,
    SaveKind Kind,
    IReadOnlyList<string> PrunedAutoSaves,
    IReadOnlyList<string> ReplicatedToProfiles);

public sealed class AutoSaveRouter
{
    private readonly StoragePaths _paths;
    private readonly ManifestStore _manifestStore;
    private readonly ProfileRepository _repository;
    private readonly SimultaneousSyncCoordinator _syncCoordinator;
    private AutoSaveRoutingSettings _routingSettings;

    public AutoSaveRouter(
        StoragePaths paths,
        ManifestStore manifestStore,
        ProfileRepository repository,
        SimultaneousSyncCoordinator syncCoordinator,
        AutoSaveRoutingSettings routingSettings)
    {
        _paths = paths;
        _manifestStore = manifestStore;
        _repository = repository;
        _syncCoordinator = syncCoordinator;
        _routingSettings = routingSettings;
    }

    public void UpdateRoutingSettings(AutoSaveRoutingSettings settings) => _routingSettings = settings;

    public SaveRoutePlan PrepareSavePrefix(
        string originalSaveName,
        bool isAutoSaveFlag,
        bool isTriggerOrigin,
        TriggerKind? triggerKind,
        string? triggerContext)
    {
        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        string activeId = manifest.ActiveProfileId;
        SaveKind kind = AutoSaveClassifier.Classify(originalSaveName, isAutoSaveFlag, isTriggerOrigin);

        if (kind == SaveKind.NativeAutoSave && !_routingSettings.InterceptNativeAutoSaves && !isTriggerOrigin)
        {
            return new SaveRoutePlan(originalSaveName, originalSaveName, activeId, activeId, kind, false, false, triggerKind, triggerContext);
        }

        if (!AutoSaveClassifier.IsAutoSave(kind))
        {
            return new SaveRoutePlan(originalSaveName, originalSaveName, activeId, activeId, kind, false, true, null, null);
        }

        string targetId = !string.IsNullOrWhiteSpace(manifest.AutoSaveTargetProfileId) && _repository.GetProfile(manifest.AutoSaveTargetProfileId!) != null
            ? manifest.AutoSaveTargetProfileId!
            : activeId;

        bool differentProfile = !string.Equals(targetId, activeId, StringComparison.OrdinalIgnoreCase);
        bool customNoMirror = _paths.HasCustomAutoSaveRoot && !_routingSettings.MirrorAutoSavesToGameRoot;
        bool redirect = differentProfile || customNoMirror;

        string effectiveName = redirect
            ? $"{AutoSaveClassifier.RoutedTempPrefix}{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}"
            : originalSaveName;

        return new SaveRoutePlan(
            originalSaveName,
            effectiveName,
            targetId,
            activeId,
            kind,
            redirect,
            true,
            triggerKind,
            triggerContext);
    }

    public CompletedSaveResult CompleteSavePostfix(
        SaveRoutePlan plan,
        bool saveSucceeded,
        SaveHeaderSummary? header)
    {
        if (!saveSucceeded || !plan.ShouldIntercept)
        {
            if (plan.IsCrossProfileRedirect)
                SlotRotator.DeleteSavePair(_paths.GameSaveRoot, plan.EffectiveSaveName);

            return new CompletedSaveResult(false, plan.OriginalSaveName, plan.TargetProfileId, string.Empty, plan.Kind, Array.Empty<string>(), Array.Empty<string>());
        }

        string srcSav = Path.Combine(_paths.GameSaveRoot, $"{plan.EffectiveSaveName}.sav");
        string srcPng = Path.Combine(_paths.GameSaveRoot, $"{plan.EffectiveSaveName}.png");

        if (!File.Exists(srcSav))
        {
            return new CompletedSaveResult(false, plan.OriginalSaveName, plan.TargetProfileId, string.Empty, plan.Kind, Array.Empty<string>(), Array.Empty<string>());
        }

        _repository.EnsureProfileDirectories(plan.TargetProfileId);
        ProfileMetadata targetProfile = _repository.GetProfile(plan.TargetProfileId)
            ?? throw new InvalidOperationException($"Target profile '{plan.TargetProfileId}' not found.");

        bool isAuto = AutoSaveClassifier.IsAutoSave(plan.Kind);
        string destDir = isAuto
            ? _paths.GetEffectiveAutoSaveDir(plan.TargetProfileId)
            : _paths.GetProfileSavesDir(plan.TargetProfileId);
        Directory.CreateDirectory(destDir);

        string finalSaveName = ResolveFinalSaveName(plan);
        string dstSav = Path.Combine(destDir, $"{finalSaveName}.sav");
        AtomicFileOps.CopyFileAtomic(srcSav, dstSav);

        if (File.Exists(srcPng))
            AtomicFileOps.CopyFileAtomic(srcPng, Path.Combine(destDir, $"{finalSaveName}.png"));

        SidecarSync.CaptureSidecarsForSave(_paths.GameSaveRoot, plan.EffectiveSaveName, _paths.GetProfileSidecarsDir(plan.TargetProfileId));

        // If cross-profile redirect or custom folder without mirroring, clean the staging file from GameSaveRoot
        if (plan.IsCrossProfileRedirect)
        {
            SlotRotator.DeleteSavePair(_paths.GameSaveRoot, plan.EffectiveSaveName);
        }

        var fi = new FileInfo(dstSav);
        targetProfile.Saves[finalSaveName] = new SaveEntryMetadata
        {
            SaveName = finalSaveName,
            Kind = plan.Kind,
            TriggerReason = plan.TriggerKind?.ToString(),
            TriggerContext = plan.TriggerContext,
            CreatedAtUtc = DateTime.UtcNow,
            LastWriteUtc = fi.LastWriteTimeUtc,
            FileSizeBytes = fi.Length,
            StoredInDirectory = destDir,
            Header = header
        };
        targetProfile.LastPlayedAtUtc = DateTime.UtcNow;

        IReadOnlyList<string> pruned = Array.Empty<string>();
        if (isAuto)
        {
            string? gameRootToPrune = plan.IsCrossProfileRedirect ? null : _paths.GameSaveRoot;
            pruned = SlotRotator.PruneAutoSaves(destDir, targetProfile, _routingSettings.MaxAutoSaveSlotsPerProfile, gameRootToPrune);
        }

        _repository.SaveProfileMetadata(targetProfile);

        IReadOnlyList<string> replicated = _syncCoordinator.ReplicateIfConfigured(
            plan.TargetProfileId,
            finalSaveName,
            plan.Kind,
            header);

        return new CompletedSaveResult(true, finalSaveName, plan.TargetProfileId, destDir, plan.Kind, pruned, replicated);
    }

    public void HandleDeleteSave(string saveName)
    {
        if (string.IsNullOrWhiteSpace(saveName))
            return;

        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        ProfileMetadata? active = _repository.GetProfile(manifest.ActiveProfileId);
        if (active == null)
            return;

        if (active.Saves.TryGetValue(saveName, out SaveEntryMetadata? entry))
        {
            if (!string.IsNullOrWhiteSpace(entry.StoredInDirectory))
                SlotRotator.DeleteSavePair(entry.StoredInDirectory!, saveName);

            active.Saves.Remove(saveName);
            _repository.SaveProfileMetadata(active);
        }

        SlotRotator.DeleteSavePair(_paths.GetProfileSavesDir(active.Id), saveName);
        SlotRotator.DeleteSavePair(_paths.GetProfileAutoSavesDir(active.Id), saveName);
        SlotRotator.DeleteSavePair(_paths.GetEffectiveAutoSaveDir(active.Id), saveName);
    }

    private static string ResolveFinalSaveName(SaveRoutePlan plan)
    {
        if (!plan.IsCrossProfileRedirect)
            return plan.OriginalSaveName;

        string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
        if (plan.Kind == SaveKind.NivalisAutoSave)
            return $"autosave_nas_{stamp}";
        if (plan.Kind == SaveKind.TriggerAutoSave && plan.TriggerKind.HasValue)
            return $"{AutoSaveClassifier.TriggerPrefix}{AutoSaveClassifier.ToTriggerTag(plan.TriggerKind.Value)}_{stamp}";
        if (plan.Kind == SaveKind.TriggerAutoSave)
            return plan.OriginalSaveName;

        return $"AUTOSAVE_{stamp}";
    }
}
