using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Logging;
using Overwatch.Comms;
using Overwatch.Speech;

namespace Overwatch.Audio
{
    internal struct PendingSpeech
    {
        public RadioRole Role;
        public RadioEventType Type;
        public string Voice, Text;
        public GroundSpeechReceipt GroundReceipt;
        public int Priority;
        public float DisplaySeconds, ExpiresAt, NotBefore;
        public bool Recovery;
        internal int Session, Revision;
    }

    internal struct ReadyClip
    {
        public RadioRole Role;
        public RadioEventType Type;
        public string Text, CaptionText;
        public GroundSpeechReceipt GroundReceipt;
        public int Priority;
        public float DisplaySeconds, ExpireAt;
        public ClipData Audio;
        public bool EffectPrepared, HoldingResponse;
    }

    /// <summary>Bounded preparation with identity-based cancellation.
    /// Workers return plain audio; Tick alone evaluates game-world receipts.</summary>
    internal sealed class RecordedSpeechPipeline
    {
        internal const int MaximumPending = 16, MaximumReady = 24, MaximumWorkers = 4;
        internal const long MaximumReadyBytes = 64L * 1024 * 1024;
        private sealed class Work
        {
            internal long Id;
            internal PendingSpeech Item;
            internal ClipData Audio;
            internal bool Prepared, Failed;
        }
        private readonly object _gate = new object();
        private readonly List<PendingSpeech> _pending = new List<PendingSpeech>();
        private readonly List<ReadyClip> _ready = new List<ReadyClip>();
        private readonly Queue<Work> _completed = new Queue<Work>();
        private readonly Dictionary<long, Work> _workers = new Dictionary<long, Work>();
        private readonly Dictionary<RadioEventType, int> _revisions = new Dictionary<RadioEventType, int>();
        private int _session;
        private long _nextId, _readyBytes;
        private RecordedAudioProvider _client;
        private ManualLogSource _log;
        private readonly HashSet<RadioEventType> _missingAudio = new HashSet<RadioEventType>();
        private Func<RadioRole, RadioEventType, Func<ClipData, ClipData>> _captureEffect;
        internal long ReadyBytes { get { lock (_gate) return _readyBytes; } }
        internal int ReadyCount { get { lock (_gate) return _ready.Count; } }

        public void Initialize(RecordedAudioProvider client, ManualLogSource log,
            Func<RadioRole, RadioEventType, Func<ClipData, ClipData>> captureEffect = null)
        { _client = client; _log = log; _captureEffect = captureEffect; }
        public void Detach() { lock (_gate) { PurgeAll(); _client = null; } }
        private int Revision(RadioEventType type) => _revisions.TryGetValue(type, out var value) ? value : 0;
        private bool Current(PendingSpeech item) => item.Session == _session && item.Revision == Revision(item.Type);
        private static long Bytes(ReadyClip clip) => (long)(clip.Audio?.Samples?.Length ?? 0) * sizeof(float);
        private static bool Live(PendingSpeech item, float now) =>
            item.ExpiresAt >= now && GroundSpeechPlayback.IsValid(item.GroundReceipt);

        public void Submit(RadioRole role, RadioEventType type, string voice, string text, float displaySeconds,
            float expireAt, float now, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            if (string.IsNullOrWhiteSpace(text) || expireAt < now || !GroundSpeechPlayback.IsValid(receipt)) return;
            lock (_gate)
            {
                if (_client == null) return;
                var item = new PendingSpeech
                {
                    Role = role, Type = type, Voice = voice, Text = text, DisplaySeconds = displaySeconds,
                    ExpiresAt = expireAt, GroundReceipt = receipt, Priority = RadioSpeechPriority.Resolve(type, priority),
                    Session = _session, Revision = Revision(type)
                };
                if (!TryStart(item)) Queue(item);
            }
        }

