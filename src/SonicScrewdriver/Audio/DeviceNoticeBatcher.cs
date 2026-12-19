namespace SonicScrewdriver.Audio;

internal enum NoticeFlow { Output, Input }

internal enum NoticeKind { Connected, Removed, DefaultChanged }

internal sealed record DeviceInfo(string Name, NoticeFlow Flow);

internal sealed record DeviceNotice(NoticeKind Kind, NoticeFlow Flow, string Name);

/// <summary>
/// Pure part of the device notifications: collects the raw events of a burst (any thread), then turns them into at most one
/// notice. Events of one device collapse to the last one; a change that leaves the state as it was (unplug and replug inside
/// the burst), a default that did not move, and a default switch the app made itself give nothing. One notice per burst, as
/// the on-screen display shows one message at a time: removed, then connected, then default output, then default input.
/// </summary>
internal sealed class DeviceNoticeBatcher
{
    private readonly object _lock = new();
    private readonly Dictionary<string, DeviceInfo> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<NoticeFlow, string> _defaults = new();
    private readonly Dictionary<string, bool> _pending = new(StringComparer.Ordinal); // device id -> connected?
    private readonly Dictionary<NoticeFlow, (string Id, bool Self)> _pendingDefaults = new();

    /// <summary>The devices plugged in now and the current defaults, read when the watch starts.</summary>
    public void Seed(IEnumerable<KeyValuePair<string, DeviceInfo>> active, IEnumerable<KeyValuePair<NoticeFlow, string>> defaults)
    {
        lock (_lock)
        {
            _known.Clear();
            _defaults.Clear();
            _pending.Clear();
            _pendingDefaults.Clear();
            foreach (var d in active) _known[d.Key] = d.Value;
            foreach (var d in defaults) _defaults[d.Key] = d.Value;
        }
    }

    public void DeviceState(string id, bool connected) { lock (_lock) _pending[id] = connected; }

    /// <summary><paramref name="self"/>: the app made this switch itself.</summary>
    public void DefaultChanged(NoticeFlow flow, string? id, bool self) { lock (_lock) _pendingDefaults[flow] = (id ?? "", self); }

    public bool HasPending { get { lock (_lock) return _pending.Count > 0 || _pendingDefaults.Count > 0; } }

    /// <summary><paramref name="resolve"/> names a device that just appeared (null when it is gone or unknown).</summary>
    public DeviceNotice? Flush(Func<string, DeviceInfo?> resolve)
    {
        lock (_lock)
        {
            var removed = new List<DeviceNotice>();
            var connected = new List<DeviceNotice>();
            foreach (var (id, isConnected) in _pending)
            {
                if (isConnected)
                {
                    if (_known.ContainsKey(id)) continue;
                    var info = resolve(id);
                    if (info is null) continue;
                    _known[id] = info;
                    connected.Add(new DeviceNotice(NoticeKind.Connected, info.Flow, info.Name));
                }
                else if (_known.Remove(id, out var gone))
                {
                    removed.Add(new DeviceNotice(NoticeKind.Removed, gone.Flow, gone.Name));
                }
            }
            var defaults = new List<DeviceNotice>();
            foreach (var flow in new[] { NoticeFlow.Output, NoticeFlow.Input })
            {
                if (!_pendingDefaults.TryGetValue(flow, out var change)) continue;
                var same = _defaults.TryGetValue(flow, out var current) && current == change.Id;
                _defaults[flow] = change.Id;
                if (same || change.Self || change.Id.Length == 0) continue;
                var info = _known.TryGetValue(change.Id, out var k) ? k : resolve(change.Id);
                if (info is not null) defaults.Add(new DeviceNotice(NoticeKind.DefaultChanged, flow, info.Name));
            }
            _pending.Clear();
            _pendingDefaults.Clear();
            return removed.Concat(connected).Concat(defaults).FirstOrDefault();
        }
    }

    /// <summary>The two texts of the on-screen display, English keys for <c>Loc.T</c>.</summary>
    public static string Detail(DeviceNotice n) => (n.Kind, n.Flow) switch
    {
        (NoticeKind.Connected, NoticeFlow.Output) => "Output device connected",
        (NoticeKind.Connected, _) => "Input device connected",
        (NoticeKind.Removed, NoticeFlow.Output) => "Output device removed",
        (NoticeKind.Removed, _) => "Input device removed",
        (_, NoticeFlow.Output) => "Default output changed",
        _ => "Default input changed",
    };
}
