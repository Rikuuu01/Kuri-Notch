using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NotchWin.Models;
using Serilog;

namespace NotchWin.Services
{
    public class MediaService : IMediaService, IDisposable
    {
        private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
        private GlobalSystemMediaTransportControlsSession? _currentSession;
        private readonly object _lock = new object();
        private readonly SemaphoreSlim _smtcGate = new SemaphoreSlim(1, 1);
        private Timer? _resyncTimer;
        private Timer? _deferredRefreshTimer;
        private long _lastCommitTicksUtc;
        private bool _isDisposed;

        private MediaTrackInfo? _lockedPlayingTrack;
        private MediaTrackInfo? _lastAppliedTrack;
        private bool _userRequestedSkip;

        private string _cachedThumbnailKey = string.Empty;
        private ImageSource? _cachedThumbnail;

        private GlobalSystemMediaTransportControlsSession? _lastTrackedSession;
        private bool? _lastObservedWasPlaying;
        private DateTimeOffset _lastPausedTimelineUpdatedTime = DateTimeOffset.MinValue;
        private DateTimeOffset _lastPlayingTransitionUtc = DateTimeOffset.MinValue;
        private int _tornTransitionDeferCount;

        public event EventHandler<MediaTrackInfo>? MediaTrackChanged;
        public event EventHandler<bool>? PlaybackStateChanged;

        public MediaTrackInfo CurrentTrack { get; private set; } = MediaTrackInfo.Empty;