        public void Tick(float now)
        {
            lock (_gate)
            {
                if (_client == null) return;
                while (_completed.Count > 0)
                {
                    var work = _completed.Dequeue();
                    var item = work.Item;
                    if (!Current(item) || !Live(item, now)) continue;
                    if (work.Failed || work.Audio?.Samples == null || work.Audio.Samples.Length == 0)
                    {
                        // Never display the requested script as if it were a received call.
                        if (_missingAudio.Add(item.Type))
                            _log?.LogWarning($"Skipped unvoiced radio call [{item.Role}/{item.Type}]. Further misses of this type are suppressed for this session.");
                        continue;
                    }
                    AddReady(new ReadyClip
                    {
                        Role = item.Role, Type = item.Type, Text = item.Text,
                        CaptionText = work.Audio.SpokenText ?? item.Text, GroundReceipt = PlaybackReceipt(item.GroundReceipt, work.Audio.HoldingResponse),
                        Priority = item.Priority, DisplaySeconds = item.DisplaySeconds, ExpireAt = item.ExpiresAt,
                        Audio = work.Audio, EffectPrepared = work.Prepared, HoldingResponse = work.Audio.HoldingResponse
                    });
                    if (work.Audio.HoldingResponse && !item.Recovery)
                    { item.Recovery = true; item.NotBefore = now + 3; Queue(item); }
                }
                PruneReady(now);
                _pending.RemoveAll(item => !Current(item) || !Live(item, now));
                _pending.Sort((a, b) => b.Priority.CompareTo(a.Priority));
                for (int i = 0; i < _pending.Count;)
                {
                    var item = _pending[i];
                    if (item.NotBefore <= now && TryStart(item)) _pending.RemoveAt(i);
                    else i++;
                }
            }
        }

        // Prepared and cached requests also consume slots: their DSP and PCM cost memory.
        private bool TryStart(PendingSpeech item)
        {
            int limit = item.Priority >= 3 ? MaximumWorkers : MaximumWorkers - 1;
            if (_workers.Count + _completed.Count >= limit || _ready.Count >= MaximumReady ||
                _readyBytes >= MaximumReadyBytes) return false;
            var work = new Work { Id = ++_nextId, Item = item };
            var effect = _captureEffect?.Invoke(item.Role, item.Type);
            var client = _client;
            _workers.Add(work.Id, work);
            if (client.TryGetCached(item.Voice, item.Text, out var cached))
            { Task.Run(() => Complete(work, cached, effect)); return true; }
            if (client.Request(item.Voice, item.Text, clip => Complete(work, clip, effect),
                error => Finish(work, null, false, true), !item.Recovery && RadioHoldingPolicy.Allows(item.Type)))
                return true;
            _workers.Remove(work.Id);
            return false;
        }

        private void Complete(Work work, ClipData clip, Func<ClipData, ClipData> effect)
        {
            if (clip == null) { Finish(work, null, false, true); return; }
            lock (_gate)
                if (!Current(work.Item)) { _workers.Remove(work.Id); return; }
            bool holding = clip.HoldingResponse;
            string spoken = clip.SpokenText;
            try
            {
                if (effect != null) clip = effect(clip);
                // Reader cache entries are shared and must remain immutable.
                Finish(work, new ClipData
                {
                    SampleRate = clip.SampleRate, Samples = clip.Samples,
                    NativeRadioColor = clip.NativeRadioColor, HoldingResponse = holding, SpokenText = spoken,
                    GroundCombatLevel = clip.GroundCombatLevel, EasterMusic = clip.EasterMusic,
                    LawnmowerMusicOffsetMs = clip.LawnmowerMusicOffsetMs
                }, effect != null, false);
            }
            catch (Exception error)
            {
                _log?.LogWarning("Radio preparation failed: " + error.GetType().Name);
                Finish(work, null, false, true);
            }
        }

        private void Finish(Work work, ClipData audio, bool prepared, bool failed)
        {
            lock (_gate)
            {
                _workers.Remove(work.Id);
                if (!Current(work.Item) || _client == null) return;
                work.Audio = audio; work.Prepared = prepared; work.Failed = failed;
                _completed.Enqueue(work);
            }
        }

        private void Queue(PendingSpeech incoming)
        {
            if (_pending.Exists(x => x.Type == incoming.Type && x.Role == incoming.Role &&
                x.Voice == incoming.Voice && x.Text == incoming.Text)) return;
            if (_pending.Count >= MaximumPending)
            {
                int weakest = 0;
                for (int i = 1; i < _pending.Count; i++)
                    if (_pending[i].Priority < _pending[weakest].Priority) weakest = i;
                if (incoming.Priority < _pending[weakest].Priority) return;
                _pending.RemoveAt(weakest);
            }
            _pending.Add(incoming);
        }

