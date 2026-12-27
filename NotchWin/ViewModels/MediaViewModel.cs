using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;



using System.Collections.ObjectModel;



using System.Threading;



using System.Threading.Tasks;



using System.Windows;



using System.Windows.Media;



using System.Windows.Threading;



using CommunityToolkit.Mvvm.ComponentModel;



using CommunityToolkit.Mvvm.Input;



using NotchWin.Models;



using NotchWin.Services;



using NotchWin.Widgets;



using Serilog;







namespace NotchWin.ViewModels



{



    public partial class MediaViewModel : ObservableObject, INotchWidget



    {



        private readonly IMediaService _mediaService;



        private readonly ISettingsService? _settingsService;



        private readonly ILyricsService _lyricsService;



        private readonly DispatcherTimer _timelineTimer;
        private readonly System.Diagnostics.Stopwatch _playbackStopwatch = new();
        private TimeSpan _baseTrackPosition = TimeSpan.Zero;
        private bool? _lastAnchoredPlaybackState;
        private double _playbackRate = 1.0;
        private DateTime _suppressStalePositionSyncUntilUtc = DateTime.MinValue;
        private TimeSpan _lastSeekTarget = TimeSpan.Zero;
        private static readonly string _songOffsetsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotchWin", "SongOffsets.json");
        private readonly ConcurrentDictionary<string, int> _songOffsets = new(StringComparer.OrdinalIgnoreCase);
        private static readonly string _lyricsSelectionsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotchWin", "LyricsSelection.json");
        private readonly ConcurrentDictionary<string, int> _lyricsSelections = new(StringComparer.OrdinalIgnoreCase);
        private List<LyricsCandidate> _fetchedLyricsCandidates = new();
        private string _candidatesSongKey = string.Empty;
        private int _autoLyricsCandidateId;



        private CancellationTokenSource? _lyricsCts;

        private CancellationTokenSource? _restoreAccentCts;



        private string _lastLoadedLyricTitle = string.Empty;



        private string _lastLoadedLyricArtist = string.Empty;







        private readonly DispatcherTimer _pauseGraceTimer;

        private bool _isPillActive;



        public WidgetType Type => WidgetType.Media;



        public string Name => "Media";



        public int Priority => 20;



