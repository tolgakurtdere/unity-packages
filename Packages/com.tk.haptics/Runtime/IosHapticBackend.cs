#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TK.Haptics
{
    /// <summary>
    /// iOS haptics via UIFeedbackGenerator, bridged through the embedded Plugins/iOS/TKHaptics.mm.
    /// Supported on the iPhone 7 and later; false on iPad, iPod touch and older iPhones, where
    /// UIFeedbackGenerator plays nothing (see <see cref="IosHapticSupport"/>). Haptics device-verified.
    /// </summary>
    public sealed class IosHapticBackend : IHapticBackend
    {
        [DllImport("__Internal")] private static extern void _TKHapticImpact(int style);
        [DllImport("__Internal")] private static extern void _TKHapticSelection();
        [DllImport("__Internal")] private static extern void _TKHapticNotification(int type);

        // Read on first use rather than in a field initializer, so a service built in a
        // MonoBehaviour field initializer does not call SystemInfo from Unity's constructor;
        // the model identifier never changes while the app runs. Resolve also survives a first
        // read made where SystemInfo throws (see IosHapticSupport.Resolve).
        private static readonly Func<string> ReadDeviceModel = () => SystemInfo.deviceModel;
        private bool? _isSupported;
        public bool IsSupported => IosHapticSupport.Resolve(ref _isSupported, ReadDeviceModel);

        // iOS has no equivalent user setting to read — UIFeedbackGenerator already follows the
        // system's own rules — so the advisory is always false here.
        public bool SystemTouchVibrationDisabled => false;

        public void Impact(HapticImpact strength) => _TKHapticImpact((int)strength);
        public void Selection() => _TKHapticSelection();
        public void Notification(HapticNotification type) => _TKHapticNotification((int)type);
    }
}
#endif