        private void AddReady(ReadyClip incoming)
        {
            long bytes = Bytes(incoming);
            if (bytes > MaximumReadyBytes) return;
            while (_ready.Count > 0 && (_ready.Count >= MaximumReady || _readyBytes + bytes > MaximumReadyBytes))
            {
                int weakest = 0;
                for (int i = 1; i < _ready.Count; i++)
                    if (_ready[i].Priority < _ready[weakest].Priority) weakest = i;
                if (_ready[weakest].Priority > incoming.Priority) return;
                RemoveReady(weakest);
            }
            _ready.Add(incoming); _readyBytes += bytes;
        }

        private static GroundSpeechReceipt PlaybackReceipt(GroundSpeechReceipt original, bool holding)
        {
            if (!holding || original == null) return original;
            var receipt = original.Copy(); receipt.Memory = null; receipt.OnFinished = null;
            receipt.CompletionValid = () => false;
            return receipt;
        }
        private void RemoveReady(int index) { _readyBytes -= Bytes(_ready[index]); _ready.RemoveAt(index); }
        private void PruneReady(float now)
        {
            for (int i = _ready.Count - 1; i >= 0; i--)
                if (_ready[i].ExpireAt < now || !GroundSpeechPlayback.IsValid(_ready[i].GroundReceipt)) RemoveReady(i);
        }
        public void PurgeType(RadioEventType type, float now)
        {
            lock (_gate)
            {
                _revisions[type] = unchecked(Revision(type) + 1);
                _pending.RemoveAll(x => x.Type == type);
                for (int i = _ready.Count - 1; i >= 0; i--)
                    if (_ready[i].Type == type) RemoveReady(i);
            }
        }
        public void PurgeAll()
        {
            lock (_gate)
            {
                _session = unchecked(_session + 1);
                _missingAudio.Clear();
                _pending.Clear(); _ready.Clear(); _readyBytes = 0; _completed.Clear();
                // Cancelled workers retain physical slots until they complete.
            }
        }
        public bool TryTakeReady(float now, Func<ReadyClip, bool> canPlay, out ReadyClip clip,
            Func<ReadyClip, int> rank = null)
        {
            lock (_gate)
            {
                PruneReady(now);
                int best = -1, bestRank = int.MinValue;
                for (int i = 0; i < _ready.Count; i++)
                {
                    if (!canPlay(_ready[i])) continue;
                    int score = rank == null ? _ready[i].Priority : rank(_ready[i]);
                    if (best < 0 || score > bestRank) { best = i; bestRank = score; }
                }
                if (best >= 0) { clip = _ready[best]; RemoveReady(best); return true; }
            }
            clip = default; return false;
        }
        internal bool HasPendingSpeech(Predicate<string> matches)
        {
            lock (_gate)
            {
                foreach (var item in _pending) if (matches(item.Text)) return true;
                foreach (var work in _workers.Values) if (Current(work.Item) && matches(work.Item.Text)) return true;
                foreach (var work in _completed) if (Current(work.Item) && matches(work.Item.Text)) return true;
                foreach (var item in _ready) if (matches(item.Text) || matches(item.CaptionText)) return true;
                return false;
            }
        }

        public bool HasWorkForRole(RadioRole role)
        {
            lock (_gate) return _ready.Exists(x => x.Role == role) ||
                _pending.Exists(x => x.Role == role) || HasWorker(x => x == role);
        }
        public bool HasNonPlayerWork()
        {
            lock (_gate) return _ready.Exists(x => !RadioRoles.IsPlayerRole(x.Role)) ||
                _pending.Exists(x => !RadioRoles.IsPlayerRole(x.Role)) || HasWorker(x => !RadioRoles.IsPlayerRole(x));
        }
        private bool HasWorker(Func<RadioRole, bool> matches)
        {
            foreach (var work in _workers.Values)
                if (Current(work.Item) && matches(work.Item.Role)) return true;
            foreach (var work in _completed)
                if (Current(work.Item) && matches(work.Item.Role)) return true;
            return false;
        }
    }
}

