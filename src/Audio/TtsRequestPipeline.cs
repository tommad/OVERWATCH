using System.Collections.Generic;
using System.Threading;
using BepInEx.Logging;
using RadioChatter.Comms;
using RadioChatter.Speech;

namespace RadioChatter.Audio
{
    /// <summary>A line waiting for TTS audio (sidecar not ready or saturated).</summary>
    internal struct PendingSpeech
    {
        public RadioRole Role;
        public RadioEventType Type;
        public string Voice;
        public string Text;
        public GroundSpeechReceipt GroundReceipt;
        public int Priority;
        public float DisplaySeconds;
        public float ExpiresAt;
        public bool Recovery;
        public float NotBefore;
    }

    /// <summary>A synthesized clip waiting for a free audio lane.</summary>
    internal struct ReadyClip
    {
        public RadioRole Role;
        public RadioEventType Type;
        public string Text;
        public string CaptionText;
        public GroundSpeechReceipt GroundReceipt;
        public int Priority;
        public float DisplaySeconds;
        public float ExpireAt;
        public ClipData Audio;
        public bool EffectPrepared;
        public bool HoldingResponse;
    }

    /// <summary>Owns the asynchronous half of the audio path: TTS requests, the retry queue
    /// for lines the sidecar could not take yet, and the ready-clip queue their results land
    /// in. This is the only audio class touched from background threads — TTS callbacks
    /// arrive on thread-pool threads — so every collection here is guarded by one gate and
    /// the purge generation is read/written with Interlocked. Everything downstream
    /// (AudioSources, subtitles, acknowledgements) stays main-thread-only in
    /// RadioAudioPlayer.</summary>
    internal sealed class TtsRequestPipeline
    {
        public delegate void SubtitleFallback(RadioRole role, string text, float displaySeconds);

        private const int MaxPendingSpeech = 8;

        private readonly object _gate = new object();
        private readonly List<ReadyClip> _ready = new List<ReadyClip>(8);
        private readonly Queue<PendingSpeech> _pendingSpeech = new Queue<PendingSpeech>();
        private struct FailedSpeech { public PendingSpeech Item; public int Generation; public float RequestedAt; }
        private readonly Queue<FailedSpeech> _failures = new Queue<FailedSpeech>();
        private readonly Queue<FailedSpeech> _recoveries = new Queue<FailedSpeech>();
        private readonly List<RadioRole> _inFlightRoles = new List<RadioRole>(8);
        private readonly Dictionary<RadioEventType, float> _typePurgedAt = new Dictionary<RadioEventType, float>();
        private int _audioGeneration;

        private PocketTtsClient _client;
        private SidecarSupervisor _sidecar;
        private ManualLogSource _log;
        private SubtitleFallback _subtitleFallback;
        private float _nextPendingSpeechLogTime;
        private System.Func<RadioRole, RadioEventType, System.Func<ClipData, ClipData>> _captureEffect;

        public void Initialize(PocketTtsClient client, SidecarSupervisor sidecar, ManualLogSource log, SubtitleFallback subtitleFallback,
            System.Func<RadioRole, RadioEventType, System.Func<ClipData, ClipData>> captureEffect = null)
        {
            _client = client;
            _sidecar = sidecar;
            _log = log;
            _subtitleFallback = subtitleFallback;
            _captureEffect = captureEffect;
        }

        public void Detach()
        {
            _client = null;
            _sidecar = null;
        }

        /// <summary>Requests audio for a line, or parks it in the retry queue when the
        /// sidecar cannot take it yet. Lines that expire before audio arrives fall back to
        /// subtitles via the callback.</summary>
        public void Submit(RadioRole role, RadioEventType type, string voice, string text, float displaySeconds, float expireAt, float now, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            priority=RadioSpeechPriority.Resolve(type,priority);
            if (!TryStartAudioRequest(role, type, voice, text, displaySeconds, expireAt, now, false, receipt, priority))
                QueuePendingSpeech(role, type, voice, text, displaySeconds, expireAt, now, receipt, priority);
        }