        public async Task InitializeAsync()
        {
            try
            {
                Log.Information("Initializing Windows SMTC MediaService...");
                _resyncTimer = new Timer(_ => OnResyncTimerElapsed(), null, Timeout.Infinite, Timeout.Infinite);
                _deferredRefreshTimer = new Timer(_ => _ = TriggerSerializedRefreshAsync(), null, Timeout.Infinite, Timeout.Infinite);
                _sessionManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

                if (_sessionManager != null)
                {
                    _sessionManager.CurrentSessionChanged += SessionManager_CurrentSessionChanged;
                    _sessionManager.SessionsChanged += SessionManager_SessionsChanged;

                    await SelectActiveSessionAsync();
                }
                else
                {
                    Log.Warning("SMTC SessionManager is not available on this system.");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to initialize SMTC MediaService");
            }
        }

        private void OnResyncTimerElapsed()
        {
            if (_isDisposed || _sessionManager == null) return;
            var track = CurrentTrack;
            if (!track.HasMedia || !track.IsPlaying) return;

            long msSinceCommit = Environment.TickCount64 - Interlocked.Read(ref _lastCommitTicksUtc);
            _ = RunPeriodicSyncCheckAsync(msSinceCommit);
        }

        private async Task RunPeriodicSyncCheckAsync(long msSinceCommit)
        {
            if (_isDisposed || _sessionManager == null) return;
            if (!await _smtcGate.WaitAsync(0)) return;
            try
            {
                if (_isDisposed || _sessionManager == null) return;
                var sessions = _sessionManager.GetSessions();
                int playingCount = 0;
                foreach (var s in sessions)
                {
                    try
                    {
                        var pi = s.GetPlaybackInfo();
                        if (pi?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            playingCount++;
                    }
                    catch { }
                }

                var beforeSession = _currentSession;
                // Re-evaluate session ownership when >= 2 Playing sessions exist (e.g. Spotify remote vs active audio player)
                if (playingCount >= 2)
                {
                    await SelectActiveSessionCoreAsync();
                }

                if (ReferenceEquals(beforeSession, _currentSession) && msSinceCommit >= 1400)
                {
                    await RefreshTrackInfoCoreAsync();
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Error during periodic SMTC resync check");
            }
            finally
            {
                _smtcGate.Release();
            }
        }

        private async Task TriggerSerializedRefreshAsync()
        {
            if (_isDisposed || _sessionManager == null) return;
            await _smtcGate.WaitAsync();
            try
            {
                if (_isDisposed) return;
                await RefreshTrackInfoCoreAsync();
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Error in deferred SMTC refresh");
            }
            finally
            {
                _smtcGate.Release();
            }
        }

        private void ScheduleDeferredRefresh(int delayMs)
        {
            if (_isDisposed) return;
            try
            {
                _deferredRefreshTimer?.Change(delayMs, Timeout.Infinite);
            }
            catch { }
        }

        private void UpdateResyncTimerState(bool isActivelyPlaying)
        {
            if (_isDisposed) return;
            try
            {
                _resyncTimer?.Change(
                    isActivelyPlaying ? 1800 : Timeout.Infinite,
                    isActivelyPlaying ? 1800 : Timeout.Infinite);
            }
            catch { }
        }

        private async void SessionManager_CurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        {
            try
            {
                await SelectActiveSessionAsync();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error handling CurrentSessionChanged in SMTC");
            }
        }

        private async void SessionManager_SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
        {
            try
            {
                await SelectActiveSessionAsync();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error handling SessionsChanged in SMTC");
            }
        }

        private async Task SelectActiveSessionAsync()
        {
            if (_isDisposed || _sessionManager == null) return;
            await _smtcGate.WaitAsync();
            try
            {
                if (_isDisposed) return;
                await SelectActiveSessionCoreAsync();
            }
            finally
            {
                _smtcGate.Release();
            }
        }

        private async Task SelectActiveSessionCoreAsync()
        {
            if (_sessionManager == null || _isDisposed) return;

            GlobalSystemMediaTransportControlsSession? candidate = null;
            GlobalSystemMediaTransportControlsSession? currentSnapshot = null;

            try
            {
                var sessions = _sessionManager.GetSessions();

                // Guard: Verify _currentSession is still alive in SMTC sessions; if closed/removed, clear it
                lock (_lock)
                {
                    if (_currentSession != null)
                    {
                        bool stillExists = false;
                        string? curAppId = null;
                        try { curAppId = _currentSession.SourceAppUserModelId; } catch { }
                        foreach (var s in sessions)
                        {
                            try
                            {
                                if (ReferenceEquals(s, _currentSession) ||
                                    (!string.IsNullOrEmpty(curAppId) && string.Equals(s.SourceAppUserModelId, curAppId, StringComparison.OrdinalIgnoreCase)))
                                {
                                    stillExists = true;
                                    break;
                                }
                            }
                            catch { }
                        }

                        GlobalSystemMediaTransportControlsSessionPlaybackInfo? curInfo = null;
                        if (stillExists)
                        {
                            try { curInfo = _currentSession.GetPlaybackInfo(); } catch { stillExists = false; }
                        }

                        if (!stillExists || curInfo == null ||
                            curInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed ||
                            curInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                        {
                            UnsubscribeFromSession(_currentSession);
                            _currentSession = null;
                        }
                        else
                        {
                            currentSnapshot = _currentSession;
                        }
                    }
                }

                candidate = _sessionManager.GetCurrentSession();
                GlobalSystemMediaTransportControlsSessionPlaybackInfo? info = null;
                try { info = candidate?.GetPlaybackInfo(); } catch { candidate = null; info = null; }

                if (info == null ||
                    info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed ||
                    info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                {
                    candidate = FindPreferredSessionFromList(sessions, null, currentSnapshot, null);
                }
                else
                {
                    candidate = FindPreferredSessionFromList(sessions, candidate, currentSnapshot, null);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to query SMTC sessions");
            }

            lock (_lock)
            {
                if (_currentSession == candidate)
                {
                    if (_currentSession == null)
                    {
                        _lockedPlayingTrack = null;
                        ApplyTrackInfo(MediaTrackInfo.Empty);
                    }
                    return;
                }

                if (_currentSession != null)
                {
                    UnsubscribeFromSession(_currentSession);
                }

                _currentSession = candidate;

                if (_currentSession != null)
                {
                    SubscribeToSession(_currentSession);
                }
            }

            await RefreshTrackInfoCoreAsync();
        }

        private void SubscribeToSession(GlobalSystemMediaTransportControlsSession session)
        {
            session.MediaPropertiesChanged += Session_MediaPropertiesChanged;
            session.PlaybackInfoChanged += Session_PlaybackInfoChanged;
            session.TimelinePropertiesChanged += Session_TimelinePropertiesChanged;
        }

        private void UnsubscribeFromSession(GlobalSystemMediaTransportControlsSession session)
        {
            try
            {
                session.MediaPropertiesChanged -= Session_MediaPropertiesChanged;
                session.PlaybackInfoChanged -= Session_PlaybackInfoChanged;
                session.TimelinePropertiesChanged -= Session_TimelinePropertiesChanged;
            }
            catch
            {
            }
        }

        private async void Session_MediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
        {
            await RefreshTrackInfoForSessionAsync(sender);
        }

        private async void Session_PlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
        {
            await RefreshTrackInfoForSessionAsync(sender);
        }

        private async void Session_TimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
        {
            await RefreshTrackInfoForSessionAsync(sender);
        }

        private async Task RefreshTrackInfoForSessionAsync(GlobalSystemMediaTransportControlsSession sender)
        {
            if (_isDisposed) return;
            lock (_lock)
            {
                if (_currentSession != sender) return;
            }
            await RefreshTrackInfoAsync();
        }

        private GlobalSystemMediaTransportControlsSession? FindFallbackSession(GlobalSystemMediaTransportControlsSession? excludeSession)
        {
            try
            {
                if (_sessionManager == null) return null;
                var sessions = _sessionManager.GetSessions();
                return FindPreferredSessionFromList(sessions, _sessionManager.GetCurrentSession(), null, excludeSession);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to query fallback SMTC session");
                return null;
            }
        }

        private GlobalSystemMediaTransportControlsSession? FindPreferredSessionFromList(
            IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions,
            GlobalSystemMediaTransportControlsSession? systemCurrent,
            GlobalSystemMediaTransportControlsSession? stickyCurrent,
            GlobalSystemMediaTransportControlsSession? excludeSession)
        {
            var validSessions = new List<(GlobalSystemMediaTransportControlsSession Session, GlobalSystemMediaTransportControlsSessionPlaybackInfo Info)>();
            foreach (var s in sessions)
            {
                if (excludeSession != null && ReferenceEquals(s, excludeSession)) continue;
                try
                {
                    var pi = s.GetPlaybackInfo();
                    if (pi != null &&
                        pi.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed &&
                        pi.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                    {
                        validSessions.Add((s, pi));
                    }
                }
                catch { }
            }

            if (validSessions.Count == 0) return null;

            var playing = validSessions
                .Where(x => x.Info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                .ToList();

            if (playing.Count >= 2)
            {
                var audioPeaks = QueryActiveAudioProcessPeaks();
                if (audioPeaks.Count > 0)
                {
                    int bestTier = 0;
                    var scored = new List<(GlobalSystemMediaTransportControlsSession Session, int Tier, float Peak)>(playing.Count);
                    foreach (var p in playing)
                    {
                        int tier = GetSessionAudioTier(p.Session, audioPeaks, out float peak);
                        if (tier > bestTier) bestTier = tier;
                        scored.Add((p.Session, tier, peak));
                    }

                    if (bestTier > 0)
                    {
                        var topTier = scored.Where(x => x.Tier == bestTier).ToList();
                        if (stickyCurrent != null && topTier.Any(x => ReferenceEquals(x.Session, stickyCurrent)))
                            return stickyCurrent;
                        if (systemCurrent != null && topTier.Any(x => ReferenceEquals(x.Session, systemCurrent)))
                            return systemCurrent;
                        return topTier.OrderByDescending(x => x.Peak).First().Session;
                    }
                }
            }

            if (playing.Count > 0)
            {
                if (stickyCurrent != null && playing.Any(x => ReferenceEquals(x.Session, stickyCurrent)))
                {
                    if (systemCurrent == null ||
                        !playing.Any(x => ReferenceEquals(x.Session, systemCurrent)) ||
                        string.Equals(systemCurrent.SourceAppUserModelId, stickyCurrent.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase))
                    {
                        return stickyCurrent;
                    }
                }

                if (systemCurrent != null && playing.Any(x => ReferenceEquals(x.Session, systemCurrent)))
                    return systemCurrent;

                return playing[0].Session;
            }

            // All sessions are paused/changing: preserve current tracked session to avoid bouncing to a silent mirror app
            if (stickyCurrent != null && validSessions.Any(x => ReferenceEquals(x.Session, stickyCurrent)))
                return stickyCurrent;

            if (systemCurrent != null && validSessions.Any(x => ReferenceEquals(x.Session, systemCurrent)))
                return systemCurrent;

            return validSessions[0].Session;
        }

        private static Dictionary<string, float> QueryActiveAudioProcessPeaks()
        {
            var result = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var pidNameCache = new Dictionary<int, string>();
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                foreach (var device in devices)
                {
                    using (device)
                    {
                        SessionCollection? audioSessions = null;
                        try
                        {
                            audioSessions = device.AudioSessionManager?.Sessions;
                        }
                        catch { }

                        if (audioSessions == null) continue;

                        int count = audioSessions.Count;
                        for (int i = 0; i < count; i++)
                        {
                            AudioSessionControl? ctrl = null;
                            try
                            {
                                ctrl = audioSessions[i];
                                if (ctrl == null || ctrl.State != AudioSessionState.AudioSessionStateActive) continue;

                                int pid = (int)ctrl.GetProcessID;
                                if (pid <= 0) continue;

                                if (!pidNameCache.TryGetValue(pid, out string? procName))
                                {
                                    try
                                    {
                                        using var proc = Process.GetProcessById(pid);
                                        procName = proc.ProcessName;
                                    }
                                    catch
                                    {
                                        procName = string.Empty;
                                    }
                                    pidNameCache[pid] = procName;
                                }

                                if (string.IsNullOrWhiteSpace(procName)) continue;

                                float peak = 0f;
                                try { peak = ctrl.AudioMeterInformation?.MasterPeakValue ?? 0f; } catch { }

                                if (!result.TryGetValue(procName, out float existingPeak) || peak > existingPeak)
                                {
                                    result[procName] = peak;
                                }
                            }
                            catch { }
                            finally
                            {
                                try { ctrl?.Dispose(); } catch { }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to query WASAPI active audio sessions");
            }
            return result;
        }

        private static int GetSessionAudioTier(GlobalSystemMediaTransportControlsSession session, IReadOnlyDictionary<string, float> audioPeaks, out float matchedPeak)
        {
            matchedPeak = 0f;
            string appId;
            try { appId = session.SourceAppUserModelId ?? string.Empty; }
            catch { return 0; }

            if (string.IsNullOrWhiteSpace(appId)) return 0;

            string candidate = appId;
            int bangIdx = candidate.IndexOf('!');
            if (bangIdx >= 0 && bangIdx + 1 < candidate.Length)
            {
                candidate = candidate[(bangIdx + 1)..];
            }

            string stem = Path.GetFileNameWithoutExtension(candidate).Trim();
            if (!string.IsNullOrEmpty(stem) && audioPeaks.TryGetValue(stem, out matchedPeak))
            {
                return matchedPeak > 0.0002f ? 3 : 2;
            }

            string lowerAppId = appId.ToLowerInvariant();
            foreach (var kv in audioPeaks)
            {
                if (kv.Key.Length < 4) continue;
                string procLower = kv.Key.ToLowerInvariant();
                // UWP AUMID package check (e.g. SpotifyAB.SpotifyMusic_...!Spotify -> spotify, AppleInc.AppleMusic -> applemusic)
                if (lowerAppId.StartsWith(procLower, StringComparison.Ordinal) ||
                    lowerAppId.Contains("." + procLower, StringComparison.Ordinal) ||
                    lowerAppId.Contains("!" + procLower, StringComparison.Ordinal))
                {
                    matchedPeak = kv.Value;
                    return matchedPeak > 0.0002f ? 3 : 2;
                }
            }

            return 0;
        }

        public async Task RefreshTrackInfoAsync()
        {
            if (_isDisposed) return;
            await _smtcGate.WaitAsync();
            try
            {
                if (_isDisposed) return;
                await RefreshTrackInfoCoreAsync();
            }
            finally
            {
                _smtcGate.Release();
            }
        }

        private async Task RefreshTrackInfoCoreAsync()
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (_isDisposed) return;

                GlobalSystemMediaTransportControlsSession? session;
                lock (_lock)
                {
                    session = _currentSession;
                }

                if (session == null)
                {
                    var fallback = FindFallbackSession(null);
                    if (fallback != null)
                    {
                        lock (_lock)
                        {
                            _currentSession = fallback;
                            SubscribeToSession(_currentSession);
                        }
                        continue;
                    }

                    ResetSessionTrackingState();
                    _lockedPlayingTrack = null;
                    ApplyTrackInfo(MediaTrackInfo.Empty);
                    return;
                }

                try
                {
                    var playbackInfo = session.GetPlaybackInfo();

                    // If playback is closed or stopped, check for a fallback active/paused session first before declaring Empty!
                    if (playbackInfo == null ||
                        playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed ||
                        playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                    {
                        var fallback = FindFallbackSession(session);
                        if (fallback != null)
                        {
                            lock (_lock)
                            {
                                UnsubscribeFromSession(session);
                                _currentSession = fallback;
                                SubscribeToSession(_currentSession);
                            }
                            continue;
                        }

                        lock (_lock)
                        {
                            if (_currentSession == session)
                            {
                                UnsubscribeFromSession(session);
                                _currentSession = null;
                            }
                        }
                        ResetSessionTrackingState();
                        _lockedPlayingTrack = null;
                        ApplyTrackInfo(MediaTrackInfo.Empty);
                        return;
                    }

                    GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
                    try
                    {
                        props = await session.TryGetMediaPropertiesAsync();
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Failed to get media properties from session");
                    }

                    if (_isDisposed) return;
                    lock (_lock)
                    {
                        if (_currentSession != session) return;
                    }

                    if (props == null || (string.IsNullOrWhiteSpace(props.Title) && string.IsNullOrWhiteSpace(props.Artist)))
                    {
                        var fallback = FindFallbackSession(session);
                        if (fallback != null)
                        {
                            lock (_lock)
                            {
                                UnsubscribeFromSession(session);
                                _currentSession = fallback;
                                SubscribeToSession(_currentSession);
                            }
                            continue;
                        }

                        // Keep _currentSession subscribed when session is still open/playing/paused
                        // so MediaPropertiesChanged fires once metadata arrives.
                        _lockedPlayingTrack = null;
                        ApplyTrackInfo(MediaTrackInfo.Empty);
                        return;
                    }

                    // Snapshot PlaybackInfo and TimelineProperties coherently after async property read
                    try { playbackInfo = session.GetPlaybackInfo() ?? playbackInfo; } catch { }
                    if (playbackInfo == null ||
                        playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed ||
                        playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                    {
                        continue;
                    }

                    if (!ReferenceEquals(session, _lastTrackedSession))
                    {
                        ResetSessionTrackingState(session);
                    }

                    bool isPlaying = playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    double playbackRate = (playbackInfo.PlaybackRate is > 0.05 and <= 8.0) ? playbackInfo.PlaybackRate.Value : 1.0;

                    GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
                    try
                    {
                        timeline = session.GetTimelineProperties();
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Failed to get timeline properties from session");
                    }

                    var startTime = timeline?.StartTime ?? TimeSpan.Zero;
                    var endTime = timeline?.EndTime ?? TimeSpan.Zero;
                    var dur = endTime > startTime ? endTime - startTime : TimeSpan.Zero;

                    string title = props.Title ?? string.Empty;
                    string artist = props.Artist ?? string.Empty;

                    // Guard against SMTC torn track transitions where TimelineProperties updates to the next song's
                    // duration moments before MediaProperties updates Title/Artist.
                    bool sameTitleArtist = CurrentTrack.HasMedia &&
                        string.Equals(CurrentTrack.Title, title, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(CurrentTrack.Artist, artist, StringComparison.OrdinalIgnoreCase);

                    if (sameTitleArtist &&
                        CurrentTrack.Duration > TimeSpan.FromSeconds(5) &&
                        dur > TimeSpan.FromSeconds(5) &&
                        Math.Abs((dur - CurrentTrack.Duration).TotalSeconds) > 2.5 &&
                        _tornTransitionDeferCount < 2)
                    {
                        _tornTransitionDeferCount++;
                        ScheduleDeferredRefresh(120);
                        return;
                    }
                    _tornTransitionDeferCount = 0;

                    UpdatePauseResumeAnchor(isPlaying, timeline);
                    var pos = ComputeAdjustedPosition(timeline, dur, startTime, isPlaying, playbackRate, out bool usedResumeFallback);

                    string appId = session.SourceAppUserModelId ?? string.Empty;
                    var newTrack = new MediaTrackInfo
                    {
                        Title = title,
                        Artist = artist,
                        Thumbnail = null, // Will load/reuse below if accepted
                        IsPlaying = isPlaying,
                        PlaybackRate = playbackRate,
                        Position = pos,
                        Duration = dur > TimeSpan.Zero ? dur : TimeSpan.Zero,
                        HasMedia = !string.IsNullOrWhiteSpace(title),
                        SourceAppId = appId
                    };

                    // === YOUTUBE HOVER PREVIEW DETECTION ===
                    if (IsLikelyYouTubeHoverPreview(newTrack))
                    {
                        return;
                    }

                    _userRequestedSkip = false;

                    string thumbKey = $"{appId}|{title}|{artist}|{(int)newTrack.Duration.TotalSeconds}";
                    if (string.Equals(thumbKey, _cachedThumbnailKey, StringComparison.Ordinal) &&
                        (_cachedThumbnail != null || props.Thumbnail == null))
                    {
                        newTrack.Thumbnail = _cachedThumbnail;
                    }
                    else
                    {
                        ImageSource? thumbnail = null;
                        if (props.Thumbnail != null)
                        {
                            try
                            {
                                using var stream = await props.Thumbnail.OpenReadAsync();
                                using var netStream = stream.AsStreamForRead();
                                using var memStream = new MemoryStream();
                                await netStream.CopyToAsync(memStream);
                                memStream.Position = 0;

                                var bitmap = new BitmapImage();
                                bitmap.BeginInit();
                                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                                bitmap.DecodePixelWidth = 200;
                                bitmap.StreamSource = memStream;
                                bitmap.EndInit();
                                bitmap.Freeze();
                                thumbnail = bitmap;
                            }
                            catch (Exception ex)
                            {
                                Log.Debug(ex, "Failed to decode media thumbnail stream");
                            }
                        }

                        if (_isDisposed) return;
                        lock (_lock)
                        {
                            if (_currentSession != session) return;
                        }

                        _cachedThumbnailKey = thumbKey;
                        _cachedThumbnail = thumbnail;
                        newTrack.Thumbnail = thumbnail;

                        // Re-snapshot PlaybackInfo and TimelineProperties after async thumbnail decode
                        try
                        {
                            var postInfo = session.GetPlaybackInfo();
                            var postTimeline = session.GetTimelineProperties();
                            if (postInfo != null &&
                                postInfo.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed &&
                                postInfo.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
                            {
                                isPlaying = postInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                                playbackRate = (postInfo.PlaybackRate is > 0.05 and <= 8.0) ? postInfo.PlaybackRate.Value : 1.0;
                                newTrack.IsPlaying = isPlaying;
                                newTrack.PlaybackRate = playbackRate;
                            }
                            if (postTimeline != null)
                            {
                                startTime = postTimeline.StartTime;
                                endTime = postTimeline.EndTime;
                                dur = endTime > startTime ? endTime - startTime : TimeSpan.Zero;
                                newTrack.Duration = dur > TimeSpan.Zero ? dur : TimeSpan.Zero;
                                UpdatePauseResumeAnchor(isPlaying, postTimeline);
                                newTrack.Position = ComputeAdjustedPosition(postTimeline, dur, startTime, isPlaying, playbackRate, out usedResumeFallback);
                            }
                        }
                        catch { }
                    }

                    // If a new track started with timeline position still pinned at the previous track's end, schedule a fast re-check
                    if (!sameTitleArtist && isPlaying && newTrack.Duration > TimeSpan.FromSeconds(10) &&
                        newTrack.Position >= newTrack.Duration - TimeSpan.FromMilliseconds(500))
                    {
                        ScheduleDeferredRefresh(120);
                    }
                    else if (usedResumeFallback)
                    {
                        ScheduleDeferredRefresh(150);
                    }

                    // Update locked playing track reference
                    if (newTrack.HasMedia && newTrack.Duration > TimeSpan.FromSeconds(5))
                    {
                        _lockedPlayingTrack = newTrack;
                    }
                    else if (!newTrack.HasMedia)
                    {
                        _lockedPlayingTrack = null;
                    }

                    ApplyTrackInfo(newTrack);
                    return;
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Error refreshing track info from SMTC");
                    return;
                }
            }
        }

        private void ResetSessionTrackingState(GlobalSystemMediaTransportControlsSession? session = null)
        {
            _lastTrackedSession = session;
            _lastObservedWasPlaying = null;
            _lastPausedTimelineUpdatedTime = DateTimeOffset.MinValue;
            _lastPlayingTransitionUtc = DateTimeOffset.MinValue;
            _tornTransitionDeferCount = 0;
        }

        private void UpdatePauseResumeAnchor(bool isPlaying, GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline)
        {
            if (!isPlaying)
            {
                _lastObservedWasPlaying = false;
                if (timeline != null &&
                    timeline.LastUpdatedTime > DateTimeOffset.MinValue &&
                    timeline.LastUpdatedTime.Year >= 2020 &&
                    timeline.LastUpdatedTime > _lastPausedTimelineUpdatedTime)
                {
                    _lastPausedTimelineUpdatedTime = timeline.LastUpdatedTime;
                }
            }
            else
            {
                if (_lastObservedWasPlaying == false)
                {
                    _lastPlayingTransitionUtc = DateTimeOffset.UtcNow;
                }
                _lastObservedWasPlaying = true;
            }
        }

        private TimeSpan ComputeAdjustedPosition(
            GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline,
            TimeSpan dur,
            TimeSpan startTime,
            bool isPlaying,
            double playbackRate,
            out bool usedResumeFallback)
        {
            usedResumeFallback = false;
            var pos = timeline?.Position ?? TimeSpan.Zero;
            if (pos > TimeSpan.Zero && startTime > TimeSpan.Zero && pos >= startTime)
            {
                pos -= startTime;
            }

            if (timeline != null && isPlaying &&
                timeline.LastUpdatedTime > DateTimeOffset.MinValue &&
                timeline.LastUpdatedTime.Year >= 2020)
            {
                // Guard against PlaybackInfoChanged(Playing) firing with a stale LastUpdatedTime frozen during Pause
                if (_lastPausedTimelineUpdatedTime > DateTimeOffset.MinValue &&
                    timeline.LastUpdatedTime <= _lastPausedTimelineUpdatedTime &&
                    _lastPlayingTransitionUtc > DateTimeOffset.MinValue)
                {
                    var sinceResume = DateTimeOffset.UtcNow - _lastPlayingTransitionUtc;
                    if (sinceResume > TimeSpan.Zero && sinceResume < TimeSpan.FromMinutes(5))
                    {
                        pos += TimeSpan.FromTicks((long)(sinceResume.Ticks * playbackRate));
                    }
                    usedResumeFallback = true;
                }
                else
                {
                    var rawElapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                    if (rawElapsed > TimeSpan.Zero && rawElapsed < TimeSpan.FromHours(12))
                    {
                        pos += TimeSpan.FromTicks((long)(rawElapsed.Ticks * playbackRate));
                    }
                }
            }

            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
            if (dur > TimeSpan.Zero && pos > dur) pos = dur;
            return pos;
        }

        private bool IsLikelyYouTubeHoverPreview(MediaTrackInfo candidate)
        {
            if (_userRequestedSkip) return false;
            if (_lockedPlayingTrack == null) return false;
            if (string.IsNullOrEmpty(_lockedPlayingTrack.Title)) return false;
            if (string.Equals(candidate.Title, _lockedPlayingTrack.Title, StringComparison.OrdinalIgnoreCase)) return false;
            if (!IsBrowserApp(candidate.SourceAppId)) return false;

            // Both must have valid durations (> 5s) to compare mathematically
            if (_lockedPlayingTrack.Duration <= TimeSpan.FromSeconds(5) || candidate.Duration <= TimeSpan.FromSeconds(5))
            {
                return false;
            }

            // Mathematical fingerprint:
            // In Chromium browsers (Edge, Chrome, Brave, etc.), YouTube inline thumbnail hover previews
            // update the SMTC metadata (title/artist/artwork) on the active tab/session,
            // BUT the timeline duration remains strictly bound to the primary video's duration.
            // If an incoming browser track has a DIFFERENT title but the EXACT same duration (< 1.5s delta),
            // it is an inline thumbnail hover preview and must be rejected.
            bool sameDuration = Math.Abs((candidate.Duration - _lockedPlayingTrack.Duration).TotalSeconds) < 1.5;

            if (sameDuration)
            {
                Log.Information("IGNORED YouTube hover preview '{PreviewTitle}' (active track '{CurrentTitle}' duration {Duration})",
                    candidate.Title, _lockedPlayingTrack.Title, candidate.Duration);
                return true;
            }

            return false;
        }

        private string _lastLoggedTrackKey = string.Empty;

        private void ApplyTrackInfo(MediaTrackInfo track)
        {
            if (_isDisposed) return;

            // Suppress duplicate paused updates when nothing meaningful changed
            if (_lastAppliedTrack != null &&
                !track.IsPlaying &&
                !_lastAppliedTrack.IsPlaying &&
                track.HasMedia == _lastAppliedTrack.HasMedia &&
                string.Equals(track.Title, _lastAppliedTrack.Title, StringComparison.Ordinal) &&
                string.Equals(track.Artist, _lastAppliedTrack.Artist, StringComparison.Ordinal) &&
                string.Equals(track.SourceAppId, _lastAppliedTrack.SourceAppId, StringComparison.Ordinal) &&
                Math.Abs((track.Duration - _lastAppliedTrack.Duration).TotalMilliseconds) < 50 &&
                Math.Abs((track.Position - _lastAppliedTrack.Position).TotalMilliseconds) < 50)
            {
                UpdateResyncTimerState(false);
                return;
            }

            _lastAppliedTrack = track;
            CurrentTrack = track;
            Interlocked.Exchange(ref _lastCommitTicksUtc, Environment.TickCount64);
            UpdateResyncTimerState(track.HasMedia && track.IsPlaying);

            string logKey = $"{track.SourceAppId}|{track.Title}|{track.Artist}|{track.IsPlaying}|{(int)track.Duration.TotalSeconds}";
            if (!string.Equals(logKey, _lastLoggedTrackKey, StringComparison.Ordinal))
            {
                _lastLoggedTrackKey = logKey;
                Log.Information("Media Track Applied [{AppId}]: '{Title}' by '{Artist}' (IsPlaying={IsPlaying}, Rate={Rate:F2}, Position={Position}, Duration={Duration})",
                    track.SourceAppId, track.Title, track.Artist, track.IsPlaying, track.PlaybackRate, track.Position, track.Duration);
            }
            else
            {
                Log.Debug("Media Track Updated: '{Title}' (Position={Position})", track.Title, track.Position);
            }

            MediaTrackChanged?.Invoke(this, track);
            PlaybackStateChanged?.Invoke(this, track.IsPlaying);
        }

        private static bool IsBrowserApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return false;
            var lower = appId.ToLowerInvariant();
            return lower.Contains("edge") ||
                   lower.Contains("chrome") ||
                   lower.Contains("firefox") ||
                   lower.Contains("brave") ||
                   lower.Contains("opera") ||
                   lower.Contains("vivaldi");
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        public static void SendMediaKey(byte vkCode)
        {
            try
            {
                keybd_event(vkCode, 0, 0, UIntPtr.Zero);
                keybd_event(vkCode, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to send virtual media key 0x{VkCode:X2}", vkCode);
            }
        }

        public async Task TogglePlayPauseAsync()
        {
            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock) { session = _currentSession; }
            if (session == null && _sessionManager != null)
            {
                try { session = _sessionManager.GetCurrentSession(); } catch { }
            }

            bool success = false;
            if (session != null)
            {
                try
                {
                    success = await session.TryTogglePlayPauseAsync();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to toggle play/pause via SMTC");
                }
            }

            if (!success)
            {
                SendMediaKey(VK_MEDIA_PLAY_PAUSE);
            }
        }

        public async Task SkipNextAsync()
        {
            _userRequestedSkip = true;
            _lockedPlayingTrack = null;

            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock) { session = _currentSession; }
            if (session == null && _sessionManager != null)
            {
                try { session = _sessionManager.GetCurrentSession(); } catch { }
            }

            bool success = false;
            if (session != null)
            {
                try
                {
                    success = await session.TrySkipNextAsync();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to skip next via SMTC");
                }
            }

            if (!success)
            {
                SendMediaKey(VK_MEDIA_NEXT_TRACK);
            }
        }

        public async Task SkipPreviousAsync()
        {
            _userRequestedSkip = true;
            _lockedPlayingTrack = null;

            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock) { session = _currentSession; }
            if (session == null && _sessionManager != null)
            {
                try { session = _sessionManager.GetCurrentSession(); } catch { }
            }

            bool success = false;
            if (session != null)
            {
                try
                {
                    success = await session.TrySkipPreviousAsync();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to skip previous via SMTC");
                }
            }

            if (!success)
            {
                SendMediaKey(VK_MEDIA_PREV_TRACK);
            }
        }

        public async Task SeekToAsync(TimeSpan position)
        {
            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock) { session = _currentSession; }
            if (session != null)
            {
                try
                {
                    var timeline = session.GetTimelineProperties();
                    var startTime = timeline?.StartTime ?? TimeSpan.Zero;
                    var requested = startTime > TimeSpan.Zero ? startTime + position : position;
                    await session.TryChangePlaybackPositionAsync(requested.Ticks);
                    ScheduleDeferredRefresh(250);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to seek playback position via SMTC");
                }
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            _lockedPlayingTrack = null;

            try { _resyncTimer?.Dispose(); } catch { }
            _resyncTimer = null;
            try { _deferredRefreshTimer?.Dispose(); } catch { }
            _deferredRefreshTimer = null;

            lock (_lock)
            {
                if (_currentSession != null)
                {
                    UnsubscribeFromSession(_currentSession);
                    _currentSession = null;
                }
            }

            if (_sessionManager != null)
            {
                _sessionManager.CurrentSessionChanged -= SessionManager_CurrentSessionChanged;
                _sessionManager.SessionsChanged -= SessionManager_SessionsChanged;
                _sessionManager = null;
            }
        }
    }
}
