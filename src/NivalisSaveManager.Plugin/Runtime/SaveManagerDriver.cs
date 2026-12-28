using NivalisSaveManager.Plugin.UI;
using UnityEngine;

namespace NivalisSaveManager.Plugin.Runtime;

/// <summary>
/// Minimal MonoBehaviour registered in the IL2CPP domain.
/// Forwards lifecycle callbacks to pure managed runtime/controller classes.
/// </summary>
public sealed class SaveManagerDriver : MonoBehaviour
{
    public SaveManagerDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        SaveManagerRuntime.Instance?.Tick();
        SaveManagerPanelController.Instance?.Tick();
    }

    private void OnDestroy()
    {
        SaveManagerRuntime.Instance?.Dispose();
        SaveManagerPanelController.Instance?.Dispose();
    }
}