        /// <summary>Retries parked lines; call once per frame.</summary>
        public void Tick(float now)
        {
            if (_client == null)
                return;
            // Cross onto the game thread before scheduling a single delayed retry.
            // The original expiry and purge timestamp retain tactical relevance.
            while(true)
            {
                FailedSpeech recovery;
                lock(_gate){if(_recoveries.Count==0)break;recovery=_recoveries.Dequeue();}
                if(recovery.Generation!=Volatile.Read(ref _audioGeneration)||WasPurgedSince(recovery.Item.Type,recovery.RequestedAt)||recovery.Item.ExpiresAt<=now)continue;
                var item=recovery.Item;item.NotBefore=now+3f;
                lock(_gate) EnqueuePending(item);
            }
            while (true)
            {
                FailedSpeech failed;
                lock (_gate) { if (_failures.Count == 0) break; failed = _failures.Dequeue(); }
                if (failed.Generation == Volatile.Read(ref _audioGeneration) && !WasPurgedSince(failed.Item.Type, failed.RequestedAt) && failed.Item.ExpiresAt >= now && GroundSpeechPlayback.IsValid(failed.Item.GroundReceipt))
                    _subtitleFallback?.Invoke(failed.Item.Role, failed.Item.Text, failed.Item.DisplaySeconds);
            }

            lock (_gate)
            {
                if (_pendingSpeech.Count == 0)
                    return;
            }

            bool canRequest = _sidecar == null || _sidecar.CanRequestAudio;
            int count;
            lock (_gate)
                count = _pendingSpeech.Count;

            for (int i = 0; i < count; i++)
            {
                PendingSpeech pending;
                lock (_gate)
                {
                    if (_pendingSpeech.Count == 0)
                        return;
                    pending = _pendingSpeech.Dequeue();
                    int rotate = _pendingSpeech.Count;
                    for (int q = 0; q < rotate; q++)
                    {
                        var candidate = _pendingSpeech.Dequeue();
                        if (candidate.Priority > pending.Priority)
                        { _pendingSpeech.Enqueue(pending); pending = candidate; }
                        else _pendingSpeech.Enqueue(candidate);
                    }
                }

                if (pending.ExpiresAt < now)
                {
                    // A line that could not get audio in time must not vanish silently:
                    // show its subtitle so the radio traffic still reaches the player.
                    _subtitleFallback?.Invoke(pending.Role, pending.Text, pending.DisplaySeconds);
                    _log?.LogInfo($"Voice audio unavailable in time; showed subtitle only: {pending.Text}");
                    continue;
                }

                if(pending.NotBefore>now)
                {lock(_gate)_pendingSpeech.Enqueue(pending);continue;}

                if (!canRequest && !PocketTtsClient.IsLocalVoice(pending.Voice))
                {
                    lock (_gate)
                        _pendingSpeech.Enqueue(pending);
                    continue;
                }

                if (!TryStartAudioRequest(pending.Role, pending.Type, pending.Voice, pending.Text, pending.DisplaySeconds, pending.ExpiresAt, now, pending.Recovery, pending.GroundReceipt, pending.Priority))
                {
                    lock (_gate)
                        _pendingSpeech.Enqueue(pending);
                    canRequest = false; // stop issuing requests but keep sweeping expired lines
                }
            }
        }

        /// <summary>Drops queued/pending work of one type and invalidates in-flight TTS
        /// requests for it (their results are discarded on arrival).</summary>
        public void PurgeType(RadioEventType type, float now)
        {
            lock (_gate)
            {
                _typePurgedAt[type] = now;

                for (int i = _ready.Count - 1; i >= 0; i--)
                {
                    if (_ready[i].Type == type)
                        _ready.RemoveAt(i);
                }

                int pendingCount = _pendingSpeech.Count;
                for (int i = 0; i < pendingCount; i++)
                {
                    PendingSpeech pending = _pendingSpeech.Dequeue();
                    if (pending.Type != type)
                        _pendingSpeech.Enqueue(pending);
                }
            }
        }

        /// <summary>Drops everything and invalidates every in-flight TTS request.</summary>
        public void PurgeAll()
        {
            Interlocked.Increment(ref _audioGeneration);

            lock (_gate)
            {
                _ready.Clear();
                _pendingSpeech.Clear();
                _failures.Clear();
                _recoveries.Clear();
                _inFlightRoles.Clear();
            }
        }

        /// <summary>Removes and returns the first non-expired ready clip the caller can play
        /// right now. The predicate runs under the pipeline gate — keep it cheap and
        /// lock-free (it only reads main-thread playback state).</summary>
        public bool TryTakeReady(float now, System.Func<ReadyClip, bool> canPlay, out ReadyClip clip, System.Func<ReadyClip,int> rank = null)
        {
            lock (_gate)
            {
                for (int i = _ready.Count - 1; i >= 0; i--)
                {
                    if (_ready[i].ExpireAt < now || !GroundSpeechPlayback.IsValid(_ready[i].GroundReceipt))
                    {
                        if (_ready[i].Type==RadioEventType.CommandAuthorization||_ready[i].Type==RadioEventType.CommandMission)
                            _log?.LogWarning("Command audio dropped before playback: " + (_ready[i].ExpireAt < now ? "playback deadline expired" : "playback context invalid") + "; " + _ready[i].Text);
                        _ready.RemoveAt(i);
                    }
                }

                for (int i = 0; i < _ready.Count; i++)
                {
                    if (!canPlay(_ready[i]))
                        continue;

                    int selected = i;
                    for (int j = i+1; j < _ready.Count; j++)
                        if (canPlay(_ready[j]) && (rank==null?_ready[j].Priority:rank(_ready[j])) > (rank==null?_ready[selected].Priority:rank(_ready[selected]))) selected = j;
                    clip = _ready[selected];
                    _ready.RemoveAt(selected);
                    return true;
                }
            }

            clip = default;
            return false;
        }

