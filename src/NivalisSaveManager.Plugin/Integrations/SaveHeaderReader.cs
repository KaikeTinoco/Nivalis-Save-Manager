using BepInEx.Logging;
using Nivalis;
using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Plugin.Integrations;

public static class SaveHeaderReader
{
    public static SaveHeaderSummary? TryRead(string saveName, ManualLogSource? log = null)
    {
        try
        {
            if (!SerializationManager.InstanceNotNull() || string.IsNullOrWhiteSpace(saveName))
                return null;

            var sm = SerializationManager._instance;
            if (sm == null)
                return null;

            bool ok = sm.LoadSaveHeader(saveName, out SerializationManager.SaveHeader header, null);
            if (!ok || header == null)
                return null;

            TimeOfDayManager.TimeStamp ts = header.GameTime;
            int day = ts.GameplayGameDay > 0 ? ts.GameplayGameDay : ts.Day;
            string timeText = $"{ts.ClockHour:00}:{ts.ClockMinute:00}";

            return new SaveHeaderSummary
            {
                GameDay = day,
                GameTimeText = timeText,
                MoneyLimCents = header.CurrentMoneyInLimCents,
                ActiveQuestCount = header.ActiveQuests?.Count ?? 0,
                OwnedPropertyCount = header.OwnedProperties?.Count ?? 0,
                UnixTimestamp = header.UnixTimestamp,
                IsAutoSave = header.IsAutoSave
            };
        }
        catch (Exception ex)
        {
            log?.LogDebug($"Could not read SaveHeader for '{saveName}': {ex.Message}");
            return null;
        }
    }
}
