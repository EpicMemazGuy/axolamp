using System.Runtime.InteropServices;

namespace Axola.Services;

/// <summary>
/// Reads the peak level of this app's own audio session through Windows Core Audio
/// (IAudioMeterInformation). It only listens to the app's own output, so other
/// programs that play sound do not move the AXOLA background.
/// </summary>
public sealed class AudioMeter : IDisposable
{
    private const int ClsCtxAll = 23;
    private const int EDataFlowRender = 0;
    private const int ERoleMultimedia = 1;
    private readonly int _processId = Environment.ProcessId;

    private IMMDeviceEnumerator? _enumerator;
    private IAudioMeterInformation? _meter;
    private int _lastScanTick;
    private bool _disposed;

    public bool HasMeter => _meter != null;

    /// <summary>Peak level of this process from 0 to 1. Returns 0 while no session exists yet.</summary>
    public float GetPeak()
    {
        if (_disposed) return 0f;
        if (_meter == null)
        {
            // VLC creates its audio session when playback starts. Scan at most twice a second.
            int now = Environment.TickCount;
            if (unchecked(now - _lastScanTick) < 500) return 0f;
            _lastScanTick = now;
            if (!TryAcquireMeter()) return 0f;
        }

        try
        {
            var meter = _meter;
            if (meter != null && meter.GetPeakValue(out float peak) == 0 && !float.IsNaN(peak) && !float.IsInfinity(peak))
            {
                return Math.Clamp(peak, 0f, 1f);
            }
        }
        catch
        {
            // Session ended (for example after stop). Re-acquire on the next scan.
        }

        ReleaseMeter();
        return 0f;
    }

    private bool TryAcquireMeter()
    {
        IMMDevice? device = null;
        IAudioSessionManager2? manager = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            _enumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (_enumerator.GetDefaultAudioEndpoint(EDataFlowRender, ERoleMultimedia, out device) != 0 || device == null)
                return false;

            Guid iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out object? managerObject) != 0
                || managerObject is not IAudioSessionManager2 sessionManager)
                return false;
            manager = sessionManager;

            if (manager.GetSessionEnumerator(out sessions) != 0 || sessions == null) return false;
            if (sessions.GetCount(out int count) != 0) return false;

            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl? control = null;
                try
                {
                    if (sessions.GetSession(i, out control) != 0 || control == null) continue;

                    uint processId = 0;
                    if (control is IAudioSessionControl2 control2 && control2.GetProcessId(out processId) != 0) continue;
                    if (processId != (uint)_processId) continue;

                    var meter = QueryMeter(control);
                    if (meter != null)
                    {
                        _meter = meter;
                        return true;
                    }
                }
                catch
                {
                    // Try the next session.
                }
                finally
                {
                    SafeRelease(control);
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            SafeRelease(sessions);
            SafeRelease(manager);
            SafeRelease(device);
        }
    }

    private static IAudioMeterInformation? QueryMeter(IAudioSessionControl control)
    {
        IntPtr unknown = Marshal.GetIUnknownForObject(control);
        try
        {
            Guid iid = typeof(IAudioMeterInformation).GUID;
            if (Marshal.QueryInterface(unknown, ref iid, out IntPtr meterPointer) != 0 || meterPointer == IntPtr.Zero)
                return null;
            try
            {
                return Marshal.GetObjectForIUnknown(meterPointer) as IAudioMeterInformation;
            }
            finally
            {
                Marshal.Release(meterPointer);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    private void ReleaseMeter()
    {
        SafeRelease(_meter);
        _meter = null;
    }

    private static void SafeRelease(object? comObject)
    {
        if (comObject == null) return;
        try
        {
            if (Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }
        catch
        {
            // Already released.
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseMeter();
        SafeRelease(_enumerator);
        _enumerator = null;
    }

    // -----------------------------------------------------------------
    // Core Audio interop. Only the methods used here need real bodies;
    // all earlier vtable slots must still be declared in order.
    // -----------------------------------------------------------------

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr audioSessionGuid, int streamFlags, out IAudioSessionControl? sessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr audioSessionGuid, int streamFlags, out IntPtr audioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? sessionEnumerator);
        [PreserveSig] int RegisterSessionNotification(IntPtr sessionNotification);
        [PreserveSig] int UnregisterSessionNotification(IntPtr sessionNotification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr duckNotification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr duckNotification);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int sessionCount);
        [PreserveSig] int GetSession(int sessionIndex, [MarshalAs(UnmanagedType.Interface)] out IAudioSessionControl? session);
    }

    [ComImport]
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetGroupingParam(out Guid groupingId);
        [PreserveSig] int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
    }

    [ComImport]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetGroupingParam(out Guid groupingId);
        [PreserveSig] int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionIdentifier);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionInstanceIdentifier);
        [PreserveSig] int GetProcessId(out uint processId);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out int channelCount);
        [PreserveSig] int GetChannelsPeakValues(int channelCount, IntPtr peakValues);
        [PreserveSig] int QueryHardwareSupport(out int hardwareSupportMask);
    }
}