        public bool HasWorkForRole(RadioRole role)
        {
            lock (_gate)
            {
                for (int i = 0; i < _ready.Count; i++)
                {
                    if (_ready[i].Role == role)
                        return true;
                }

                foreach (PendingSpeech pending in _pendingSpeech)
                {
                    if (pending.Role == role)
                        return true;
                }

                for (int i = 0; i < _inFlightRoles.Count; i++)
                {
                    if (_inFlightRoles[i] == role)
                        return true;
                }
            }

            return false;
        }

        public bool HasNonPlayerWork()
        {
            lock (_gate)
            {
                for (int i = 0; i < _ready.Count; i++)
                {
                    if (!RadioRoles.IsPlayerRole(_ready[i].Role))
                        return true;
                }

                foreach (PendingSpeech pending in _pendingSpeech)
                {
                    if (!RadioRoles.IsPlayerRole(pending.Role))
                        return true;
                }

                for (int i = 0; i < _inFlightRoles.Count; i++)
                {
                    if (!RadioRoles.IsPlayerRole(_inFlightRoles[i]))
                        return true;
                }
            }

            return false;
        }

        private bool TryStartAudioRequest(RadioRole role, RadioEventType type, string voice, string text, float displaySeconds, float expireAt, float now, bool recovery = false, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            if(receipt?.Observer==true&&!GroundSpeechPlayback.IsValid(receipt))return true;
            PocketTtsClient client = _client;
            if (client == null)
                return true; // shutting down; swallow the line

            var effect = _captureEffect?.Invoke(role, type);
            int generation = Volatile.Read(ref _audioGeneration);
            float requestedAt = now;

            if (client.TryGetCached(voice, text, out ClipData cached))
            {
                MarkAudioRequestStarted(role);
                System.Threading.Tasks.Task.Run(() => CompleteAudio(role, type, text, displaySeconds, expireAt,
                    cached, effect, generation, requestedAt, receipt, priority));
                return true;
            }

            if (!PocketTtsClient.IsLocalVoice(voice) && !client.IsPrepared(voice,text) && _sidecar != null && !_sidecar.CanRequestAudio)
                return false;

            // Reserve the second cold-generation slot for a direct reply or threat.
            // Cached audio bypasses this gate and can be prepared immediately.
            lock (_gate) { if (!client.IsPrepared(voice,text) && _inFlightRoles.Count >= (RadioSpeechPriority.Resolve(type,priority) >= 3 ? 2 : 1)) return false; }

            MarkAudioRequestStarted(role);
            if (!client.Request(
                    voice,
                    text,
                    clip =>
                    {
                        bool holding=clip.HoldingResponse;
                        CompleteAudio(role, type, text, displaySeconds, expireAt, clip, effect, generation, requestedAt, receipt, priority);
                        if(holding&&!recovery)
                        {
                            lock(_gate)if(generation==Volatile.Read(ref _audioGeneration)&&!WasPurgedSince(type,requestedAt))
                                _recoveries.Enqueue(new FailedSpeech{Generation=generation,RequestedAt=requestedAt,
                                    Item=new PendingSpeech{Role=role,Type=type,Voice=voice,Text=text,DisplaySeconds=displaySeconds,ExpiresAt=expireAt,Recovery=true,GroundReceipt=receipt,Priority=priority}});
                        }
                    },
                    message =>
                    {
                        lock (_gate)
                        {
                            if (generation == Volatile.Read(ref _audioGeneration))
                            {
                                MarkAudioRequestFinished(role);
                                _failures.Enqueue(new FailedSpeech { Generation=generation, RequestedAt=requestedAt,
                                    Item=new PendingSpeech {Role=role,Type=type,Text=text,DisplaySeconds=displaySeconds,ExpiresAt=expireAt,GroundReceipt=receipt,Priority=priority} });
                            }
                        }
                        if (generation == Volatile.Read(ref _audioGeneration) && !PocketTtsClient.IsLocalVoice(voice))
                            _sidecar?.ReportRequestFailure(message);
                    }, !recovery && RadioHoldingPolicy.Allows(type)))
            {
                MarkAudioRequestFinished(role);
                return false;
            }

            return true;
        }