        public bool IsActive => HasMedia && _isPillActive;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(DisplayTitle))]



        private string _title = string.Empty;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(DisplayArtist))]



        [NotifyPropertyChangedFor(nameof(HasArtist))]



        private string _artist = string.Empty;







        public string DisplayTitle => !string.IsNullOrWhiteSpace(Title) ? Title : LocalizationService.Instance["Media.NoMedia"];



        public bool HasArtist => !string.IsNullOrWhiteSpace(Artist);



        public string DisplayArtist => !string.IsNullOrWhiteSpace(Artist)



            ? Artist



            : (IsPlaying || !string.IsNullOrWhiteSpace(Title) ? string.Empty : LocalizationService.Instance["Media.StartPlaying"]);







        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasThumbnail))]
        private ImageSource? _thumbnail;

        public bool HasThumbnail => Thumbnail != null;

        public IAsyncRelayCommand PreviousCommand => SkipPreviousCommand;
        public IAsyncRelayCommand NextCommand => SkipNextCommand;
        public IAsyncRelayCommand PlayPauseCommand => TogglePlayPauseCommand;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(PlayPauseIcon))]



        private bool _isPlaying;







        [ObservableProperty]



        private bool _hasMedia;







        [ObservableProperty]



        private bool _isSeeking;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(IsSpotify))]



        [NotifyPropertyChangedFor(nameof(SourceAppDisplayName))]



        private string _sourceAppId = string.Empty;







        public bool IsSpotify => !string.IsNullOrEmpty(SourceAppId) && SourceAppId.Contains("Spotify", StringComparison.OrdinalIgnoreCase);







        public string SourceAppDisplayName



        {



            get



            {



                if (string.IsNullOrEmpty(SourceAppId)) return "Music";



                if (IsSpotify) return "Spotify";



                if (SourceAppId.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";



                if (SourceAppId.Contains("Edge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";



                if (SourceAppId.Contains("Firefox", StringComparison.OrdinalIgnoreCase)) return "Mozilla Firefox";



                if (SourceAppId.Contains("Brave", StringComparison.OrdinalIgnoreCase)) return "Brave";



                if (SourceAppId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase)) return "Apple Music";



                if (SourceAppId.Contains("Tidal", StringComparison.OrdinalIgnoreCase)) return "TIDAL";



                if (SourceAppId.Contains("YouTubeMusic", StringComparison.OrdinalIgnoreCase)) return "YouTube Music";



                if (SourceAppId.Contains("AIMP", StringComparison.OrdinalIgnoreCase)) return "AIMP";



                if (SourceAppId.Contains("Foobar", StringComparison.OrdinalIgnoreCase)) return "foobar2000";



                if (SourceAppId.Contains("VLC", StringComparison.OrdinalIgnoreCase)) return "VLC Media Player";



                if (SourceAppId.Contains("WindowsMedia", StringComparison.OrdinalIgnoreCase) || SourceAppId.Contains("WMP", StringComparison.OrdinalIgnoreCase)) return "Media Player";







                try



                {



                    string clean = System.IO.Path.GetFileNameWithoutExtension(SourceAppId);



                    if (!string.IsNullOrWhiteSpace(clean))



                    {



                        return clean;



                    }



                }



                catch { }







                return "Music";



            }



        }







        public string CurrentHeaderDateTime => DateTime.Now.ToString("ddd d MMM yyyy  HH:mm", System.Globalization.CultureInfo.InvariantCulture);







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(FormattedTime))]



        [NotifyPropertyChangedFor(nameof(FormattedPosition))]



        [NotifyPropertyChangedFor(nameof(FormattedRemaining))]



        [NotifyPropertyChangedFor(nameof(ProgressPercentage))]



        [NotifyPropertyChangedFor(nameof(PositionSeconds))]



        private TimeSpan _position = TimeSpan.Zero;







        partial void OnIsPlayingChanged(bool value)
        {
            UpdateTimerState();
        }

        partial void OnHasMediaChanged(bool value)
        {
            UpdateTimerState();
        }

        partial void OnPositionChanged(TimeSpan value)



        {



            if (HasLyrics && !IsSeeking)



            {



                UpdateLyricsPosition(value);
                UpdateKaraokeProgress(CurrentLyricIndex, value.Add(TimeSpan.FromMilliseconds(TotalLyricOffsetMs)));



            }



        }







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(FormattedTime))]



        [NotifyPropertyChangedFor(nameof(FormattedPosition))]



        [NotifyPropertyChangedFor(nameof(FormattedDuration))]



        [NotifyPropertyChangedFor(nameof(FormattedRemaining))]



        [NotifyPropertyChangedFor(nameof(ProgressPercentage))]



        [NotifyPropertyChangedFor(nameof(DurationTotalSeconds))]



        private TimeSpan _duration = TimeSpan.Zero;







        public string PlayPauseIcon => IsPlaying ? "⏸" : "▶";







        public string FormattedPosition => Duration > TimeSpan.Zero



            ? (Position.TotalHours >= 1 ? Position.ToString(@"h\:mm\:ss") : Position.ToString(@"m\:ss"))



            : "0:00";







        public string FormattedDuration => Duration > TimeSpan.Zero



            ? (Duration.TotalHours >= 1 ? Duration.ToString(@"h\:mm\:ss") : Duration.ToString(@"m\:ss"))



            : "0:00";







        public string FormattedRemaining



        {



            get



            {



                if (Duration <= TimeSpan.Zero) return "-0:00";



                var rem = Duration > Position ? Duration - Position : TimeSpan.Zero;



                string remStr = rem.TotalHours >= 1 ? rem.ToString(@"h\:mm\:ss") : rem.ToString(@"m\:ss");



                return $"-{remStr}";



            }



        }







        public double PositionSeconds



        {



            get => Position.TotalSeconds;



            set



            {



                if (Math.Abs(Position.TotalSeconds - value) > 0.5)



                {



                    Position = TimeSpan.FromSeconds(value);



                    UpdateLyricsPosition(Position);



                }



            }



        }







        public double DurationTotalSeconds => Duration.TotalSeconds > 0 ? Duration.TotalSeconds : 100.0;







        public double ProgressPercentage



        {



            get



            {



                if (Duration <= TimeSpan.Zero) return 0;



                double pct = (Position.TotalSeconds / Duration.TotalSeconds) * 100.0;



                return Math.Clamp(pct, 0, 100);



            }



        }







        public string FormattedTime



        {



            get



            {



                if (Duration <= TimeSpan.Zero) return string.Empty;



                string posStr = Position.TotalHours >= 1



                    ? Position.ToString(@"h\:mm\:ss")



                    : Position.ToString(@"m\:ss");



                string durStr = Duration.TotalHours >= 1



                    ? Duration.ToString(@"h\:mm\:ss")



                    : Duration.ToString(@"m\:ss");



                return $"{posStr} / {durStr}";



            }



        }







        // ================= LYRICS PROPERTIES =================



        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(IsCollapsedLyricsActive))]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]

        private bool _isLyricsExpanded;







        public event EventHandler<bool>? LyricsExpansionChanged;



        public event EventHandler<int>? ActiveLyricChanged;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(IsCollapsedLyricsActive))]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]



        [NotifyPropertyChangedFor(nameof(IsActiveLyricInterlude))]



        private bool _hasLyrics;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(IsCollapsedLyricsActive))]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]



        private bool _isLoadingLyrics;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(HasLyricsStatusMessage))]



        private string _lyricsStatusMessage = string.Empty;







        public bool HasLyricsStatusMessage => !string.IsNullOrWhiteSpace(LyricsStatusMessage);




        [ObservableProperty]

        [NotifyPropertyChangedFor(nameof(HasLyricsSourceInfo))]

        private string _lyricsSourceInfo = string.Empty;




        public bool HasLyricsSourceInfo => !string.IsNullOrWhiteSpace(LyricsSourceInfo);

        public ObservableCollection<LyricsCandidateViewModel> LyricsCandidates { get; } = new();

        [ObservableProperty]
        private bool _hasLyricsCandidateChoices;

        [ObservableProperty]
        private bool _isLyricsVersionPickerOpen;

        [ObservableProperty]
        private bool _isAutoLyricsCandidateSelected = true;

        [ObservableProperty]
        private string _selectedLyricsVersionLabel = string.Empty;







        public ObservableCollection<LyricsLineViewModel> LyricsLines { get; } = new();







        [ObservableProperty]



        private int _currentLyricIndex = -1;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(CollapsedDisplayLyricText))]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]



        private string _activeLyricText = string.Empty;

        [ObservableProperty]
        private string _activeBackgroundLyricText = string.Empty;







        [ObservableProperty]



        private string _previousLyricText = string.Empty;







        [ObservableProperty]



        private string _upcomingLyricText = string.Empty;



        [ObservableProperty]
        private double _activeLyricProgress;

        [ObservableProperty]
        private double _activeBackgroundLyricProgress;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]
        private bool _isCurrentLyricsUntimed;



        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCollapsedKaraokeActive))]
        private bool _lyricsKaraokeEnabled = true;

        [ObservableProperty]
        private bool _isSyllableSyncEnabled = true;

        [ObservableProperty]
        private bool _lyricsBold = true;

        [ObservableProperty]
        private double _lyricsTextSize = 12.0;

        public bool IsCollapsedKaraokeActive => IsCollapsedLyricsActive
            && !IsActiveLyricInterlude
            && !string.IsNullOrWhiteSpace(ActiveLyricText)
            && LyricsKaraokeEnabled
            && !IsCurrentLyricsUntimed;

        public LyricsLineViewModel? CurrentLyricLine => (CurrentLyricIndex >= 0 && CurrentLyricIndex < LyricsLines.Count)



            ? LyricsLines[CurrentLyricIndex]



            : null;







        public LyricsLineViewModel? PreviousLyricLine => (CurrentLyricIndex > 0 && CurrentLyricIndex - 1 < LyricsLines.Count)



            ? LyricsLines[CurrentLyricIndex - 1]



            : null;







        public LyricsLineViewModel? UpcomingLyricLine => (CurrentLyricIndex >= 0 && CurrentLyricIndex + 1 < LyricsLines.Count)



            ? LyricsLines[CurrentLyricIndex + 1]



            : null;







        public bool IsActiveLyricInterlude => HasLyrics && (CurrentLyricLine?.IsInterlude ?? false);







        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCollapsedLyricsActive))]
        private bool _isSongIntroActive;

        private CancellationTokenSource? _songIntroCts;

        /// <summary>
        /// Memicu tampilan judul dan artis lagu selama 2 detik di awal musik sebelum berganti ke lirik dengan efek fade.
        /// </summary>
        public void TriggerSongIntroTitle()
        {
            var appDispatcher = Application.Current?.Dispatcher;
            if (appDispatcher != null && !appDispatcher.CheckAccess())
            {
                appDispatcher.BeginInvoke(TriggerSongIntroTitle);
                return;
            }

            _songIntroCts?.Cancel();
            _songIntroCts?.Dispose();
            _songIntroCts = null;

            if (!IsLyricsExpanded)
            {
                IsSongIntroActive = false;
                return;
            }

            IsSongIntroActive = true;
            var cts = new CancellationTokenSource();
            _songIntroCts = cts;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(2000, cts.Token);
                    if (!cts.IsCancellationRequested)
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            if (!cts.IsCancellationRequested)
                            {
                                IsSongIntroActive = false;
                            }
                        });
                    }
                }
                catch (OperationCanceledException) { }
            });
        }

        public bool IsCollapsedLyricsActive => IsLyricsExpanded 

            && HasLyrics 

            && LyricsLines.Count > 0 

            && !IsLoadingLyrics

            && !IsSongIntroActive;







        public string CollapsedDisplayLyricText => (!string.IsNullOrWhiteSpace(ActiveLyricText) && !IsActiveLyricInterlude)



            ? ActiveLyricText 



            : Title;







                [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(TotalLyricOffsetMs))]
        private bool _isCurrentLyricsSyllableSynced;

        // Adaptive lead latency compensation:
        // Syllable-synced (TTML kata demi kata): 40ms (real-time akurat mencocokkan vokal audio, mengkompensasi frame swap layar 60Hz).
        // Line-synced (LRC baris demi baris): 120ms (lead time natural yang pas untuk membaca lirik baris berikutnya).
        public int AutoLatencyCompensationMs => IsCurrentLyricsSyllableSynced ? 40 : 120;

        private int _baseLrcOffsetMs = 0;

        public int TotalLyricOffsetMs => _baseLrcOffsetMs + AutoLatencyCompensationMs + LyricOffsetMs;







        [ObservableProperty]



        [NotifyPropertyChangedFor(nameof(FormattedLyricOffset))]



        private int _lyricOffsetMs = 0;







        public string FormattedLyricOffset



        {



            get



            {



                if (LyricOffsetMs == 0)



                {



                    return "Auto";



                }



                double seconds = LyricOffsetMs / 1000.0;



                if (LyricOffsetMs > 0) return $"+{seconds:F1}s";



                return $"{seconds:F1}s";



            }



        }







        public double ActiveDot1Opacity => CurrentLyricLine?.Dot1Opacity ?? 0.30;
        public double ActiveDot2Opacity => CurrentLyricLine?.Dot2Opacity ?? 0.30;
        public double ActiveDot3Opacity => CurrentLyricLine?.Dot3Opacity ?? 0.30;

        public double ActiveDot1Scale => CurrentLyricLine?.Dot1Scale ?? 0.88;
        public double ActiveDot2Scale => CurrentLyricLine?.Dot2Scale ?? 0.88;
        public double ActiveDot3Scale => CurrentLyricLine?.Dot3Scale ?? 0.88;

        public double ActiveDot1OffsetY => CurrentLyricLine?.Dot1OffsetY ?? 0.0;
        public double ActiveDot2OffsetY => CurrentLyricLine?.Dot2OffsetY ?? 0.0;
        public double ActiveDot3OffsetY => CurrentLyricLine?.Dot3OffsetY ?? 0.0;

        public string CollapsedInterludeNextLyric
        {
            get
            {
                if (!IsActiveLyricInterlude || CurrentLyricIndex < 0) return string.Empty;
                for (int i = CurrentLyricIndex + 1; i < LyricsLines.Count; i++)
                {
                    var line = LyricsLines[i];
                    if (!line.IsInterlude && !string.IsNullOrWhiteSpace(line.Text))
                        return line.Text;
                }
                return string.Empty;
            }
        }

        public bool HasCollapsedInterludeNextLyric => !string.IsNullOrWhiteSpace(CollapsedInterludeNextLyric);

        private void NotifyInterludeDotsChanged()
        {
            OnPropertyChanged(nameof(ActiveDot1Opacity));
            OnPropertyChanged(nameof(ActiveDot2Opacity));
            OnPropertyChanged(nameof(ActiveDot3Opacity));
            OnPropertyChanged(nameof(ActiveDot1Scale));
            OnPropertyChanged(nameof(ActiveDot2Scale));
            OnPropertyChanged(nameof(ActiveDot3Scale));
            OnPropertyChanged(nameof(ActiveDot1OffsetY));
            OnPropertyChanged(nameof(ActiveDot2OffsetY));
            OnPropertyChanged(nameof(ActiveDot3OffsetY));
        }







        public MediaViewModel(IMediaService mediaService, ISettingsService? settingsService = null, ILyricsService? lyricsService = null)



        {



            _mediaService = mediaService;



            _settingsService = settingsService;



            _lyricsService = lyricsService ?? new LyricsService();



            _mediaService.MediaTrackChanged += OnMediaTrackChanged;



            _mediaService.PlaybackStateChanged += OnPlaybackStateChanged;



            ThemeManager.DynamicAccentRefreshRequested += OnDynamicAccentRefreshRequested;







            _timelineTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };



            _timelineTimer.Tick += OnTimelineTimerTick;
            LoadSongOffsets();
            LoadLyricsSelections();



            _pauseGraceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };



            _pauseGraceTimer.Tick += OnPauseGraceTimerTick;







            LocalizationService.Instance.LanguageChanged += (_, _) => Application.Current?.Dispatcher.Invoke(() =>



            {



                OnPropertyChanged(nameof(DisplayTitle));



                OnPropertyChanged(nameof(DisplayArtist));



            });







            if (_settingsService?.CurrentSettings != null)



            {



                _lyricOffsetMs = _settingsService.CurrentSettings.LyricOffsetMs;

                _isLyricsExpanded = _settingsService.CurrentSettings.IsLyricsEnabled;

                _settingsService.SettingsChanged += OnSettingsChanged;
                ApplyLyricsSettings(_settingsService.CurrentSettings);

            }



            if (_mediaService.CurrentTrack != null && _mediaService.CurrentTrack.HasMedia)

            {

                OnMediaTrackChanged(_mediaService, _mediaService.CurrentTrack);

            }



        }







        private void OnSettingsChanged(object? sender, AppSettings settings)
        {
            Application.Current?.Dispatcher.Invoke(() => ApplyLyricsSettings(settings));
        }

        private void ApplyLyricsSettings(AppSettings? settings)
        {
            if (settings == null) return;

            LyricsKaraokeEnabled = settings.IsLyricsKaraokeEnabled;
            IsSyllableSyncEnabled = settings.IsSyllableSyncEnabled;
            LyricsBold = settings.LyricsBold;
            LyricsTextSize = Math.Clamp(settings.LyricsTextSize > 0 ? settings.LyricsTextSize : 12.0, 10.0, 14.0);
            ApplyLyricsAppearance();
        }

        private void ApplyLyricsAppearance()
        {
            bool karaokeFill = LyricsKaraokeEnabled && !IsCurrentLyricsUntimed && HasLyrics;
            for (int i = 0; i < LyricsLines.Count; i++)
            {
                LyricsLines[i].Configure(LyricsTextSize, LyricsBold);
                LyricsLines[i].SetActive(i == CurrentLyricIndex, karaokeFill);
            }

        }

        private void OnMediaTrackChanged(object? sender, MediaTrackInfo track)



        {



            Application.Current?.Dispatcher.Invoke(() =>



            {



                bool isSameTrack = string.Equals(Title, track.Title, StringComparison.OrdinalIgnoreCase) && string.Equals(Artist, track.Artist, StringComparison.OrdinalIgnoreCase);

                bool playbackStateTransitioned = !_lastAnchoredPlaybackState.HasValue || _lastAnchoredPlaybackState.Value != track.IsPlaying;
                _lastAnchoredPlaybackState = track.IsPlaying;
                _playbackRate = (track.PlaybackRate > 0.05 && track.PlaybackRate <= 8.0) ? track.PlaybackRate : 1.0;

                Title = track.Title;



                Artist = track.Artist;



                Thumbnail = track.Thumbnail;



                IsPlaying = track.IsPlaying;



                SourceAppId = track.SourceAppId;







                if (!IsSeeking)



                {
                    bool suppressPreSeekEcho = isSameTrack && IsPlaying && !playbackStateTransitioned &&
                                               DateTime.UtcNow < _suppressStalePositionSyncUntilUtc;

                    if (suppressPreSeekEcho)
                    {
                        if (Math.Abs((track.Position - _lastSeekTarget).TotalSeconds) <= 1.5)
                        {
                            _suppressStalePositionSyncUntilUtc = DateTime.MinValue;
                            _baseTrackPosition = track.Position;
                            _playbackStopwatch.Restart();
                            Position = track.Position;
                        }
                    }
                    else if (!isSameTrack || !IsPlaying || playbackStateTransitioned)
                    {
                        if (!isSameTrack)
                        {
                            string songKey = $"{track.Artist}:::{track.Title}".Trim().ToLowerInvariant();
                            if (!string.IsNullOrWhiteSpace(track.Title) && _songOffsets.TryGetValue(songKey, out int customOffset))
                            {
                                LyricOffsetMs = customOffset;
                            }
                            else
                            {
                                LyricOffsetMs = 0;
                            }
                        }
                        _baseTrackPosition = track.Position;
                        if (IsPlaying) _playbackStopwatch.Restart();
                        else _playbackStopwatch.Reset();
                        Position = track.Position;
                    }
                    else
                    {
                        // Track replay / loop detection: jumped back to start of song (only if duration did NOT change, as duration change indicates a pending track change)
                        bool isSameDuration = Math.Abs((track.Duration - Duration).TotalSeconds) <= 1.0;
                        if (isSameDuration && track.Position.TotalSeconds < 2.0 && Position.TotalSeconds > 10.0)
                        {
                            TriggerSongIntroTitle();
                        }

                        var currentEst = GetEstimatedPlaybackPosition();
                        double signedDeltaSec = (track.Position - currentEst).TotalSeconds;
                        double drift = Math.Abs(signedDeltaSec);
                        // Tightly synchronize playback position: snap if drift > 180ms, gently converge 50-180ms residual offsets
                        if (drift > 0.18)
                        {
                            _baseTrackPosition = track.Position;
                            _playbackStopwatch.Restart();
                            Position = track.Position;
                        }
                        else if (drift > 0.05)
                        {
                            _baseTrackPosition = currentEst + TimeSpan.FromSeconds(signedDeltaSec * 0.5);
                            _playbackStopwatch.Restart();
                        }
                    }
                    



                    Duration = track.Duration;



                }







                HasMedia = track.HasMedia;



                ThemeManager.IsMediaRunning = track.HasMedia;



                UpdateTimerState();



                UpdatePillState();







                if (HasMedia)



                {



                    _restoreAccentCts?.Cancel();

                    _restoreAccentCts?.Dispose();

                    _restoreAccentCts = null;



                    ApplyAlbumArtAccentIfAvailable();



                }



                else



                {



                    _lastLoadedLyricTitle = string.Empty;



                    _lastLoadedLyricArtist = string.Empty;



                    LyricsLines.Clear();

                    ActiveLyricProgress = 0;
                    IsCurrentLyricsUntimed = false;

                    HasLyrics = false;



                    IsLoadingLyrics = false;



                    LyricsStatusMessage = string.Empty;

                    LyricsSourceInfo = string.Empty;



                    PreviousLyricText = string.Empty;



                    ActiveLyricText = string.Empty;
                    ActiveBackgroundLyricText = string.Empty;



                    UpcomingLyricText = string.Empty;



                    CurrentLyricIndex = -1;



                    OnPropertyChanged(nameof(CurrentLyricLine));



                    OnPropertyChanged(nameof(IsActiveLyricInterlude));
                    OnPropertyChanged(nameof(IsCollapsedKaraokeActive));



                    OnPropertyChanged(nameof(IsCollapsedLyricsActive));
                    OnPropertyChanged(nameof(IsCollapsedKaraokeActive));



                    OnPropertyChanged(nameof(CollapsedDisplayLyricText));



                    ThemeManager.IsMediaRunning = false;



                    // Debounce restoring default accent (500ms) to prevent flashing default accent during session handoff (e.g. Spotify to YouTube)

                    _restoreAccentCts?.Cancel();

                    _restoreAccentCts?.Dispose();

                    _restoreAccentCts = new CancellationTokenSource();

                    var ct = _restoreAccentCts.Token;

                    _ = Task.Delay(500, ct).ContinueWith(t =>

                    {

                        if (!t.IsCanceled)

                        {

                            Application.Current?.Dispatcher.Invoke(() =>

                            {

                                if (!HasMedia)

                                {

                                    ThemeManager.RestoreDefaultAccent();

                                }

                            });

                        }

                    }, TaskScheduler.Default);



                }







                bool trackChanged = !string.Equals(track.Title, _lastLoadedLyricTitle, StringComparison.OrdinalIgnoreCase) ||



                                   !string.Equals(track.Artist, _lastLoadedLyricArtist, StringComparison.OrdinalIgnoreCase);







                if (trackChanged && HasMedia)
                {
                    _lastLoadedLyricTitle = track.Title ?? string.Empty;
                    _lastLoadedLyricArtist = track.Artist ?? string.Empty;
                    TriggerSongIntroTitle();
                    _ = FetchLyricsAsync(track.Title ?? string.Empty, track.Artist ?? string.Empty, track.Duration);
                }



            });



        }







        private void OnDynamicAccentRefreshRequested(object? sender, EventArgs e)



        {



            Application.Current?.Dispatcher.Invoke(ApplyAlbumArtAccentIfAvailable);



        }







        private void ApplyAlbumArtAccentIfAvailable()



        {



            if (HasMedia && (_settingsService?.CurrentSettings?.IsAlbumArtAccentEnabled ?? true))



            {



                if (Thumbnail is System.Windows.Media.Imaging.BitmapSource bmp)



                {



                    _ = Task.Run(() =>



                    {



                        try



                        {



                            var albumAccent = AlbumColorExtractor.ExtractDominantAccentColor(bmp);



                            if (albumAccent.HasValue)



                            {



                                Application.Current?.Dispatcher.Invoke(() =>



                                {



                                    ThemeManager.ApplyDynamicAccent(albumAccent.Value);



                                });



                            }



                        }



                        catch { }



                    });



                }



            }



        }







        private void OnPlaybackStateChanged(object? sender, bool isPlaying)



        {



            Application.Current?.Dispatcher.Invoke(() =>



            {



                IsPlaying = isPlaying;
                if (_lastAnchoredPlaybackState != isPlaying)
                {
                    _lastAnchoredPlaybackState = isPlaying;
                    if (isPlaying)
                    {
                        _baseTrackPosition = Position;
                        _playbackStopwatch.Restart();
                    }
                    else
                    {
                        _playbackStopwatch.Stop();
                        _baseTrackPosition = Position;
                    }
                }



                UpdateTimerState();



                UpdatePillState();



            });



        }







        private int _lastHeaderMinute = -1;







        private TimeSpan GetEstimatedPlaybackPosition()
        {
            if (!_playbackStopwatch.IsRunning || _playbackRate <= 0.05)
                return _baseTrackPosition;

            long scaledTicks = Math.Abs(_playbackRate - 1.0) < 0.001
                ? _playbackStopwatch.Elapsed.Ticks
                : (long)(_playbackStopwatch.Elapsed.Ticks * _playbackRate);
            return _baseTrackPosition + TimeSpan.FromTicks(scaledTicks);
        }

        public Func<bool>? ShouldRenderHighFrequency { get; set; }

        private void OnTimelineTimerTick(object? sender, EventArgs e)



        {



            // Smooth 30 FPS (33ms) hanya saat karaoke terlihat & diputar; hemat CPU/GPU saat tersembunyi atau tab lain
            bool highFreqVisible = ShouldRenderHighFrequency == null || ShouldRenderHighFrequency();
            double targetIntervalMs;
            if (!highFreqVisible)
            {
                targetIntervalMs = 350.0;
            }
            else
            {
                bool isKaraokeActivelyRendering = LyricsKaraokeEnabled && HasLyrics && IsPlaying && !IsCurrentLyricsUntimed &&
                    ((!PetCompanionService.Instance.IsNotchExpanded && IsCollapsedLyricsActive) ||
                     (PetCompanionService.Instance.IsNotchExpanded && IsLyricsExpanded));
                targetIntervalMs = isKaraokeActivelyRendering
                    ? 33.0
                    : (PetCompanionService.Instance.IsNotchExpanded ? 100.0 : 140.0);
            }
            if (Math.Abs(_timelineTimer.Interval.TotalMilliseconds - targetIntervalMs) > 1.0)
            {
                _timelineTimer.Interval = TimeSpan.FromMilliseconds(targetIntervalMs);
            }

            if (!IsSeeking && IsPlaying && HasMedia && Duration > TimeSpan.Zero)
            {
                var exactPosition = GetEstimatedPlaybackPosition();
                if (exactPosition > Duration) exactPosition = Duration;
                if (exactPosition < TimeSpan.Zero) exactPosition = TimeSpan.Zero;
                if (exactPosition != Position)
                {
                    Position = exactPosition;
                }
            }







            int currentMin = DateTime.Now.Minute;



            if (currentMin != _lastHeaderMinute)



            {



                _lastHeaderMinute = currentMin;



                OnPropertyChanged(nameof(CurrentHeaderDateTime));



            }



        }







        private void UpdateTimerState()



        {



            if (IsPlaying && HasMedia && Duration > TimeSpan.Zero)



            {



                if (!_timelineTimer.IsEnabled)



                {



                    _timelineTimer.Start();



                }



            }



            else



            {



                if (_timelineTimer.IsEnabled)



                {



                    _timelineTimer.Stop();



                }



            }



        }







        private void UpdatePillState()



        {



            if (!HasMedia)



            {



                _pauseGraceTimer.Stop();



                if (_isPillActive)



                {



                    _isPillActive = false;



                    OnPropertyChanged(nameof(IsActive));



                }



                return;



            }







            if (IsPlaying)



            {



                _pauseGraceTimer.Stop();



                if (!_isPillActive)



                {



                    _isPillActive = true;



                    OnPropertyChanged(nameof(IsActive));



                }



            }



            else



            {



                // When paused or stopped, keep media pill active for 3 seconds before switching notch to without-media



                if (_isPillActive)



                {



                    _pauseGraceTimer.Stop();



                    _pauseGraceTimer.Start();



                }



            }



        }







        private void OnPauseGraceTimerTick(object? sender, EventArgs e)



        {



            _pauseGraceTimer.Stop();



            if (!IsPlaying && _isPillActive)



            {



                _isPillActive = false;



                OnPropertyChanged(nameof(IsActive));



            }



        }







        private async Task FetchLyricsAsync(string rawTitle, string rawArtist, TimeSpan duration)
        {
            _lyricsCts?.Cancel();
            _lyricsCts?.Dispose();
            _lyricsCts = new CancellationTokenSource();
            var ct = _lyricsCts.Token;

            _baseLrcOffsetMs = 0;
            string songKey = $"{rawArtist}:::{rawTitle}".Trim().ToLowerInvariant();

            Application.Current?.Dispatcher.Invoke(() =>
            {
                LyricsLines.Clear();
                HasLyrics = false;
                IsLoadingLyrics = true;
                LyricsStatusMessage = LocalizationService.Instance["Media.SearchingLyrics"];
                LyricsSourceInfo = string.Empty;
                PreviousLyricText = string.Empty;
                ActiveLyricText = string.Empty;
                ActiveBackgroundLyricText = string.Empty;
                UpcomingLyricText = string.Empty;
                ActiveLyricProgress = 0;
                IsCurrentLyricsUntimed = false;
                CurrentLyricIndex = -1;
                ResetLyricsCandidates();
                OnPropertyChanged(nameof(CurrentLyricLine));
                OnPropertyChanged(nameof(IsActiveLyricInterlude));
                OnPropertyChanged(nameof(IsCollapsedLyricsActive));
                OnPropertyChanged(nameof(IsCollapsedKaraokeActive));
                OnPropertyChanged(nameof(CollapsedDisplayLyricText));
            });

            if (string.IsNullOrWhiteSpace(rawTitle))
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    IsLoadingLyrics = false;
                    LyricsStatusMessage = string.Empty;
                    LyricsSourceInfo = string.Empty;
                    OnPropertyChanged(nameof(CurrentLyricLine));
                    OnPropertyChanged(nameof(IsActiveLyricInterlude));
                    OnPropertyChanged(nameof(IsCollapsedLyricsActive));
                    OnPropertyChanged(nameof(IsCollapsedKaraokeActive));
                    OnPropertyChanged(nameof(CollapsedDisplayLyricText));
                });
                return;
            }

            try
            {
                var fetch = await _lyricsService.GetLyricsCandidatesAsync(rawTitle, rawArtist, duration, ct);

                if (ct.IsCancellationRequested) return;

                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (!string.Equals(Title, rawTitle, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(Artist, rawArtist, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    IsLoadingLyrics = false;

                    if (fetch.Candidates.Count == 0)
                    {
                        HasLyrics = false;
                        LyricsStatusMessage = LocalizationService.Instance["Media.LyricsNotFound"];
                        LyricsSourceInfo = string.Empty;
                        ResetLyricsCandidates();
                    }
                    else
                    {
                        PopulateLyricsCandidates(fetch, songKey);
                        ApplySelectedLyricsCandidate(fetch, songKey);
                    }

                    OnPropertyChanged(nameof(CurrentLyricLine));
                    OnPropertyChanged(nameof(IsActiveLyricInterlude));
                    OnPropertyChanged(nameof(IsCollapsedLyricsActive));
                    OnPropertyChanged(nameof(IsCollapsedKaraokeActive));
                    OnPropertyChanged(nameof(CollapsedDisplayLyricText));
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Warning(ex, "Error fetching lyrics for {Title}", rawTitle);
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    IsLoadingLyrics = false;
                    HasLyrics = false;
                    LyricsStatusMessage = LocalizationService.Instance["Media.LyricsUnavailable"];
                    LyricsSourceInfo = string.Empty;
                    ResetLyricsCandidates();
                    OnPropertyChanged(nameof(CurrentLyricLine));
                    OnPropertyChanged(nameof(IsActiveLyricInterlude));
                    OnPropertyChanged(nameof(IsCollapsedLyricsActive));
                    OnPropertyChanged(nameof(IsCollapsedKaraokeActive));
                    OnPropertyChanged(nameof(CollapsedDisplayLyricText));
                });
            }
        }

        private static double ComputeSyllableProgress(System.Collections.Generic.List<SyllableItem> syllables, int textLen, TimeSpan effectivePos)
        {
            double totalChars = Math.Max(1, textLen);
            if (effectivePos < syllables[0].StartTime) return 0.0;
            if (effectivePos >= syllables[^1].EndTime) return 1.0;

            double charPos = 0;
            bool found = false;

            for (int i = 0; i < syllables.Count; i++)
            {
                var s = syllables[i];
                if (effectivePos >= s.StartTime && effectivePos <= s.EndTime)
                {
                    double dur = (s.EndTime - s.StartTime).TotalSeconds;
                    double sylProgress = dur > 0.001
                        ? Math.Clamp((effectivePos - s.StartTime).TotalSeconds / dur, 0.0, 1.0)
                        : 1.0;
                    charPos = s.CharStartIndex + (sylProgress * s.CharLength);
                    found = true;
                    break;
                }
                else if (i + 1 < syllables.Count && effectivePos > s.EndTime && effectivePos < syllables[i + 1].StartTime)
                {
                    charPos = s.CharStartIndex + s.CharLength;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                charPos = effectivePos >= syllables[^1].EndTime ? totalChars : 0;
            }

            return Math.Clamp(charPos / totalChars, 0.0, 1.0);
        }

        private void UpdateKaraokeProgress(int bestIdx, TimeSpan effectivePos)
        {
            if (!HasLyrics || IsCurrentLyricsUntimed || bestIdx < 0 || bestIdx >= LyricsLines.Count)
            {
                if (ActiveLyricProgress != 0.0) ActiveLyricProgress = 0.0;
                if (ActiveBackgroundLyricProgress != 0.0) ActiveBackgroundLyricProgress = 0.0;
                return;
            }

            var line = LyricsLines[bestIdx];
            if (line.IsInterlude)
            {
                if (ActiveLyricProgress != 0.0) ActiveLyricProgress = 0.0;
                if (ActiveBackgroundLyricProgress != 0.0) ActiveBackgroundLyricProgress = 0.0;

                TimeSpan interludeEnd = line.EndTime
                    ?? (bestIdx + 1 < LyricsLines.Count
                        ? LyricsLines[bestIdx + 1].Time
                        : (Duration > line.Time ? Duration : line.Time + TimeSpan.FromSeconds(5)));

                if (line.UpdateCountdown(effectivePos, interludeEnd))
                {
                    NotifyInterludeDotsChanged();
                }
                return;
            }

            double progress;

            // 1. Syllable-synced mode (True Syllable Timing)
            if (IsSyllableSyncEnabled && line.HasSyllables && line.Syllables.Count > 0)
            {
                progress = ComputeSyllableProgress(line.Syllables, line.Text?.Length ?? 1, effectivePos);
            }
            else
            {
                // 2. Line-synced mode (Poni karSpan natural duration algorithm)
                TimeSpan start = line.Time;
                TimeSpan next = bestIdx + 1 < LyricsLines.Count
                    ? LyricsLines[bestIdx + 1].Time
                    : (Duration > TimeSpan.Zero ? Duration : start + TimeSpan.FromSeconds(4));

                double intervalSec = (next - start).TotalSeconds;
                if (intervalSec <= 0.05)
                {
                    if (ActiveLyricProgress != 1.0) ActiveLyricProgress = 1.0;
                    return;
                }

                string text = line.Text?.Trim() ?? string.Empty;
                bool isCjk = Regex.IsMatch(text, @"[\u3040-\u30ff\u3400-\u9fff\uac00-\ud7a3]");
                double beats = isCjk
                    ? Regex.Replace(text, @"\s+", "").Length * 0.6
                    : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

                double naturalDurSec = Math.Max(4.0, 1.0 + beats * 0.45);
                // Rule 90%: sapuan karaoke selesai pada 90% waktu jeda sebelum baris berikutnya agar ada jeda napas alami
                double activeSpanSec = Math.Max(0.3, Math.Min(intervalSec * 0.9, naturalDurSec));

                double elapsedSec = (effectivePos - start).TotalSeconds;
                progress = Math.Clamp(elapsedSec / activeSpanSec, 0.0, 1.0);
            }

            if (Math.Abs(ActiveLyricProgress - progress) > 0.0005 || progress == 0.0 || progress == 1.0)
            {
                ActiveLyricProgress = progress;
            }

            double bgProgress = 0.0;
            if (line.HasBackgroundText)
            {
                if (IsSyllableSyncEnabled && line.HasBackgroundSyllables)
                {
                    bgProgress = ComputeSyllableProgress(line.BackgroundSyllables, line.BackgroundText.Length, effectivePos);
                }
                else
                {
                    // Background vocals usually trail slightly behind the lead vocal line
                    bgProgress = Math.Clamp((progress - 0.25) / 0.75, 0.0, 1.0);
                }
            }

            if (Math.Abs(ActiveBackgroundLyricProgress - bgProgress) > 0.0005 || bgProgress == 0.0 || bgProgress == 1.0)
            {
                ActiveBackgroundLyricProgress = bgProgress;
            }
        }

        private void ResetLyricsCandidates()
        {
            _fetchedLyricsCandidates = new List<LyricsCandidate>();
            _candidatesSongKey = string.Empty;
            _autoLyricsCandidateId = 0;
            LyricsCandidates.Clear();
            HasLyricsCandidateChoices = false;
            IsLyricsVersionPickerOpen = false;
            IsCurrentLyricsSyllableSynced = false;
            IsAutoLyricsCandidateSelected = true;
            SelectedLyricsVersionLabel = string.Empty;
        }

        private void PopulateLyricsCandidates(LyricsFetchResult fetch, string songKey)
        {
            _fetchedLyricsCandidates = fetch.Candidates;
            _candidatesSongKey = songKey;
            _autoLyricsCandidateId = fetch.AutoCandidateId;

            LyricsCandidates.Clear();
            foreach (var candidate in fetch.Candidates)
            {
                string durationText = string.Empty;
                if (candidate.Duration.HasValue && candidate.Duration.Value > 0)
                {
                    var duration = TimeSpan.FromSeconds(candidate.Duration.Value);
                    durationText = duration.TotalHours >= 1
                        ? duration.ToString(@"h\:mm\:ss")
                        : duration.ToString(@"m\:ss");
                }

                LyricsCandidates.Add(new LyricsCandidateViewModel
                {
                    Id = candidate.Id,
                    TrackName = candidate.TrackName,
                    ArtistName = candidate.ArtistName,
                    AlbumName = candidate.AlbumName,
                    DurationText = durationText,
                    Provider = candidate.Provider,
                    IsSyllableSynced = candidate.IsSyllableSynced,
                    TypeLabel = candidate.IsInstrumental ? "INSTRUMENTAL" : (candidate.IsSyllableSynced ? "SYLLABLE" : (candidate.IsSynced ? "SYNCED" : "PLAIN"))
                });
            }

            HasLyricsCandidateChoices = LyricsCandidates.Count > 1;
            if (!HasLyricsCandidateChoices)
            {
                IsLyricsVersionPickerOpen = false;
            }
        }

        private void ApplySelectedLyricsCandidate(LyricsFetchResult fetch, string songKey)
        {
            LyricsCandidate? selected = null;
            if (_lyricsSelections.TryGetValue(songKey, out int pinnedId) && pinnedId > 0)
            {
                foreach (var candidate in fetch.Candidates)
                {
                    if (candidate.Id == pinnedId)
                    {
                        selected = candidate;
                        break;
                    }
                }
            }

            bool isAuto = selected == null;
            if (selected == null)
            {
                foreach (var candidate in fetch.Candidates)
                {
                    if (candidate.Id == fetch.AutoCandidateId)
                    {
                        selected = candidate;
                        break;
                    }
                }
                selected ??= fetch.Candidates[0];
            }

            IsAutoLyricsCandidateSelected = isAuto;
            MarkSelectedLyricsCandidate(selected);
            ApplyLyricsResult(selected.Result);
        }

        private void MarkSelectedLyricsCandidate(LyricsCandidate selected)
        {
            int selectedIndex = -1;
            for (int i = 0; i < LyricsCandidates.Count; i++)
            {
                bool isSelected = LyricsCandidates[i].Id == selected.Id;
                LyricsCandidates[i].IsSelected = isSelected;
                if (isSelected) selectedIndex = i;
            }

            SelectedLyricsVersionLabel = selectedIndex >= 0
                ? $"{selectedIndex + 1}/{LyricsCandidates.Count}"
                : string.Empty;
        }

        private void ApplyLyricsResult(LyricsResult result)
        {
            LyricsLines.Clear();
            CurrentLyricIndex = -1;
            PreviousLyricText = string.Empty;
            ActiveLyricText = string.Empty;
            ActiveBackgroundLyricText = string.Empty;
            UpcomingLyricText = string.Empty;
            ActiveLyricProgress = 0;
            IsCurrentLyricsUntimed = false;
            _baseLrcOffsetMs = result.IsSynced ? result.BaseOffsetMs : 0;

            if (result.IsInstrumental)
            {
                HasLyrics = false;
                LyricsStatusMessage = LocalizationService.Instance["Media.Instrumental"];
                LyricsSourceInfo = $"{result.Provider} · INSTRUMENTAL";
            }
            else if (result.Found && result.Lines.Count > 0)
            {
                HasLyrics = true;
                LyricsStatusMessage = string.Empty;
                LyricsSourceInfo = result.IsSyllableSynced
                    ? $"{result.Provider} · SYLLABLE"
                    : (result.IsSynced ? $"{result.Provider} · SYNCED" : $"{result.Provider} · NOT TIMED");
                IsCurrentLyricsUntimed = !result.IsSynced;
                IsCurrentLyricsSyllableSynced = result.IsSyllableSynced;

                if (result.IsSynced)
                {
                    if (result.Lines.Count > 0 && result.Lines[0].Time.TotalSeconds >= 4.5)
                    {
                        LyricsLines.Add(new LyricsLineViewModel(TimeSpan.Zero, "•••", isInterlude: true)
                        {
                            EndTime = result.Lines[0].Time
                        });
                    }

                    for (int i = 0; i < result.Lines.Count; i++)
                    {
                        var current = result.Lines[i];
                        if (string.IsNullOrWhiteSpace(current.Text))
                        {
                            LyricsLines.Add(new LyricsLineViewModel(current.Time, "•••", isInterlude: true));
                        }
                        else
                        {
                            string mainText = current.Text;
                            string bgText = current.BackgroundText ?? string.Empty;
                            var mainSyl = current.Syllables ?? new List<SyllableItem>();
                            var bgSyl = current.BackgroundSyllables ?? new List<SyllableItem>();

                            // Fallback when provider did not emit explicit x-bg / Background tags (works for both LRC and syllable-synced):
                            // 1) Standalone parenthesized line "(Don't let go)" right after a lead line (within 4.5s)
                            // 2) Inline trailing parentheses: "You and I (Don't let go)"
                            if (string.IsNullOrWhiteSpace(bgText))
                            {
                                var standaloneMatch = Regex.Match(mainText, @"^\s*\(([^()]{2,70})\)\s*$");
                                if (standaloneMatch.Success && LyricsLines.Count > 0)
                                {
                                    string candBg = standaloneMatch.Groups[1].Value.Trim();
                                    bool isMetaTag = Regex.IsMatch(candBg, @"\b(remix|edit|mix|version|instrumental)\b\s*$", RegexOptions.IgnoreCase);
                                    var prevVm = LyricsLines[^1];
                                    if (!isMetaTag && !prevVm.IsInterlude && string.IsNullOrWhiteSpace(prevVm.BackgroundText) &&
                                        (current.Time - prevVm.Time) <= TimeSpan.FromSeconds(4.5))
                                    {
                                        prevVm.BackgroundText = candBg;
                                        if (mainSyl != null && mainSyl.Count > 0)
                                        {
                                            var detachedBgSyls = new System.Collections.Generic.List<SyllableItem>(mainSyl.Count);
                                            foreach (var s in mainSyl)
                                            {
                                                detachedBgSyls.Add(new SyllableItem
                                                {
                                                    StartTime = s.StartTime,
                                                    EndTime = s.EndTime,
                                                    Text = s.Text.Trim('(', ')').Trim(),
                                                    CharStartIndex = Math.Max(0, s.CharStartIndex - 1),
                                                    CharLength = s.CharLength
                                                });
                                            }
                                            prevVm.BackgroundSyllables = detachedBgSyls;
                                        }
                                        continue;
                                    }
                                    mainText = candBg;
                                }
                                else
                                {
                                    var bgMatch = Regex.Match(mainText, @"^(.{3,}?)\s*\(([^()]{2,70})\)\s*$");
                                    if (bgMatch.Success)
                                    {
                                        int openParenIdx = bgMatch.Groups[1].Length;
                                        mainText = bgMatch.Groups[1].Value.Trim();
                                        bgText = bgMatch.Groups[2].Value.Trim();

                                        if (mainSyl != null && mainSyl.Count > 0)
                                        {
                                            var splitMain = new System.Collections.Generic.List<SyllableItem>();
                                            var splitBg = new System.Collections.Generic.List<SyllableItem>();
                                            int bgOffset = bgMatch.Groups[2].Index;

                                            foreach (var s in mainSyl)
                                            {
                                                if (s.CharStartIndex >= openParenIdx)
                                                {
                                                    string cleanSylText = s.Text.Trim('(', ')').Trim();
                                                    int adjStart = Math.Max(0, s.CharStartIndex - bgOffset);
                                                    splitBg.Add(new SyllableItem
                                                    {
                                                        StartTime = s.StartTime,
                                                        EndTime = s.EndTime,
                                                        Text = cleanSylText,
                                                        CharStartIndex = adjStart,
                                                        CharLength = Math.Min(cleanSylText.Length, Math.Max(1, bgText.Length - adjStart))
                                                    });
                                                }
                                                else
                                                {
                                                    splitMain.Add(s);
                                                }
                                            }
                                            mainSyl = splitMain;
                                            bgSyl = splitBg;
                                        }
                                    }
                                }
                            }

                            var vm = new LyricsLineViewModel(current.Time, mainText)
                            {
                                EndTime = current.EndTime,
                                BackgroundText = bgText,
                                Syllables = mainSyl,
                                BackgroundSyllables = bgSyl
                            };
                            LyricsLines.Add(vm);
                        }
                    }

                    FoldOverlappingBackgroundLines();
                    InsertInstrumentalInterludes();
                }
                else
                {
                    double stepSeconds = Duration.TotalSeconds > 10 && result.Lines.Count > 0
                        ? Duration.TotalSeconds / result.Lines.Count
                        : 4.0;

                    for (int i = 0; i < result.Lines.Count; i++)
                    {
                        LyricsLines.Add(new LyricsLineViewModel(TimeSpan.FromSeconds(i * stepSeconds), result.Lines[i].Text));
                    }
                }

                foreach (var line in LyricsLines)
                {
                    line.Configure(LyricsTextSize, LyricsBold);
                }

                UpdateLyricsPosition(Position);
                ActiveLyricChanged?.Invoke(this, CurrentLyricIndex >= 0 ? CurrentLyricIndex : 0);
                if (IsLyricsExpanded)
                {
                    LyricsExpansionChanged?.Invoke(this, true);
                }
            }
            else
            {
                HasLyrics = false;
                LyricsStatusMessage = LocalizationService.Instance["Media.LyricsNotFound"];
                LyricsSourceInfo = string.Empty;
            }

            OnPropertyChanged(nameof(CurrentLyricLine));
            OnPropertyChanged(nameof(IsActiveLyricInterlude));
            OnPropertyChanged(nameof(CollapsedInterludeNextLyric));
            OnPropertyChanged(nameof(HasCollapsedInterludeNextLyric));
            OnPropertyChanged(nameof(IsCollapsedLyricsActive));
            OnPropertyChanged(nameof(IsCollapsedKaraokeActive));
            OnPropertyChanged(nameof(CollapsedDisplayLyricText));
            NotifyInterludeDotsChanged();
        }

        [RelayCommand]
        public void ToggleLyricsVersionPicker()
        {
            if (!HasLyricsCandidateChoices)
            {
                IsLyricsVersionPickerOpen = false;
                return;
            }
            IsLyricsVersionPickerOpen = !IsLyricsVersionPickerOpen;
        }

        [RelayCommand]
        public void SelectLyricsCandidate(LyricsCandidateViewModel? candidate)
        {
            if (candidate == null) return;

            LyricsCandidate? match = null;
            foreach (var item in _fetchedLyricsCandidates)
            {
                if (item.Id == candidate.Id)
                {
                    match = item;
                    break;
                }
            }
            if (match == null) return;

            IsLyricsVersionPickerOpen = false;
            IsAutoLyricsCandidateSelected = false;
            MarkSelectedLyricsCandidate(match);
            ApplyLyricsResult(match.Result);
            SaveLyricSelection(match.Id);
        }

        [RelayCommand]
        public void UseAutoLyricsCandidate()
        {
            IsLyricsVersionPickerOpen = false;
            IsAutoLyricsCandidateSelected = true;
            SaveLyricSelection(null);

            LyricsCandidate? auto = null;
            foreach (var item in _fetchedLyricsCandidates)
            {
                if (item.Id == _autoLyricsCandidateId)
                {
                    auto = item;
                    break;
                }
            }
            if (auto == null && _fetchedLyricsCandidates.Count > 0)
            {
                auto = _fetchedLyricsCandidates[0];
            }
            if (auto == null) return;

            MarkSelectedLyricsCandidate(auto);
            ApplyLyricsResult(auto.Result);
        }

        partial void OnIsLyricsExpandedChanged(bool value)
        {
            if (!value)
            {
                IsLyricsVersionPickerOpen = false;
            }
        }

        private void LoadLyricsSelections()
        {
            try
            {
                if (File.Exists(_lyricsSelectionsPath))
                {
                    var json = File.ReadAllText(_lyricsSelectionsPath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
                    if (dict != null)
                    {
                        foreach (var kvp in dict)
                        {
                            _lyricsSelections[kvp.Key] = kvp.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to load LyricsSelection.json");
            }
        }

        private void SaveLyricSelection(int? candidateId)
        {
            string songKey = _candidatesSongKey;
            if (string.IsNullOrWhiteSpace(songKey)) return;

            if (candidateId.HasValue && candidateId.Value > 0)
            {
                _lyricsSelections[songKey] = candidateId.Value;
            }
            else
            {
                _lyricsSelections.TryRemove(songKey, out _);
            }
            SaveLyricsSelectionsAsync();
        }

        private void SaveLyricsSelectionsAsync()
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    string dir = Path.GetDirectoryName(_lyricsSelectionsPath)!;
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    var json = JsonSerializer.Serialize(_lyricsSelections);
                    await File.WriteAllTextAsync(_lyricsSelectionsPath, json);
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed to write LyricsSelection.json");
                }
            });
        }
        private void UpdateLyricsPosition(TimeSpan currentPos)



        {



            if (!HasLyrics || LyricsLines.Count == 0)



            {



                return;



            }







            // Automatic calibration (embedded LRC offset + system latency compensation) + user manual offset



            int totalOffset = TotalLyricOffsetMs;



            var effectivePos = totalOffset != 0 



                ? currentPos.Add(TimeSpan.FromMilliseconds(totalOffset)) 



                : currentPos;

            bool karaokeFill = LyricsKaraokeEnabled && !IsCurrentLyricsUntimed && HasLyrics;







            int bestIdx = -1;
            int hint = CurrentLyricIndex;
            if (hint >= 0 && hint < LyricsLines.Count && LyricsLines[hint].Time <= effectivePos)
            {
                bestIdx = hint;
                for (int i = hint + 1; i < LyricsLines.Count; i++)
                {
                    if (LyricsLines[i].Time <= effectivePos)
                    {
                        bestIdx = i;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            else
            {
                int lo = 0;
                int hi = (hint >= 0 && hint < LyricsLines.Count) ? hint - 1 : LyricsLines.Count - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (LyricsLines[mid].Time <= effectivePos)
                    {
                        bestIdx = mid;
                        lo = mid + 1;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }
            }







            if (bestIdx == -1)



            {



                bestIdx = 0;



            }







            if (bestIdx != CurrentLyricIndex)



            {



                int oldIdx = CurrentLyricIndex;



                CurrentLyricIndex = bestIdx;







                if (oldIdx == -1)



                {



                    for (int i = 0; i < LyricsLines.Count; i++)



                    {



                        LyricsLines[i].SetActive(i == bestIdx, karaokeFill);



                    }



                }



                else



                {



                    if (oldIdx >= 0 && oldIdx < LyricsLines.Count)



                    {



                        LyricsLines[oldIdx].SetActive(false, karaokeFill);



                    }



                    if (bestIdx >= 0 && bestIdx < LyricsLines.Count)



                    {



                        LyricsLines[bestIdx].SetActive(true, karaokeFill);



                    }



                }







                PreviousLyricText = bestIdx > 0 ? LyricsLines[bestIdx - 1].Text : string.Empty;



                ActiveLyricText = LyricsLines[bestIdx].Text;
                ActiveBackgroundLyricText = LyricsLines[bestIdx].BackgroundText ?? string.Empty;



                UpcomingLyricText = bestIdx + 1 < LyricsLines.Count ? LyricsLines[bestIdx + 1].Text : string.Empty;








                OnPropertyChanged(nameof(CurrentLyricLine));



                OnPropertyChanged(nameof(PreviousLyricLine));



                OnPropertyChanged(nameof(UpcomingLyricLine));



                OnPropertyChanged(nameof(IsActiveLyricInterlude));
                OnPropertyChanged(nameof(CollapsedInterludeNextLyric));
                OnPropertyChanged(nameof(HasCollapsedInterludeNextLyric));
                OnPropertyChanged(nameof(IsCollapsedKaraokeActive));



                OnPropertyChanged(nameof(CollapsedDisplayLyricText));
                NotifyInterludeDotsChanged();








                ActiveLyricChanged?.Invoke(this, bestIdx);



            }










        }







        [RelayCommand]



        public void ToggleLyrics()



        {



             IsLyricsExpanded = !IsLyricsExpanded;
            if (IsLyricsExpanded && Position.TotalSeconds <= 2.5)
            {
                TriggerSongIntroTitle();
            }

            if (_settingsService?.CurrentSettings != null)

             {

                _settingsService.CurrentSettings.IsLyricsEnabled = IsLyricsExpanded;

                _ = Task.Delay(400).ContinueWith(_ => _settingsService.SaveAsync(_settingsService.CurrentSettings));

            }



            OnPropertyChanged(nameof(IsCollapsedLyricsActive));
            OnPropertyChanged(nameof(IsCollapsedKaraokeActive));



            OnPropertyChanged(nameof(CollapsedDisplayLyricText));





            LyricsExpansionChanged?.Invoke(this, IsLyricsExpanded);



            if (IsLyricsExpanded && HasLyrics)



            {



                int targetIdx = CurrentLyricIndex >= 0 ? CurrentLyricIndex : 0;



                ActiveLyricChanged?.Invoke(this, targetIdx);



            }



        }







        [RelayCommand]



        public void IncreaseLyricOffset()



        {



            if (LyricOffsetMs < 5000)



            {



                LyricOffsetMs += 100;



                SaveLyricOffset();



                UpdateLyricsPosition(Position);



            }



        }







        [RelayCommand]



        public void DecreaseLyricOffset()



        {



            if (LyricOffsetMs > -5000)



            {



                LyricOffsetMs -= 100;



                SaveLyricOffset();



                UpdateLyricsPosition(Position);



            }



        }







        [RelayCommand]



        public void ResetLyricOffset()



        {



            LyricOffsetMs = 0;



            SaveLyricOffset();



            UpdateLyricsPosition(Position);



        }







                private void SaveLyricOffset()
        {
            string songKey = $"{Artist}:::{Title}".Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(Title))
            {
                if (LyricOffsetMs == 0)
                {
                    _songOffsets.TryRemove(songKey, out _);
                }
                else
                {
                    _songOffsets[songKey] = LyricOffsetMs;
                }
                SaveSongOffsetsAsync();
            }
        }

        private void LoadSongOffsets()
        {
            try
            {
                if (File.Exists(_songOffsetsPath))
                {
                    var json = File.ReadAllText(_songOffsetsPath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
                    if (dict != null)
                    {
                        foreach (var kvp in dict)
                        {
                            _songOffsets[kvp.Key] = kvp.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to load SongOffsets.json");
            }
        }

        private void SaveSongOffsetsAsync()
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    string dir = Path.GetDirectoryName(_songOffsetsPath)!;
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    var json = JsonSerializer.Serialize(_songOffsets);
                    await File.WriteAllTextAsync(_songOffsetsPath, json);
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed to write SongOffsets.json");
                }
            });
        }







        [RelayCommand]



        public async Task SeekToLyricLineAsync(LyricsLineViewModel? line)



        {



            if (line != null && line.Time >= TimeSpan.Zero)



            {



                await SeekToSecondsAsync(line.Time.TotalSeconds);



            }



        }







        [RelayCommand]



        public async Task SeekToActiveLyricAsync()



        {



            if (CurrentLyricLine != null)



            {



                await SeekToLyricLineAsync(CurrentLyricLine);



            }



        }







        [RelayCommand]



        public async Task SeekToPreviousLyricAsync()



        {



            if (PreviousLyricLine != null)



            {



                await SeekToLyricLineAsync(PreviousLyricLine);



            }



        }







        [RelayCommand]



        public async Task SeekToUpcomingLyricAsync()



        {



            if (UpcomingLyricLine != null)



            {



                await SeekToLyricLineAsync(UpcomingLyricLine);



            }



        }







        [RelayCommand(AllowConcurrentExecutions = true)]
        public async Task TogglePlayPauseAsync()
        {
            IsPlaying = !IsPlaying;
            await _mediaService.TogglePlayPauseAsync();
        }

        [RelayCommand(AllowConcurrentExecutions = true)]
        public async Task SkipNextAsync()
        {
            await _mediaService.SkipNextAsync();
        }

        [RelayCommand(AllowConcurrentExecutions = true)]
        public async Task SkipPreviousAsync()
        {
            await _mediaService.SkipPreviousAsync();
        }







        [RelayCommand]



        public async Task SeekToSecondsAsync(double seconds)



        {



            var target = TimeSpan.FromSeconds(seconds);
            _lastSeekTarget = target;
            _suppressStalePositionSyncUntilUtc = DateTime.UtcNow.AddMilliseconds(800);
            _baseTrackPosition = target;
            if (IsPlaying) _playbackStopwatch.Restart();
            else _playbackStopwatch.Reset();
            Position = target;



            UpdateLyricsPosition(target);



            await _mediaService.SeekToAsync(target);



        }

        private static readonly Regex OverlapVocalizationTokenRegex = new(
            @"^(?:o+h+|a+h+|u+h+|y+e+a+h*|m+h*m+|h+m+|n+a+h+|w+o+a+h+|w+o+h+|e+y+|h+e+y+|h+o+|l+a+|d+a+|b+a+|s+h+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OverlapNonWordRegex = new(
            @"[^\p{L}\p{N}\s']+",
            RegexOptions.Compiled);

        private void InsertInstrumentalInterludes()
        {
            for (int i = 0; i < LyricsLines.Count - 1; i++)
            {
                var curr = LyricsLines[i];
                var next = LyricsLines[i + 1];

                if (curr.IsInterlude)
                {
                    if (next.IsInterlude)
                    {
                        LyricsLines.RemoveAt(i + 1);
                        i--;
                        continue;
                    }
                    curr.EndTime ??= next.Time;
                    continue;
                }

                if (next.IsInterlude)
                {
                    next.EndTime ??= (i + 2 < LyricsLines.Count ? LyricsLines[i + 2].Time : null);
                    continue;
                }

                TimeSpan singEnd;
                bool hasExplicitEnd = false;
                if (curr.EndTime.HasValue && curr.EndTime.Value > curr.Time)
                {
                    singEnd = curr.EndTime.Value;
                    hasExplicitEnd = true;
                }
                else if (curr.HasSyllables && curr.Syllables[^1].EndTime > curr.Time)
                {
                    singEnd = curr.Syllables[^1].EndTime;
                    hasExplicitEnd = true;
                }
                else
                {
                    string txt = curr.Text?.Trim() ?? string.Empty;
                    bool isCjk = Regex.IsMatch(txt, @"[\u3040-\u30ff\u3400-\u9fff\uac00-\ud7a3]");
                    double units = isCjk
                        ? Regex.Replace(txt, @"\s+", "").Length * 0.55
                        : txt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                    double estSingSec = Math.Clamp(1.4 + units * 0.42 + (curr.HasBackgroundText ? 1.0 : 0.0), 2.4, 6.2);
                    singEnd = curr.Time + TimeSpan.FromSeconds(estSingSec);
                }

                double silentGapSec = (next.Time - singEnd).TotalSeconds;
                double thresholdSec = hasExplicitEnd ? 3.8 : 4.5;
                if (silentGapSec >= thresholdSec)
                {
                    TimeSpan interludeStart = hasExplicitEnd
                        ? singEnd + TimeSpan.FromMilliseconds(350)
                        : singEnd;
                    if (interludeStart < next.Time)
                    {
                        LyricsLines.Insert(i + 1, new LyricsLineViewModel(interludeStart, "•••", isInterlude: true)
                        {
                            EndTime = next.Time
                        });
                        i++;
                    }
                }
            }
        }

        /// <summary>
        /// Melipat baris echo/ad-lib yang waktunya tumpang tindih ke sub-baris BackgroundText baris utama sebelumnya,
        /// sehingga penyedia lirik tanpa tag eksplisit (seperti Apple/SpicyLyrics pada lagu duet/gema) tetap tampil rapi.
        /// </summary>
        private void FoldOverlappingBackgroundLines()
        {
            for (int i = 0; i + 1 < LyricsLines.Count; i++)
            {
                var prev = LyricsLines[i];
                var curr = LyricsLines[i + 1];

                if (!ShouldFoldAsOverlappingBackground(prev, curr))
                    continue;

                prev.BackgroundText = curr.Text;

                if (curr.HasSyllables)
                {
                    prev.BackgroundSyllables = curr.Syllables;
                }
                else
                {
                    var bgEnd = curr.EndTime ?? (curr.Time + TimeSpan.FromSeconds(2.5));
                    if (bgEnd <= curr.Time)
                        bgEnd = curr.Time + TimeSpan.FromSeconds(1.5);

                    prev.BackgroundSyllables = new List<SyllableItem>
                    {
                        new SyllableItem
                        {
                            StartTime = curr.Time,
                            EndTime = bgEnd,
                            Text = curr.Text,
                            CharStartIndex = 0,
                            CharLength = curr.Text.Length
                        }
                    };
                }

                if (curr.EndTime.HasValue && (!prev.EndTime.HasValue || curr.EndTime.Value > prev.EndTime.Value))
                {
                    prev.EndTime = curr.EndTime.Value;
                }

                // Hapus baris yang dilipat; i++ di akhir iterasi akan langsung melangkah ke pasangan baru setelah prev
                LyricsLines.RemoveAt(i + 1);
            }
        }

        private static bool ShouldFoldAsOverlappingBackground(LyricsLineViewModel prev, LyricsLineViewModel curr)
        {
            if (prev.IsInterlude || curr.IsInterlude)
                return false;

            if (prev.HasBackgroundText || curr.HasBackgroundText)
                return false;

            if (!prev.EndTime.HasValue)
                return false;

            double shiftSec = (curr.Time - prev.Time).TotalSeconds;
            double overlapSec = (prev.EndTime.Value - curr.Time).TotalSeconds;
            if (shiftSec < 0.25 || overlapSec < 0.25)
                return false;

            var prevTokens = TokenizeLyricWords(prev.Text);
            var currTokens = TokenizeLyricWords(curr.Text);
            if (prevTokens.Count == 0 || currTokens.Count == 0)
                return false;

            var prevSet = new HashSet<string>(prevTokens, StringComparer.Ordinal);
            int sharedCount = 0;
            for (int i = 0; i < currTokens.Count; i++)
            {
                if (prevSet.Contains(currTokens[i]))
                    sharedCount++;
            }

            double ratio = (double)sharedCount / currTokens.Count;
            bool isEcho = currTokens.Count <= prevTokens.Count + 1 &&
                          (ratio >= 0.99 || (ratio >= 0.70 && (overlapSec >= 0.75 || currTokens.Count <= 2)));

            if (isEcho)
                return true;

            return overlapSec >= 0.35 &&
                   currTokens.Count <= 3 &&
                   curr.Text.Length <= 22 &&
                   (currTokens.All(tok => OverlapVocalizationTokenRegex.IsMatch(tok)) ||
                    (prevTokens.Count >= 3 && currTokens.All(tok => tok.Length <= 3)));
        }

        private static List<string> TokenizeLyricWords(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new List<string>();

            string normalized = text.Replace('\u2019', '\'').Replace('\u2018', '\'');
            string cleaned = OverlapNonWordRegex.Replace(normalized, " ").ToLowerInvariant();
            var parts = cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var tokens = new List<string>(parts.Length);

            foreach (var part in parts)
            {
                string trimmed = part.Trim('\'');
                if (trimmed.Length > 0)
                    tokens.Add(trimmed);
            }

            return tokens;
        }



    }



}



