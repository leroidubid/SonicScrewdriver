using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace SonicScrewdriver.Audio;

/// <summary>
/// Watches the audio endpoints (plugged, unplugged, default changed) and reports one <see cref="DeviceNotice"/> per burst of
/// Windows events, a few hundred ms after the last one. Switches made by the app itself (<see cref="AudioPolicy.SetDefaultDevice"/>)
/// are not reported. <see cref="Notice"/> is raised on a thread-pool thread.
/// </summary>
internal sealed class DeviceNotifier : IDisposable
{
    private const int QuietMs = 400;
    private const int SelfWindowMs = 2000;

    private readonly DeviceNoticeBatcher _batcher = new();
    private readonly object _lock = new();
    private MMDeviceEnumerator? _enumerator;
    private Callback? _callback;
    private Timer? _timer;

    public event Action<DeviceNotice>? Notice;

    public bool Running { get { lock (_lock) return _enumerator is not null; } }

    public void Start()
    {
        lock (_lock)
        {
            if (_enumerator is not null) return;
            try
            {
                var enumerator = new MMDeviceEnumerator();
                var active = new List<KeyValuePair<string, DeviceInfo>>();
                foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
                    using (d) active.Add(new(d.ID, new DeviceInfo(d.FriendlyName, FlowOf(d.DataFlow))));
                var defaults = new List<KeyValuePair<NoticeFlow, string>>();
                foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                {
                    try
                    {
                        using var d = enumerator.GetDefaultAudioEndpoint(flow, Role.Console);
                        defaults.Add(new(FlowOf(flow), d.ID));
                    }
                    catch (Exception) { }
                }
                _batcher.Seed(active, defaults);
                _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
                _callback = new Callback(this);
                enumerator.RegisterEndpointNotificationCallback(_callback);
                _enumerator = enumerator;
            }
            catch (Exception) { Dispose(); }
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (_enumerator is { } e && _callback is { } c) { try { e.UnregisterEndpointNotificationCallback(c); } catch (Exception) { } }
            _enumerator?.Dispose();
            _enumerator = null;
            _callback = null;
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose() => Stop();

    private static NoticeFlow FlowOf(DataFlow flow) => flow == DataFlow.Capture ? NoticeFlow.Input : NoticeFlow.Output;

    private void Arm() { lock (_lock) _timer?.Change(QuietMs, Timeout.Infinite); } // each event restarts the wait: the debounce

    private void Flush()
    {
        DeviceNotice? notice;
        MMDeviceEnumerator? enumerator;
        lock (_lock) enumerator = _enumerator;
        if (enumerator is null) return;
        try
        {
            notice = _batcher.Flush(id =>
            {
                try
                {
                    using var d = enumerator.GetDevice(id);
                    return d.State == DeviceState.Active ? new DeviceInfo(d.FriendlyName, FlowOf(d.DataFlow)) : null;
                }
                catch (Exception) { return null; }
            });
        }
        catch (Exception) { return; }
        if (notice is not null) Notice?.Invoke(notice);
    }

    private sealed class Callback : IMMNotificationClient
    {
        private readonly DeviceNotifier _owner;
        public Callback(DeviceNotifier owner) => _owner = owner;

        public void OnDeviceStateChanged(string deviceId, DeviceState newState)
        {
            _owner._batcher.DeviceState(deviceId, newState == DeviceState.Active);
            _owner.Arm();
        }

        public void OnDeviceRemoved(string deviceId)
        {
            _owner._batcher.DeviceState(deviceId, false);
            _owner.Arm();
        }

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (role != Role.Console || flow == DataFlow.All) return;
            var self = Environment.TickCount64 - AudioPolicy.LastSelfChangeTick < SelfWindowMs;
            _owner._batcher.DefaultChanged(FlowOf(flow), defaultDeviceId, self);
            _owner.Arm();
        }

        public void OnDeviceAdded(string pwstrDeviceId) { } // the state change to Active follows
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }
}