        private void QueuePendingSpeech(RadioRole role, RadioEventType type, string voice, string text, float displaySeconds, float expireAt, float now, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            lock (_gate)
            {
                foreach (PendingSpeech pending in _pendingSpeech)
                {
                    if (pending.Role == role && pending.Voice == voice && pending.Text == text)
                        return;
                }

                EnqueuePending(new PendingSpeech
                {
                    Role = role,
                    Type = type,
                    Voice = voice,
                    Text = text,
                    DisplaySeconds = displaySeconds,
                    ExpiresAt = expireAt, GroundReceipt=receipt,Priority=priority
                });
            }

            if (now >= _nextPendingSpeechLogTime)
            {
                _nextPendingSpeechLogTime = now + 10f;
                _log?.LogInfo("Voice worker loading or busy; queued audio for retry.");
            }
        }

        // Caller holds _gate. Preserve higher-priority work under worker saturation;
        // equal priority evicts the oldest, and displaced text still reaches subtitles.
        private void EnqueuePending(PendingSpeech incoming)
        {
            if(_pendingSpeech.Count>=MaxPendingSpeech)
            {
                var waiting=_pendingSpeech.ToArray();int weakest=0;
                for(int i=1;i<waiting.Length;i++)if(waiting[i].Priority<waiting[weakest].Priority)weakest=i;
                if(incoming.Priority<waiting[weakest].Priority)
                { _subtitleFallback?.Invoke(incoming.Role,incoming.Text,incoming.DisplaySeconds); return; }
                _pendingSpeech.Clear();
                for(int i=0;i<waiting.Length;i++)
                    if(i!=weakest)_pendingSpeech.Enqueue(waiting[i]);
                var dropped=waiting[weakest];
                _subtitleFallback?.Invoke(dropped.Role,dropped.Text,dropped.DisplaySeconds);
            }
            _pendingSpeech.Enqueue(incoming);
        }

        private void CompleteAudio(RadioRole role, RadioEventType type, string text, float displaySeconds,
            float expireAt, ClipData clip, System.Func<ClipData, ClipData> effect, int generation, float requestedAt, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            try
            {
                if (generation != Volatile.Read(ref _audioGeneration) || WasPurgedSince(type, requestedAt)) return;
                bool prepared = effect != null;
                bool holding = clip.HoldingResponse;
                string spokenText = clip.SpokenText;
                if (prepared)
                {
                    try { clip = effect(clip); }
                    catch (System.Exception ex)
                    {
                        _log?.LogWarning($"Radio effect processing failed ({ex.GetType().Name}: {ex.Message}); playing raw TTS.");
                        // Raw fallback is already prepared; never retry expensive DSP on the game thread.
                    }
                }
                clip.HoldingResponse = holding;
                clip.SpokenText = spokenText;
                Enqueue(role, type, text, displaySeconds, expireAt, clip, prepared, generation, requestedAt, receipt, priority);
            }
            finally
            {
                lock (_gate)
                    if (generation == Volatile.Read(ref _audioGeneration)) MarkAudioRequestFinished(role);
            }
        }

        private void Enqueue(RadioRole role, RadioEventType type, string text, float displaySeconds, float expireAt,
            ClipData clip, bool prepared, int generation, float requestedAt, GroundSpeechReceipt receipt = null, int priority = -1)
        {
            lock (_gate)
            {
                if (generation != Volatile.Read(ref _audioGeneration) || WasPurgedSince(type, requestedAt)) return;
                _ready.Add(new ReadyClip
                {
                    Role = role,
                    Type = type,
                    Text = text,
                    CaptionText = clip.SpokenText ?? text,
                    DisplaySeconds = displaySeconds,
                    ExpireAt = expireAt,
                    Audio = clip,
                    Priority=priority, GroundReceipt=clip.HoldingResponse&&receipt?.Observer!=true?null:receipt, EffectPrepared = prepared
                    ,HoldingResponse = clip.HoldingResponse
                });
                if(type==RadioEventType.CommandAuthorization||type==RadioEventType.CommandMission)
                    _log?.LogInfo("Command audio ready: priority="+priority+"; deadline="+expireAt+"; "+text);
            }

            _sidecar?.ReportRequestSuccess();
        }

        private bool WasPurgedSince(RadioEventType type, float requestedAt)
        {
            lock (_gate)
            {
                float purgedAt;
                return _typePurgedAt.TryGetValue(type, out purgedAt) && purgedAt >= requestedAt;
            }
        }

        private void MarkAudioRequestStarted(RadioRole role)
        {
            lock (_gate)
                _inFlightRoles.Add(role);
        }

        private void MarkAudioRequestFinished(RadioRole role)
        {
            lock (_gate)
            {
                for (int i = 0; i < _inFlightRoles.Count; i++)
                {
                    if (_inFlightRoles[i] == role)
                    {
                        _inFlightRoles.RemoveAt(i);
                        return;
                    }
                }
            }
        }
    }
}

