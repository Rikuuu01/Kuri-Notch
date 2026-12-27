using System;

using System.Threading;

using System.Threading.Tasks;

using System.Windows;

using System.Windows.Media;

using System.Windows.Threading;

using CommunityToolkit.Mvvm.ComponentModel;

using CommunityToolkit.Mvvm.Input;

using NotchWin.Interop;

using NotchWin.Models;

using NotchWin.Services;
using NotchWin.Services.Notifications;

using NotchWin.Widgets;

using Serilog;



namespace NotchWin.ViewModels

{

    public partial class NotchViewModel : ObservableObject

    {

        // Default geometry constants

        public const double CollapsedWidth = 186.0;

        public const double CollapsedHeight = 32.0;
        public const double CollapsedLyricsHeight = 42.0;

        public const double BaseExpandedWidth = 390.0;

        public const double ExpandedLyricsWidth = 540.0;

        public const double ExpandedWeatherWidth = 620.0;
        public const double MaxCollapsedLyricsWidth = 480.0;

        public const double ExpandedHeight = 264.0;

        public const double ExpandedControlCenterHeight = 318.0;

        public const double ExpandedMediaHeight = 248.0;
        public const double ExpandedMediaLyricsHeight = 316.0;
        public const double ExpandedMediaPickerHeight = 326.0;
        public const double ExpandedScreenTimeHeight = 374.0;
        public const double ExpandedTranslateHeight = 294.0;

        public const double ExpandedWeatherHeight = 300.0;

        public const double ExpandedHomeHeight = 264.0;

        public const double ExpandedPrayerHeight = 234.0;

        public const double ExpandedWaterHeight = 234.0;

        public const double ExpandedNoteHeight = 286.0;

        public const double ExpandedClipboardHeight = 286.0;

        public const double ExpandedTimerHeight = 234.0;

        public const double ExpandedShelfHeight = 234.0;



        // Additional row for the hover navbar above the shortcut dock (24px strip + 10px gap).

        public const double NavDockExtraHeight = 34.0;



        // Additional height for the Control Center download strip (24px strip + 5px gap + slack).

        private const double DownloadStripExtraHeight = 32.0;



        /// <summary>

        /// Lebar notch dinamis yang secara otomatis mengikuti ukuran slide terlebar di antara semua slide.

        /// Saat ini slide cuaca (620px) adalah yang terlebar, sehingga seluruh slide otomatis mengikuti 620px.

        /// Jika di masa depan ada slide baru yang lebih lebar, semua slide akan otomatis mengikuti lebar tersebut.

        /// </summary>

        public static double MaxExpandedWidth => Math.Max(BaseExpandedWidth, Math.Max(ExpandedLyricsWidth, ExpandedWeatherWidth));



        public const double ExpandedWidth = 620.0;



        // Radius for bottom-left and bottom-right corners

        public const double CollapsedCornerRadius = 16.0;

        public const double ExpandedCornerRadius = 22.0;



        private CancellationTokenSource? _collapseCts;

        private TimeSpan _collapseDelay = TimeSpan.FromMilliseconds(450);

        private CancellationTokenSource? _expandCts;

        private TimeSpan _expandDelay = TimeSpan.FromMilliseconds(280);

        private CancellationTokenSource? _peekCloseCts;

        private long _peekOpenedTick;

        private const int PeekMorphGuardMs = 700;

        private bool _lastPrayerEnabled = true;

        private DispatcherTimer? _waterAlarmSoundTimer;
        private readonly DispatcherTimer _timerAlternationTimer;

        private bool _alternateBetweenTimerAndStopwatch;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCollapsedTimerPhaseActive))]
        [NotifyPropertyChangedFor(nameof(ShowTimerIconInCollapsed))]
        [NotifyPropertyChangedFor(nameof(ShowStopwatchIconInCollapsed))]
        [NotifyPropertyChangedFor(nameof(IsCollapsedStopwatchDisplay))]
        private bool _isCollapsedTimerAlternatePhase;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCollapsedTimerPhaseActive))]
        private bool _isCollapsedDownloadPhaseActive;

        public bool IsCollapsedTimerPhaseActive => IsCollapsedTimerAlternatePhase && TimerStopwatch?.IsAnyTimerRunning == true && !IsCollapsedDownloadPhaseActive;

        public bool IsCollapsedStopwatchDisplay
        {
            get
            {
                if (TimerStopwatch == null) return false;
                if (TimerStopwatch.IsTimerRunning && TimerStopwatch.IsStopwatchRunning)
                {
                    return _alternateBetweenTimerAndStopwatch;
                }
                return TimerStopwatch.IsStopwatchRunning && !TimerStopwatch.IsTimerRunning;
            }
        }

        public bool ShowTimerIconInCollapsed => IsCollapsedTimerPhaseActive && !IsCollapsedStopwatchDisplay;
        public bool ShowStopwatchIconInCollapsed => IsCollapsedTimerPhaseActive && IsCollapsedStopwatchDisplay;

        public event EventHandler<bool>? HoverStretchChanged;

        [ObservableProperty]
        private NotchState _currentState = NotchState.Collapsed;

        partial void OnCurrentStateChanged(NotchState value)
        {
            UpdateTimerAlternationState();
        }



        [ObservableProperty]

        [NotifyPropertyChangedFor(nameof(PinRotationAngle))]

        [NotifyPropertyChangedFor(nameof(PinIconBrush))]

        [NotifyPropertyChangedFor(nameof(PinToolTipText))]

        private bool _isLockedExpanded;



        public LocalizationService L10n => LocalizationService.Instance;



        public double PinRotationAngle => IsLockedExpanded ? 0.0 : -45.0;



        public Brush PinIconBrush => IsLockedExpanded

            ? (Brush)(Application.Current?.FindResource("AccentLightBrush") ?? new SolidColorBrush(Color.FromRgb(59, 130, 246)))

            : new SolidColorBrush(Color.FromRgb(113, 113, 122));



        public string PinToolTipText => IsLockedExpanded

            ? L10n["Pin.Unpin"]

            : L10n["Pin.Pin"];



        public Func<bool>? IsCursorOverNotchCheck { get; set; }

        public bool IsCollapsePending => _collapseCts != null;

        public bool IsSlimBarPeekClosePending => _peekCloseCts != null;

        partial void OnIsLockedExpandedChanged(bool value)

        {

            if (!value && CurrentState == NotchState.Expanded)

            {

                if (IsCursorOverNotchCheck?.Invoke() == true)

                {

                    CancelPendingCollapse();

                    CancelPendingSlimBarPeekClose();

                    return;

                }

                ScheduleDelayedCollapse();

                if (IsSlimBarPeekActive)

                {

                    ScheduleSlimBarPeekClose((int)Math.Max(100, _collapseDelay.TotalMilliseconds) + 340);

                }

            }

        }



        [RelayCommand]

        public void TogglePin()

        {

            IsLockedExpanded = !IsLockedExpanded;

        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsNotchVisible))]
        [NotifyPropertyChangedFor(nameof(IsSlimBarVisible))]
        [NotifyPropertyChangedFor(nameof(IsFullscreenHidden))]
        [NotifyPropertyChangedFor(nameof(HideToolTipText))]
        private bool _isManualSlimHidden;

        public string HideToolTipText => IsManualSlimHidden
            ? L10n["Hide.Restore"]
            : L10n["Hide.ToSlim"];

        [RelayCommand]
        public void ToggleManualSlimHide()
        {
            CancelPendingExpand();
            CancelPendingCollapse();
            CancelPendingSlimBarPeekClose();

            if (IsManualSlimHidden)
            {
                IsManualSlimHidden = false;
                IsSlimBarPeekActive = false;
                Log.Information("Manual slim hide deactivated: Notch restored to normal visibility.");
            }
            else if (CurrentState == NotchState.Expanded && (IsCursorOverNotchCheck?.Invoke() == true))
            {
                // Saat toggle hide dinyalakan, biarkan notch tetap terbuka selama kursor
                // masih berada di dalam area notch; ketika kursor digerakkan keluar
                // barulah notch tertutup dan bermorph ke slim bar.
                IsManualSlimHidden = true;
                IsSlimBarPeekActive = true;
                _peekOpenedTick = 0L;
                if (IsLockedExpanded)
                {
                    IsLockedExpanded = false;
                }
                Log.Information("Manual slim hide armed: Notch stays open until cursor leaves.");
            }
            else if (IsFullscreenActive && IsSlimBarPeekActive)
            {
                IsLockedExpanded = false;
                IsSlimBarPeekActive = false;
                Collapse();
                Log.Information("Fullscreen peek dismissed via Hide button.");
            }
            else
            {
                IsManualSlimHidden = true;
                IsSlimBarPeekActive = false;
                IsLockedExpanded = false;
                Collapse();
                Log.Information("Manual slim hide activated: Notch will morph to slim bar.");
            }

            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }



        [ObservableProperty]
        private bool _showWeatherInCollapsedNotch = false;

        [ObservableProperty]
        private bool _showBatteryInCollapsedNotch = false;

        [ObservableProperty]
        private bool _showPetInCollapsedNotch = false;

        public bool IsCollapsedWeatherVisible => ShowWeatherInCollapsedNotch;
        public bool IsCollapsedBatteryVisible => ShowBatteryInCollapsedNotch && (Battery?.HasBattery == true);
        public bool IsCollapsedPetVisible => ShowPetInCollapsedNotch && IsPetEnabled;

        partial void OnShowWeatherInCollapsedNotchChanged(bool value)
        {
            OnPropertyChanged(nameof(IsCollapsedWeatherVisible));
            UpdateGeometryForState(CurrentState);
        }

        partial void OnShowBatteryInCollapsedNotchChanged(bool value)
        {
            OnPropertyChanged(nameof(IsCollapsedBatteryVisible));
            UpdateGeometryForState(CurrentState);
        }

        partial void OnShowPetInCollapsedNotchChanged(bool value)
        {
            OnPropertyChanged(nameof(IsCollapsedPetVisible));
            UpdateGeometryForState(CurrentState);
        }

        [ObservableProperty]

        private double _targetWidth = CollapsedWidth;

        partial void OnTargetWidthChanged(double oldValue, double newValue)
        {
            if (Math.Abs(oldValue - newValue) > 0.5)
            {
                StateAnimationRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        private double? _collapsedLyricsWidthOverride;



        [ObservableProperty]

        private bool _isWelcomeGreetingActive;

        partial void OnIsWelcomeGreetingActiveChanged(bool value)
        {
            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
        }



        [ObservableProperty]

        private double _targetHeight = CollapsedHeight;

        partial void OnTargetHeightChanged(double oldValue, double newValue)
        {
            if (Math.Abs(oldValue - newValue) > 0.5)
            {
                StateAnimationRequested?.Invoke(this, EventArgs.Empty);
            }
        }



        [ObservableProperty]

        private double _targetCornerRadius = CollapsedCornerRadius;



        public double CollapsedWidgetRowHeight =>
            (WidgetHost?.CurrentWidgetType == WidgetType.Media &&
             Media?.IsCollapsedLyricsActive == true &&
             !IsNotificationDropdownActive)
                ? CollapsedLyricsHeight
                : CollapsedHeight;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsNotchVisible))]
        [NotifyPropertyChangedFor(nameof(IsSlimBarVisible))]
        [NotifyPropertyChangedFor(nameof(CollapsedWidgetRowHeight))]
        private bool _isNotificationDropdownActive;

        partial void OnIsNotificationDropdownActiveChanged(bool value)
        {
            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            if (IsManualSlimHidden && !IsFullscreenActive && !IsSlimBarPeekActive)
            {
                VisibilityChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        [ObservableProperty]

        private bool _isContentVisible;



        [ObservableProperty]

        private string _statusText = "Kuri";



        [ObservableProperty]
        private bool _isPetEnabled = true;

        partial void OnIsPetEnabledChanged(bool value)
        {
            OnPropertyChanged(nameof(IsCollapsedPetVisible));
            UpdateGeometryForState(CurrentState);
        }



        [ObservableProperty]

        private bool _isPhoneShareEnabled = true;



        [ObservableProperty]

        private bool _isNotchTimerGlowEnabled = true;



        [ObservableProperty]

        private bool _isNotchAlertGlowEnabled = true;



        private readonly IMediaService _mediaService;

        private readonly IVolumeService _volumeService;

        private readonly IBatteryService _batteryService;

        private readonly ISettingsService _settingsService;

        private readonly IFullscreenDetector _fullscreenDetector;

        private readonly IDisplayService _displayService;

        private readonly IPrivacyService _privacyService;

        private readonly IBrightnessService _brightnessService;

        private readonly ISystemMonitorService _systemMonitorService;

        private readonly IWeatherService _weatherService;

        private readonly IPrayerTimesService _prayerService;

        private readonly ITodoService _todoService;

        private readonly INoteService _noteService;

        private readonly IClipboardService _clipboardService;

        private readonly IWaterTrackerService _waterService;

        private readonly ISoundNotificationService _soundNotificationService;

        private readonly IDownloadMonitorService _downloadService;

        private readonly IShelfService _shelfService;
        private readonly IWindowsNotificationService _windowsNotificationService;
        private readonly IKeyboardLockService _keyboardLockService;
        private bool _isBrightnessInitialized;
        private const int MaxNotificationQueueSize = 5;
        private static readonly TimeSpan NotificationDedupeWindow = TimeSpan.FromSeconds(4);
        private readonly System.Collections.Generic.Queue<NotificationBannerItem> _notificationQueue = new();
        private readonly System.Collections.Generic.Dictionary<string, DateTime> _recentNotificationKeys = new(StringComparer.OrdinalIgnoreCase);
        private DispatcherTimer? _notificationDropdownTimer;
        private DispatcherTimer? _queueAdvanceTimer;

        [ObservableProperty]
        private int _notificationQueueCount;

        public bool HasStackedNotifications => NotificationQueueCount > 0;
        public bool HasMultiStackedNotifications => NotificationQueueCount > 1;
        public string NotificationQueueBadgeText => NotificationQueueCount > 0 ? $"+{NotificationQueueCount}" : string.Empty;

        public bool HasSecondNotification => NotificationQueueCount >= 1;
        public bool HasBottomStack => NotificationQueueCount >= 2;
        public bool HasBottomMultiStack => NotificationQueueCount >= 3;
        public string BottomStackBadgeText => NotificationQueueCount >= 2 ? $"+{NotificationQueueCount - 1}" : string.Empty;

        partial void OnNotificationQueueCountChanged(int value)
        {
            OnPropertyChanged(nameof(HasStackedNotifications));
            OnPropertyChanged(nameof(HasMultiStackedNotifications));
            OnPropertyChanged(nameof(NotificationQueueBadgeText));
            OnPropertyChanged(nameof(HasSecondNotification));
            OnPropertyChanged(nameof(HasBottomStack));
            OnPropertyChanged(nameof(HasBottomMultiStack));
            OnPropertyChanged(nameof(BottomStackBadgeText));

            if (IsNotificationDropdownActive && CurrentState == NotchState.Collapsed)
            {
                UpdateGeometryForState(CurrentState);
                StateAnimationRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        [ObservableProperty]
        private bool _isDoNotDisturbEnabled;

        [RelayCommand]
        private void ToggleDoNotDisturb()
        {
            IsDoNotDisturbEnabled = !IsDoNotDisturbEnabled;
            var s = _settingsService.CurrentSettings;
            s.IsDoNotDisturbEnabled = IsDoNotDisturbEnabled;
            _ = _settingsService.SaveAsync(s);

            TriggerTransientNotification(
                "\U0001F319",
                L10n["Settings.DndTitle"] ?? "Do Not Disturb",
                IsDoNotDisturbEnabled ? (L10n["Notification.DndOn"] ?? "DND active") : (L10n["Notification.DndOff"] ?? "DND off"),
                durationMs: 2500,
                bypassDnd: true
            );
        }

        public event EventHandler? NotificationStackedPulseRequested;
        public event EventHandler? NotificationAdvancedRequested;
        private readonly IUpdateService _updateService;
        public IUpdateService UpdateService => _updateService;
        private bool _isUpdateIgnoredForSession;

        [ObservableProperty]
        private bool _isUpdateDownloading;

        [ObservableProperty]
        private double _updateDownloadProgress;

        [ObservableProperty]
        private string _updateDownloadStatusText = string.Empty;



        public WidgetHost WidgetHost { get; }

        public MediaViewModel Media { get; }

        public VolumeViewModel Volume { get; }

        public HudViewModel Hud { get; }

        public BatteryViewModel Battery { get; }

        public ClockViewModel Clock { get; }

        public NotificationViewModel Notification { get; }
        public NotificationViewModel SecondNotification { get; }

        public SystemHealthViewModel SystemHealth { get; }

        public WeatherViewModel Weather { get; }

        public TimerStopwatchViewModel TimerStopwatch { get; }

        public TodoViewModel Todo { get; }

        public NoteViewModel Note { get; }

        public ClipboardViewModel Clipboard { get; }

        public WaterTrackerViewModel Water { get; }

        public PrayerTimesViewModel Prayer { get; }

        public ShelfViewModel Shelf { get; }

        public PhoneShareService PhoneShare { get; }

        public IScreenTimeService ScreenTimeService { get; }

        public ScreenTimeViewModel ScreenTime { get; }

        public ITranslationService TranslationService { get; }

        public TranslateViewModel Translate { get; }

        public ShortcutViewModel Shortcuts { get; }

        public DownloadViewModel Download { get; }

        public HomeCalendarViewModel HomeCalendar { get; } = new();

        public WifiService Wifi { get; } = new();

        public BluetoothManagerService BluetoothMgr { get; } = new();



        public IBrightnessService BrightnessService => _brightnessService;



        #region Slide Carousel & Quick Control Properties



        [ObservableProperty]

        [NotifyPropertyChangedFor(nameof(IsSlide0Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide1Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide2Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide3Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide4Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide5Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide6Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide7Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide8Active))]

        [NotifyPropertyChangedFor(nameof(IsSlide9Active))]

        [NotifyPropertyChangedFor(nameof(IsHomeActive))]

        [NotifyPropertyChangedFor(nameof(IsShelfActive))]

        [NotifyPropertyChangedFor(nameof(IsControlCenterActive))]

        [NotifyPropertyChangedFor(nameof(IsMediaActive))]

        [NotifyPropertyChangedFor(nameof(IsWeatherActive))]

        [NotifyPropertyChangedFor(nameof(IsPrayerActive))]

        [NotifyPropertyChangedFor(nameof(IsWaterActive))]

        [NotifyPropertyChangedFor(nameof(IsTodoActive))]

        [NotifyPropertyChangedFor(nameof(IsNoteActive))]

        [NotifyPropertyChangedFor(nameof(IsClipboardActive))]

        [NotifyPropertyChangedFor(nameof(IsTimerActive))]

        [NotifyPropertyChangedFor(nameof(IsTranslateActive))]

        [NotifyPropertyChangedFor(nameof(CurrentSlideTitle))]
        [NotifyPropertyChangedFor(nameof(CurrentActiveModuleId))]

        private int _currentSlideIndex = 0;



        private readonly System.Collections.Generic.List<string> _activeModuleIds = new();
        public System.Collections.Generic.IReadOnlyList<string> ActiveModuleIds => _activeModuleIds;

        public string CurrentActiveModuleId => (CurrentSlideIndex >= 0 && CurrentSlideIndex < _activeModuleIds.Count) ? _activeModuleIds[CurrentSlideIndex] : "home";

        public int GetSlideIndex(string id)
        {
            int idx = _activeModuleIds.IndexOf(id.ToLowerInvariant());
            return idx >= 0 ? idx : -1;
        }

        public bool IsSlide0Active => CurrentSlideIndex == 0;

        public bool IsSlide1Active => CurrentSlideIndex == 1;

        public bool IsSlide2Active => CurrentSlideIndex == 2;

        public bool IsSlide3Active => CurrentSlideIndex == 3;

        public bool IsSlide4Active => CurrentSlideIndex == 4;

        public bool IsSlide5Active => CurrentSlideIndex == 5;

        public bool IsSlide6Active => CurrentSlideIndex == 6;

        public bool IsSlide7Active => CurrentSlideIndex == 7;

        public bool IsSlide8Active => CurrentSlideIndex == 8;

        public bool IsSlide9Active => CurrentSlideIndex == 9;



        public bool IsHomeActive => CurrentActiveModuleId == "home";

        public bool IsControlCenterActive => CurrentActiveModuleId == "control";

        public bool IsMediaActive => CurrentActiveModuleId == "media";

        public bool IsWeatherActive => CurrentActiveModuleId == "weather";

        public bool IsPrayerActive => CurrentActiveModuleId == "prayer";

        public bool IsWaterActive => CurrentActiveModuleId == "water";

        public bool IsTodoActive => CurrentActiveModuleId == "note";

        public bool IsNoteActive => CurrentActiveModuleId == "note";

        public bool IsClipboardActive => CurrentActiveModuleId == "clipboard";

        public bool IsTimerActive => CurrentActiveModuleId == "timer";

        public bool IsShelfActive => CurrentActiveModuleId == "shelf";

        public bool IsScreenTimeActive => CurrentActiveModuleId == "screentime";

        public int ScreenTimeSlideIndex => GetSlideIndex("screentime");

        public bool IsTranslateActive => CurrentActiveModuleId == "translate";

        public int TranslateSlideIndex => GetSlideIndex("translate");



        public int HomeSlideIndex => GetSlideIndex("home");

        public int ControlCenterSlideIndex => GetSlideIndex("control");

        public int MediaSlideIndex => GetSlideIndex("media");

        public int WeatherSlideIndex => GetSlideIndex("weather");

        public int PrayerSlideIndex => GetSlideIndex("prayer");

        public int WaterSlideIndex => GetSlideIndex("water");

        public int NoteSlideIndex => GetSlideIndex("note");

        public int TodoSlideIndex => NoteSlideIndex;

        public int ClipboardSlideIndex => GetSlideIndex("clipboard");

        public int TimerSlideIndex => GetSlideIndex("timer");

        public int ShelfSlideIndex => GetSlideIndex("shelf");

        public int TotalActiveSlides => _activeModuleIds.Count > 0 ? _activeModuleIds.Count : 1;

        public bool IsPrayerEnabled => _activeModuleIds.Contains("prayer");



        public string CurrentSlideTitle => CurrentActiveModuleId switch
        {
            "home" => L10n["Header.Home"],
            "control" => L10n["Header.PusatKontrol"],
            "media" => L10n["Header.SedangMemutar"],
            "weather" => L10n["Header.Cuaca"],
            "prayer" => L10n["Header.JadwalSholat"],
            "water" => L10n["Header.PengingatMinum"],
            "note" => L10n["Header.Catatan"],
            "clipboard" => L10n["Header.Clipboard"],
            "timer" => L10n["Header.TimerStopwatch"],
            "shelf" => L10n["Header.Shelf"],
            "screentime" => L10n["Header.ScreenTime"],
            "translate" => L10n["Header.Translate"],
            _ => "KURI"
        };



        public void NavigateToShelfSlide()

        {

            Shelf.RefreshMissingStates();

            SelectSlide(ShelfSlideIndex);

        }



        #region Home Menu & Notification Banner



        [ObservableProperty]

        private bool _isHomeNotificationActive = false;



        partial void OnIsHomeNotificationActiveChanged(bool value)

        {

            if (CurrentState == NotchState.Expanded && CurrentSlideIndex == HomeSlideIndex)

            {

                double oldHeight = TargetHeight;

                UpdateGeometryForState(CurrentState);

                if (Math.Abs(oldHeight - TargetHeight) > 0.5)

                {

                    StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                }

            }

        }



        [ObservableProperty]

        private string _homeNotificationType = "prayer"; // "prayer", "timer", "water"



        [ObservableProperty]

        private string _homeNotificationTitle = "Waktunya salat Dzuhur";



        [ObservableProperty]

        private string _homeNotificationSubtitle = "12:04 \u00b7 adzan sedang berbunyi";



        [ObservableProperty]

        private string _homeNotificationActionText = "Matikan";



        [ObservableProperty]

        private bool _isWifiToggledOn = true;



        [ObservableProperty]

        private bool _isBluetoothToggledOn = true;



        [ObservableProperty]

        private bool _isKeepAwakeOn;



        [ObservableProperty]

        private bool _isAirplaneModeOn;



        [ObservableProperty]

        private bool _isDarkModeOn = true;



        [ObservableProperty]

        private bool _isMicrophoneMuted;



        [ObservableProperty]

        private bool _isEyeBreaksOn;

        [ObservableProperty]
        private bool _isWifiExpanded;

        [ObservableProperty]
        private bool _isBluetoothExpanded;

        [ObservableProperty]
        private bool _isAudioOutputExpanded;

        partial void OnIsWifiExpandedChanged(bool value)
        {
            if (value)
            {
                IsBluetoothExpanded = false;
                IsAudioOutputExpanded = false;
                _ = Wifi.RefreshNetworksAsync();
            }
            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
        }

        partial void OnIsBluetoothExpandedChanged(bool value)
        {
            if (value)
            {
                IsWifiExpanded = false;
                IsAudioOutputExpanded = false;
                _ = BluetoothMgr.RefreshDevicesAsync(_volumeService.BluetoothDeviceName);
            }
            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
        }

        partial void OnIsAudioOutputExpandedChanged(bool value)
        {
            if (value)
            {
                IsWifiExpanded = false;
                IsBluetoothExpanded = false;
                _volumeService.RefreshAvailableDevices();
            }
            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
        }



        public string WifiStatusLabel

        {

            get

            {

                if (!IsWifiToggledOn) return L10n["Control.Off"];

                if (!string.IsNullOrEmpty(SystemHealth?.NetworkName) && SystemHealth.NetworkName != "Disconnected")

                    return SystemHealth.NetworkName;

                return "Wi-Fi";

            }

        }



        public string BluetoothStatusLabel

        {

            get

            {

                if (!IsBluetoothToggledOn) return L10n["Control.BluetoothOff"];

                if (Volume != null && Volume.IsBluetoothAudio && !string.IsNullOrEmpty(Volume.BluetoothDeviceName))

                    return Volume.BluetoothDeviceName;

                return L10n["Control.NotConnected"];

            }

        }



        partial void OnIsWifiToggledOnChanged(bool value)

        {

            OnPropertyChanged(nameof(WifiStatusLabel));

        }



        partial void OnIsBluetoothToggledOnChanged(bool value)

        {

            OnPropertyChanged(nameof(BluetoothStatusLabel));

        }



        [RelayCommand]

        public void DismissHomeNotification()

        {

            IsHomeNotificationActive = false;

            if (HomeNotificationType == "prayer")

            {

                _soundNotificationService.StopPrayerCall();

            }

            else if (HomeNotificationType == "timer")

            {

                TimerStopwatch.ResetTimer();

            }

            else if (HomeNotificationType == "water")

            {

                DismissWaterAlarmNotification();

            }

            else if (HomeNotificationType == "alarm")

            {

                // Alarm dismissed

            }

        }



        [RelayCommand]

        public void SnoozeHomeNotification()

        {

            IsHomeNotificationActive = false;

            if (HomeNotificationType == "prayer")

            {

                _soundNotificationService.StopPrayerCall();

                var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };

                timer.Tick += (s, e) =>

                {

                    timer.Stop();

                    if (_settingsService.CurrentSettings.IsPrayerReminderEnabled)

                    {

                        IsHomeNotificationActive = true;

                        HomeNotificationType = "prayer";

                        HomeNotificationTitle = $"Waktunya salat {Prayer.NextPrayerName}";

                        HomeNotificationSubtitle = $"{DateTime.Now:HH:mm} \u00b7 pengingat tunda (5 mnt)";

                        HomeNotificationActionText = "Matikan";

                        if (_settingsService.CurrentSettings.PrayerSoundEnabled)

                        {

                            try { _soundNotificationService.PlayPrayerCall(); } catch { }

                        }

                    }

                };

                timer.Start();

            }

            else if (HomeNotificationType == "timer")

            {

                TimerStopwatch.SetPresetTimer(5);
                TimerStopwatch.StartPauseTimer();

            }

            else if (HomeNotificationType == "water")

            {

                SnoozeWaterAlarm();

            }

            else if (HomeNotificationType == "alarm")

            {

                var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };

                timer.Tick += (s, e) =>

                {

                    timer.Stop();

                    IsHomeNotificationActive = true;

                    HomeNotificationType = "alarm";

                    HomeNotificationTitle = "Alarm Pengingat (Tunda)";

                    HomeNotificationSubtitle = $"{DateTime.Now:HH:mm} \u00B7 alarm berdering";

                    HomeNotificationActionText = "Matikan";

                    try { _soundNotificationService.PlayTimerAlarm(); } catch { }

                };

                timer.Start();

            }

        }



        [RelayCommand]

        public async Task QuickToggleWifi()

        {

            try

            {

                var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();

                bool radioFound = false;

                foreach (var radio in radios)

                {

                    if (radio.Kind == Windows.Devices.Radios.RadioKind.WiFi)

                    {

                        var target = radio.State == Windows.Devices.Radios.RadioState.On

                            ? Windows.Devices.Radios.RadioState.Off

                            : Windows.Devices.Radios.RadioState.On;

                        await radio.SetStateAsync(target);

                        IsWifiToggledOn = (target == Windows.Devices.Radios.RadioState.On);

                        radioFound = true;

                        break;

                    }

                }



                if (!radioFound)

                {

                    bool nextState = !IsWifiToggledOn;

                    string action = nextState ? "enable" : "disable";

                    var psi = new System.Diagnostics.ProcessStartInfo("netsh", $"interface set interface name=\"Wi-Fi\" admin={action}")

                    {

                        CreateNoWindow = true,

                        UseShellExecute = false

                    };

                    var proc = System.Diagnostics.Process.Start(psi);

                    if (proc != null) await proc.WaitForExitAsync();

                    IsWifiToggledOn = nextState;

                }

            }

            catch (Exception ex)

            {

                Serilog.Log.Warning(ex, "Failed to toggle Wi-Fi radio");

                IsWifiToggledOn = !IsWifiToggledOn;

            }

        }



        [RelayCommand]

        public async Task QuickToggleBluetooth()

        {

            try

            {

                bool newState = await _volumeService.ToggleBluetoothRadioAsync();

                IsBluetoothToggledOn = newState;

            }

            catch (Exception ex)

            {

                Serilog.Log.Warning(ex, "Failed to toggle Bluetooth radio");

                IsBluetoothToggledOn = !IsBluetoothToggledOn;

            }

        }



        [RelayCommand]

        public async Task QuickToggleMute()

        {

            await Volume.ToggleMuteAsync();

        }



        [RelayCommand]

        public void QuickScreenshot()

        {

            QuickActionHelper.LaunchSnippingTool();

        }



        [RelayCommand]

        public void ToggleKeepAwake()

        {

            IsKeepAwakeOn = !IsKeepAwakeOn;

            QuickActionHelper.SetKeepAwake(IsKeepAwakeOn);

            TriggerTransientNotification(IsKeepAwakeOn ? "\u2615" : "\U0001F4A4", "Keep Awake", IsKeepAwakeOn ? "Layar dan sistem dicegah tidur" : "Mode tidur sistem kembali normal");

        }



        [RelayCommand]

        public void ToggleAirplaneMode()

        {

            IsAirplaneModeOn = !IsAirplaneModeOn;

        }



        [RelayCommand]

        public void ToggleDarkMode()

        {

            IsDarkModeOn = QuickActionHelper.ToggleDarkMode();

            TriggerTransientNotification("\U0001F313", L10n["Control.DarkMode"], IsDarkModeOn ? L10n["Notification.ThemeDarkActive"] : L10n["Notification.ThemeLightActive"]);

        }



        [RelayCommand]

        public void ToggleMicrophoneMute()

        {

            IsMicrophoneMuted = QuickActionHelper.ToggleMicrophoneMute();

            TriggerTransientNotification(IsMicrophoneMuted ? "\U0001F3A4\u274C" : "\U0001F3A4", L10n["Control.Microphone"], IsMicrophoneMuted ? L10n["Notification.MicrophoneMuted"] : L10n["Notification.MicrophoneActive"]);

        }



        [RelayCommand]

        public void ToggleEyeBreaks()

        {

            IsEyeBreaksOn = !IsEyeBreaksOn;

            TriggerTransientNotification(IsEyeBreaksOn ? "\U0001F441\uFE0F" : "\U0001F440", "Eye Breaks", IsEyeBreaksOn ? "Pengingat istirahat mata 20-20-20 aktif" : "Pengingat istirahat mata dinonaktifkan");

        }



        [RelayCommand]

        public void OpenWifiSettings()

        {

            QuickActionHelper.OpenAvailableNetworks();

        }



        [RelayCommand]

        public void OpenBluetoothSettings()

        {

            QuickActionHelper.OpenBluetoothSettings();

        }

        [RelayCommand]
        public void ToggleWifiExpand()
        {
            IsWifiExpanded = !IsWifiExpanded;
        }

        [RelayCommand]
        public void ToggleBluetoothExpand()
        {
            IsBluetoothExpanded = !IsBluetoothExpanded;
        }

        [RelayCommand]
        public void ToggleAudioOutputExpand()
        {
            IsAudioOutputExpanded = !IsAudioOutputExpanded;
        }

        [RelayCommand]
        public async Task ConnectWifiAsync(WifiNetworkItem? item)
        {
            if (item == null) return;
            await Wifi.ConnectAsync(item);
        }

        [RelayCommand]
        public async Task DisconnectWifiAsync()
        {
            await Wifi.DisconnectAsync();
        }

        [RelayCommand]
        public async Task RefreshWifiAsync()
        {
            await Wifi.RefreshNetworksAsync();
        }

        [RelayCommand]
        public async Task RefreshBluetoothAsync()
        {
            await BluetoothMgr.RefreshDevicesAsync(_volumeService.BluetoothDeviceName);
        }

        [RelayCommand]
        public async Task SelectBluetoothDeviceAsync(BluetoothDeviceItem? item)
        {
            if (item == null) return;
            if (item.DeviceType == "audio")
            {
                foreach (var dev in Volume.AvailableDevices)
                {
                    if (dev.Name.Contains(item.Name, StringComparison.OrdinalIgnoreCase) ||
                        item.Name.Contains(dev.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        await Volume.SelectAudioDeviceAsync(dev);
                        break;
                    }
                }
            }
            else
            {
                QuickActionHelper.OpenBluetoothSettings();
            }
        }

        [RelayCommand]
        public async Task SelectAudioOutputDeviceAsync(AudioDeviceInfo? device)
        {
            if (device == null) return;
            await Volume.SelectAudioDeviceAsync(device);
            IsAudioOutputExpanded = false;
        }



        #endregion



        public event EventHandler<int>? SlideChanged;



        partial void OnCurrentSlideIndexChanged(int value)

        {

            SlideChanged?.Invoke(this, value);

            UpdateSlideTelemetryState();

            if (value == ScreenTimeSlideIndex)

            {

                ScreenTime.Refresh();

            }

            if (value != MediaSlideIndex && Media != null)

            {

                Media.IsLyricsVersionPickerOpen = false;

            }

            if (value != ControlCenterSlideIndex)
            {
                IsWifiExpanded = false;
                IsBluetoothExpanded = false;
                IsAudioOutputExpanded = false;
            }

            if (CurrentState == NotchState.Expanded)

            {

                UpdateGeometryForState(CurrentState);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            }

        }



        private int _cachedVolumePercent = -1;

        public int MasterVolumePercent
        {
            get => _cachedVolumePercent >= 0 ? _cachedVolumePercent : _volumeService.VolumePercent;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (_cachedVolumePercent != clamped)
                {
                    _cachedVolumePercent = clamped;
                    _ = _volumeService.SetVolumeAsync(clamped / 100f);
                    OnPropertyChanged();
                }
            }
        }

        public bool IsMasterVolumeMuted => _volumeService.IsMuted;

        private int _cachedBrightnessPercent = -1;

        public int ScreenBrightnessPercent
        {
            get => _cachedBrightnessPercent >= 0 ? _cachedBrightnessPercent : _brightnessService.CurrentBrightness;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (_cachedBrightnessPercent != clamped)
                {
                    _cachedBrightnessPercent = clamped;
                    _brightnessService.SetBrightness(clamped);
                    OnPropertyChanged();
                }
            }
        }



        public bool IsBrightnessSupported => _brightnessService.IsSupported;

        public bool IsSliderDragging { get; set; }



        public event EventHandler? OpenSettingsRequested;



        [RelayCommand]

        public void ShowPhoneShare()

        {

            if (!IsPhoneShareEnabled) return;



            if (PhoneShare.IsPanelOpen)

            {

                PhoneShare.IsPanelOpen = false;

                UpdateGeometryForState(CurrentState);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                return;

            }



            OpenPhoneSharePanel();

            UpdateGeometryForState(CurrentState);

            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

        }



        private void OpenPhoneSharePanel()

        {

            if (!PhoneShare.IsRunning)

            {

                PhoneShare.Start();

                if (!PhoneShare.IsRunning)

                {

                    TriggerTransientNotification("\U0001F4F1", L10n["Phone.WindowTitle"], L10n["Phone.Error"]);

                    return;

                }

            }



            PhoneShare.IsPanelOpen = true;

        }



        [RelayCommand]

        public void NextSlide()

        {

            int total = TotalActiveSlides;

            CurrentSlideIndex = (CurrentSlideIndex + 1) % total;

        }



        [RelayCommand]

        public void PrevSlide()

        {

            int total = TotalActiveSlides;

            CurrentSlideIndex = (CurrentSlideIndex + total - 1) % total;

        }



        [RelayCommand]
        public void SelectSlide(object? param)
        {
            if (param == null) return;
            int total = TotalActiveSlides;
            if (int.TryParse(param.ToString(), out int idx))
            {
                if (idx >= 0 && idx < total)
                {
                    CurrentSlideIndex = idx;
                }
                return;
            }

            string id = param.ToString()?.ToLowerInvariant() ?? string.Empty;
            int targetIdx = GetSlideIndex(id);
            if (targetIdx >= 0 && targetIdx < total)
            {
                CurrentSlideIndex = targetIdx;
            }
        }



        [RelayCommand]

        public void ToggleMasterMute()

        {

            _ = _volumeService.ToggleMuteAsync();

        }



        [RelayCommand]

        public void CaptureScreen()

        {

            QuickActionHelper.LaunchSnippingTool();

        }



        [RelayCommand]

        public void LockComputer()

        {

            QuickActionHelper.LockComputer();

        }



        [RelayCommand]

        public void OpenSettings()

        {

            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        }



        [RelayCommand]

        public void LaunchTaskManager()

        {

            QuickActionHelper.LaunchTaskManager();

        }



        #endregion



        public bool IsCameraInUse => _privacyService.IsCameraInUse;

        public bool IsMicrophoneInUse => _privacyService.IsMicrophoneInUse;

        public bool IsPrivacyActive => _settingsService.CurrentSettings.IsPrivacyIndicatorEnabled && (IsCameraInUse || IsMicrophoneInUse);



        public ISettingsService SettingsService => _settingsService;

        public IDisplayService DisplayService => _displayService;

        public IPrivacyService PrivacyService => _privacyService;



        public bool IsFullscreenActive { get; private set; }

        public bool IsManuallyHidden { get; private set; }



        /// <summary>

        /// True saat notch dibuka sementara dari slim bar (dipicu hover 3 detik).

        /// Selama aktif, notch boleh tampil walau sedang fullscreen.

        /// </summary>

        public bool IsSlimBarPeekActive { get; private set; }



        private bool IsManualHideNotificationPeek => IsManualSlimHidden
            && !IsFullscreenActive
            && (IsNotificationDropdownActive || (Notification?.IsWaterAlarm == true));

        /// <summary>Notch normal hanya tampil jika tidak fullscreen, tidak manual slim-hidden, dan tidak manual-hidden.</summary>

        public bool IsNotchVisible => (!(IsFullscreenActive || IsManualSlimHidden) || IsSlimBarPeekActive || IsManualHideNotificationPeek) && !IsManuallyHidden;



        /// <summary>Garis tipis tampil saat fullscreen/manual slim-hide aktif, mode slim aktif, dan tidak manual-hidden.</summary>

        public bool IsSlimBarVisible => (IsFullscreenActive || IsManualSlimHidden)

            && (IsManualSlimHidden || _settingsService.CurrentSettings.IsFullscreenSlimBarEnabled)

            && !IsManuallyHidden

            && !IsSlimBarPeekActive

            && !IsManualHideNotificationPeek;



        /// <summary>Sembunyi total saat fullscreen jika mode slim dimatikan.</summary>

        public bool IsFullscreenHidden => IsFullscreenActive

            && !IsManualSlimHidden

            && !_settingsService.CurrentSettings.IsFullscreenSlimBarEnabled

            && !IsSlimBarPeekActive;



        public double NotchScale => _settingsService.CurrentSettings.NotchScale > 0 ? _settingsService.CurrentSettings.NotchScale : 1.0;

        public double FontScale => _settingsService.CurrentSettings.FontScale > 0 ? _settingsService.CurrentSettings.FontScale : 1.0;



        public event EventHandler? RequestCloseEvent;

        public event EventHandler? StateAnimationRequested;
        public event EventHandler<double>? CollapsedWidthAdjustmentRequested;

        public event EventHandler? VisibilityChanged;

        public event EventHandler? PositionUpdateRequested;



        public NotchViewModel(

            IMediaService? mediaService = null, 

            IVolumeService? volumeService = null, 

            IBatteryService? batteryService = null,

            ISettingsService? settingsService = null,

            IFullscreenDetector? fullscreenDetector = null,

            IDisplayService? displayService = null,

            IPrivacyService? privacyService = null,

            IBrightnessService? brightnessService = null,

            ISystemMonitorService? systemMonitorService = null,

            IKeyboardLockService? keyboardLockService = null)

        {

            _mediaService = mediaService ?? new MediaService();

            _volumeService = volumeService ?? new VolumeService();

            _batteryService = batteryService ?? new BatteryService();

            _settingsService = settingsService ?? new SettingsService();

            _fullscreenDetector = fullscreenDetector ?? new FullscreenDetector();

            _displayService = displayService ?? new DisplayService();

            _privacyService = privacyService ?? new PrivacyService();

            _brightnessService = brightnessService ?? new BrightnessService();

            _systemMonitorService = systemMonitorService ?? new SystemMonitorService();

            _keyboardLockService = keyboardLockService ?? new KeyboardLockService();

            _weatherService = new WeatherService();

            _prayerService = new PrayerTimesService();

            _todoService = new TodoService();

            _noteService = new NoteService();

            _clipboardService = new ClipboardService();

            _waterService = new WaterTrackerService();

            _soundNotificationService = new SoundNotificationService();

            _downloadService = new DownloadMonitorService();

            _windowsNotificationService = new WindowsNotificationService();
            _windowsNotificationService.NotificationReceived += OnWindowsNotificationReceived;
            if (_settingsService.CurrentSettings.IsWindowsNotificationSyncEnabled)
            {
                _windowsNotificationService.Start();
            }

            _updateService = new UpdateService();
            _updateService.UpdateAvailable += OnUpdateServiceUpdateAvailable;
            _updateService.StartAutoCheck();



            WidgetHost = new WidgetHost();

            Media = new MediaViewModel(_mediaService, _settingsService)
            {
                ShouldRenderHighFrequency = () =>
                    IsNotchVisible &&
                    ((CurrentState == NotchState.Expanded && IsMediaActive) ||
                     (CurrentState == NotchState.Collapsed && WidgetHost.CurrentWidgetType == WidgetType.Media))
            };

            Volume = new VolumeViewModel(_volumeService);

            Hud = new HudViewModel();

            Battery = new BatteryViewModel(_batteryService);

            Clock = new ClockViewModel();

            Notification = new NotificationViewModel();
            SecondNotification = new NotificationViewModel();

            SystemHealth = new SystemHealthViewModel(_systemMonitorService);

            Weather = new WeatherViewModel(_weatherService, _settingsService);

            TimerStopwatch = new TimerStopwatchViewModel(_soundNotificationService);

            _timerAlternationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _timerAlternationTimer.Tick += OnTimerAlternationTick;

            Todo = new TodoViewModel(_todoService);

            Note = new NoteViewModel(_noteService, _soundNotificationService);

            Clipboard = new ClipboardViewModel(_clipboardService);

            Note.ToastRequested += (s, msg) => TriggerTransientNotification("\U0001F4DD", L10n["Tab.Note"], msg);

            Clipboard.ToastRequested += (s, msg) => TriggerTransientNotification("\U0001F4CB", L10n["Tab.Clipboard"], msg);



            _clipboardService.ItemAdded += (s, item) =>

            {

                Application.Current?.Dispatcher.InvokeAsync(() =>

                {

                    if (item.IsImage)

                    {

                        TriggerTransientNotification("\U0001F4F8", L10n["Notification.ScreenshotCaptured"], $"{item.ImageWidth} \u00d7 {item.ImageHeight} px");

                    }

                    else if (item.IsText && !string.IsNullOrWhiteSpace(item.TextContent))

                    {

                        string preview = item.PreviewText.Trim();

                        if (preview.Length > 45) preview = preview.Substring(0, 42) + "...";

                        TriggerTransientNotification("\U0001F4CB", L10n["Notification.TextCopied"], preview);

                    }

                });

            };

            Water = new WaterTrackerViewModel(_waterService);

            Prayer = new PrayerTimesViewModel(_prayerService, _settingsService);

            _shelfService = new ShelfService();

            Shelf = new ShelfViewModel(_shelfService);

            PhoneShare = new PhoneShareService(_shelfService, _settingsService);

            ScreenTimeService = new ScreenTimeService();
            ScreenTime = new ScreenTimeViewModel(ScreenTimeService);
            ScreenTimeService.IsEnabled = _settingsService.CurrentSettings.IsScreenTimeEnabled;
            ScreenTimeService.IdleThresholdSeconds = _settingsService.CurrentSettings.ScreenTimeIdleSeconds;
            TranslationService = new TranslationService();
            Translate = new TranslateViewModel(TranslationService, _settingsService);

            PhoneShare.ToastRequested += (s, toast) => TriggerTransientNotification(toast.Icon, toast.Title, toast.Message);

            PhoneShare.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(PhoneShareService.IsPanelOpen) && IsShelfActive)
                {
                    UpdateGeometryForState(CurrentState);
                    StateAnimationRequested?.Invoke(this, EventArgs.Empty);
                }
            };

            Shortcuts = new ShortcutViewModel(new ShortcutService());

            Download = new DownloadViewModel(_downloadService);

            Download.CompletionNotice += (s, notice) =>

            {

                if (notice.Count > 1)

                {

                    TriggerTransientNotification("\U0001F4E5", L10n["Download.CompletedTitle"],

                        L10n.Get("Download.CompletedMulti", notice.Count));

                }

                else

                {

                    TriggerTransientNotification("\U0001F4E5", L10n["Download.CompletedTitle"], notice.FirstFileName);

                }

            };



            // The Control Center card grows to fit the download strip; resize the

            // panel live while the user is looking at it.

            Download.PropertyChanged += (s, e) =>

            {

                if (e.PropertyName == nameof(DownloadViewModel.HasActiveDownloads))
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        UpdateTimerAlternationState();
                    });
                }

                if (e.PropertyName != nameof(DownloadViewModel.HasActiveDownloads)) return;

                if (CurrentState != NotchState.Expanded || CurrentSlideIndex != 0) return;



                double oldHeight = TargetHeight;

                UpdateGeometryForState(CurrentState);

                if (Math.Abs(oldHeight - TargetHeight) > 0.5)

                {

                    StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                }

            };



            WidgetHost.WidgetEnabledPredicate = IsWidgetEnabled;

            try
            {
                _isDarkModeOn = QuickActionHelper.GetIsDarkMode();
                _isMicrophoneMuted = QuickActionHelper.GetMicrophoneMute();
            }
            catch { }



            WidgetHost.PropertyChanged += (s, e) =>

            {

                if (e.PropertyName == nameof(WidgetHost.IsTransientActive) &&

                    !WidgetHost.IsTransientActive &&

                    Notification.IsWaterAlarm)

                {

                    // HUD volume/baterai sempat menimpa alarm air; tampilkan kembali sampai user memilih aksi.

                    WidgetHost.TriggerPersistent(WidgetType.Notification);

                }

            };



            WidgetHost.RegisterWidget(Clock);

            WidgetHost.RegisterWidget(Media);

            WidgetHost.RegisterWidget(Volume);

            WidgetHost.RegisterWidget(Hud);

            WidgetHost.RegisterWidget(Battery);

            WidgetHost.RegisterWidget(Notification);

            WidgetHost.RegisterWidget(TimerStopwatch);

            TimerStopwatch.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(TimerStopwatchViewModel.IsAnyTimerRunning) ||
                    e.PropertyName == nameof(TimerStopwatchViewModel.IsTimerRunning) ||
                    e.PropertyName == nameof(TimerStopwatchViewModel.IsStopwatchRunning) ||
                    e.PropertyName == nameof(TimerStopwatchViewModel.ShowTimerInCollapsed) ||
                    e.PropertyName == nameof(TimerStopwatchViewModel.ShowStopwatchInCollapsed))
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        OnPropertyChanged(nameof(IsCollapsedTimerPhaseActive));
                        OnPropertyChanged(nameof(IsCollapsedStopwatchDisplay));
                        OnPropertyChanged(nameof(ShowTimerIconInCollapsed));
                        OnPropertyChanged(nameof(ShowStopwatchIconInCollapsed));
                        UpdateTimerAlternationState();
                    });
                }
            };



            Todo.TasksChanged += (s, e) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    if (CurrentState == NotchState.Expanded && IsTodoActive)

                    {

                        UpdateGeometryForState(CurrentState);

                        StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                    }

                });

            };



            Media.PropertyChanged += (s, e) =>

            {

                if (e.PropertyName == nameof(MediaViewModel.IsActive))

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        WidgetHost.EvaluateHighestPriorityWidget();

                    });

                }

                else if (e.PropertyName == nameof(MediaViewModel.IsCollapsedLyricsActive))

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        if (CurrentState == NotchState.Collapsed)

                        {

                            UpdateGeometryForState(CurrentState);

                            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                        }

                    });

                }

                else if (e.PropertyName == nameof(MediaViewModel.IsLyricsExpanded))
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        if (CurrentState == NotchState.Expanded && CurrentSlideIndex == MediaSlideIndex)
                        {
                            UpdateGeometryForState(CurrentState);
                            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
                        }
                    });
                }
                else if (e.PropertyName == nameof(MediaViewModel.IsLyricsVersionPickerOpen))

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        if (CurrentState == NotchState.Expanded && CurrentSlideIndex == MediaSlideIndex)

                        {

                            UpdateGeometryForState(CurrentState);

                            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                        }

                    });

                }

            };



            _volumeService.VolumeChanged += (s, e) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    if (!IsSliderDragging)

                    {

                        _cachedVolumePercent = -1;

                        OnPropertyChanged(nameof(MasterVolumePercent));

                    }

                    OnPropertyChanged(nameof(IsMasterVolumeMuted));

                    if (!IsSliderDragging && !e.IsInitial && CurrentState == NotchState.Collapsed)
                    {
                        TriggerHud(HudType.Volume, e.VolumePercent, e.IsMuted);
                    }

                });

            };



            _volumeService.BluetoothAudioConnected += (s, deviceName) =>

            {

                string batteryInfo = !string.IsNullOrEmpty(_volumeService.BluetoothBatteryText) ? $" ({_volumeService.BluetoothBatteryText})" : "";

                TriggerTransientNotification("\U0001F3A7", L10n["Notification.BluetoothConnected"], $"{deviceName}{batteryInfo}");

            };



            _volumeService.BluetoothAudioDisconnected += (s, deviceName) =>

            {

                TriggerTransientNotification("\U0001F3A7", L10n["Notification.BluetoothDisconnected"], $"{deviceName}");

            };



            _volumeService.BluetoothRadioStateChanged += (s, isOn) =>

            {

                string title = L10n[isOn ? "Notification.BluetoothOn" : "Notification.BluetoothOff"];

                string message = L10n[isOn ? "Notification.BluetoothOnMessage" : "Notification.BluetoothOffMessage"];

                TriggerTransientNotification("\U0001F3A7", title, message);

            };



            _brightnessService.BrightnessChanged += (s, b) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    if (!IsSliderDragging)

                    {

                        _cachedBrightnessPercent = -1;

                        OnPropertyChanged(nameof(ScreenBrightnessPercent));

                        if (_isBrightnessInitialized && CurrentState == NotchState.Collapsed)
                        {
                            TriggerHud(HudType.Brightness, b);
                        }

                    }

                });

            };



            // Deferred startup (Tier 2): run non-critical WMI, privacy, folder discovery & HTTP after UI appears
            _ = Task.Delay(700).ContinueWith(_ =>
            {
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    _initialStartupComplete = true;
                    var cur = _settingsService.CurrentSettings;
                    if (cur.IsDownloadMonitorEnabled) _downloadService.Start();
                    if (cur.IsWeatherEnabled)
                    {
                        _ = _weatherService.RefreshAsync(cur.WeatherCity, cur.WeatherLatitude, cur.WeatherLongitude, cur.IsFahrenheit);
                        _weatherService.StartPeriodicUpdates();
                    }
                    _privacyService.Start();
                    InitializeBrightnessAsync();
                });
            });

            _keyboardLockService.CapsLockChanged += (s, isOn) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (CurrentState == NotchState.Collapsed)
                    {
                        TriggerHud(HudType.CapsLock, 0, isOn);
                    }
                });
            };

            _keyboardLockService.NumLockChanged += (s, isOn) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (CurrentState == NotchState.Collapsed)
                    {
                        TriggerHud(HudType.NumLock, 0, isOn);
                    }
                });
            };

            _keyboardLockService.Start();



            _privacyService.PrivacyStateChanged += (s, e) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    OnPropertyChanged(nameof(IsCameraInUse));

                    OnPropertyChanged(nameof(IsMicrophoneInUse));

                    OnPropertyChanged(nameof(IsPrivacyActive));

                });

            };

            // PrivacyService.Start() dipanggil pada Tier 2 deferred startup (~700ms setelah UI tampil)



            // Configure settings

            _lastPrayerEnabled = _settingsService.CurrentSettings.IsPrayerReminderEnabled;

            ApplyCurrentSettings(_settingsService.CurrentSettings);

            _settingsService.SettingsChanged += (s, settings) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    ApplyCurrentSettings(settings);

                });

            };



            // Fullscreen Auto-Hide Hook

            _fullscreenDetector.FullscreenChanged += (s, isFullscreen) =>

            {

                if (_settingsService.CurrentSettings.IsFullscreenAutoHideEnabled)

                {

                    IsFullscreenActive = isFullscreen;

                    if (isFullscreen)

                    {

                        Collapse();

                    }

                    else

                    {

                        // Keluar fullscreen: batalkan peek dan kembali ke notch normal

                        // (kecuali jika sedang dalam mode manual slim-hide).

                        if (!IsManualSlimHidden)

                        {

                            IsSlimBarPeekActive = false;

                            CancelPendingSlimBarPeekClose();

                        }

                    }

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        VisibilityChanged?.Invoke(this, EventArgs.Empty);

                    });

                }

            };

            if (_settingsService.CurrentSettings.IsFullscreenAutoHideEnabled)

            {

                _fullscreenDetector.Start();

            }

            // Display changes
            _displayService.DisplayConfigurationChanged += (s, e) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    var monitors = _displayService.GetMonitors();
                    var configured = _settingsService.CurrentSettings.TargetMonitorDeviceName;
                    if (!string.IsNullOrEmpty(configured) && !monitors.Any(m => string.Equals(m.DeviceName, configured, StringComparison.OrdinalIgnoreCase)))
                    {
                        var primaryMon = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
                        if (primaryMon != null)
                        {
                            Log.Information("[Display] Target monitor '{Old}' disconnected during display change. Sanitizing to '{New}'",
                                configured, primaryMon.DeviceName);
                            _settingsService.CurrentSettings.TargetMonitorDeviceName = primaryMon.DeviceName;
                            _ = _settingsService.SaveAsync(_settingsService.CurrentSettings);
                        }
                    }

                    PositionUpdateRequested?.Invoke(this, EventArgs.Empty);
                });
            };



            // Transient trigger: Volume HUD overlay on volume key press

            Volume.VolumeTransientTriggered += (s, e) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    if (CurrentState == NotchState.Collapsed)
                    {
                        TriggerHud(HudType.Volume, Volume.VolumePercent, Volume.IsMuted);
                    }

                });

            };



            // Transient trigger: Battery charger plug-in overlay

            Battery.BatteryTransientTriggered += (s, e) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    WidgetHost.TriggerTransient(WidgetType.Battery, TimeSpan.FromMilliseconds(2500));

                });

            };



            // Switch to/from Media widget when active playback changes

            _mediaService.MediaTrackChanged += (s, track) =>

            {

                PetCompanionService.Instance.IsMusicPlaying = track.IsPlaying;

                Application.Current?.Dispatcher.Invoke(() =>

                {

                    WidgetHost.EvaluateHighestPriorityWidget();

                });

            };

            _mediaService.PlaybackStateChanged += (s, isPlaying) =>

            {

                PetCompanionService.Instance.IsMusicPlaying = isPlaying;

            };



            WidgetHost.ActiveWidgetChanged += (s, type) =>

            {

                Application.Current?.Dispatcher.Invoke(() =>

                {



                    if (!Media.HasMedia)

                    {

                        // Hanya kembalikan ke warna aksen default jika sama sekali tidak ada sesi media di sistem

                        ThemeManager.RestoreDefaultAccent();

                    }

                    else if (_settingsService.CurrentSettings.IsAlbumArtAccentEnabled)

                    {

                        if (Media.Thumbnail is System.Windows.Media.Imaging.BitmapSource bmp)

                        {

                            var albumAccent = AlbumColorExtractor.ExtractDominantAccentColor(bmp);

                            if (albumAccent.HasValue)

                            {

                                ThemeManager.ApplyDynamicAccent(albumAccent.Value);

                            }

                        }

                        else if (ThemeManager.CurrentAlbumAccent.HasValue)

                        {

                            ThemeManager.ApplyDynamicAccent(ThemeManager.CurrentAlbumAccent.Value);

                        }

                    }



                    UpdateGeometryForState(CurrentState);

                    StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                });

            };



            // Update collapsed width when laptop battery is detected

            Battery.PropertyChanged += (s, e) =>

            {

                if (e.PropertyName == nameof(Battery.HasBattery))

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        OnPropertyChanged(nameof(IsCollapsedBatteryVisible));

                        UpdateGeometryForState(CurrentState);

                        StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                    });

                }

            };



            TimerStopwatch.TimerFinished += (s, e) =>

            {

                IsHomeNotificationActive = true;

                HomeNotificationType = "timer";

                HomeNotificationTitle = "Waktu Timer Selesai!";

                HomeNotificationSubtitle = $"{DateTime.Now:HH:mm} \u00b7 alarm timer berdering";

                HomeNotificationActionText = "Matikan";



                TriggerTransientNotification("\u23F1\uFE0F", L10n["Notification.TimerFinishedTitle"], L10n["Notification.TimerFinishedDesc"], bypassDnd: true);

            };



            _waterService.WaterReminderTriggered += (s, msg) =>

            {

                IsHomeNotificationActive = true;

                HomeNotificationType = "water";

                HomeNotificationTitle = "Waktunya Minum Air!";

                HomeNotificationSubtitle = msg;

                HomeNotificationActionText = "Selesai";



                ShowWaterAlarmNotification(msg);

            };



            _waterService.ReminderCleared += (s, e) =>

            {

                if (HomeNotificationType == "water")

                {

                    IsHomeNotificationActive = false;

                }

                DismissWaterAlarmNotification();

            };



            _noteService.ReminderDue += (s, item) =>

            {

                Application.Current?.Dispatcher.InvokeAsync(() =>

                {

                    IsHomeNotificationActive = true;

                    HomeNotificationType = "alarm";

                    HomeNotificationTitle = string.IsNullOrWhiteSpace(item.Text) ? "Alarm Pengingat" : item.Text;

                    HomeNotificationSubtitle = $"{DateTime.Now:HH:mm} \u00B7 alarm pengingat berdering";

                    HomeNotificationActionText = "Matikan";



                    TriggerTransientNotification("\u23F0", "Alarm Pengingat", item.Text, bypassDnd: true);

                    if (item.IsAlarmEnabled)

                    {

                        try { _soundNotificationService.PlayTimerAlarm(); } catch { }

                    }

                });

            };



            _ = Task.Run(async () =>

            {

                try

                {

                    var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();

                    foreach (var radio in radios)

                    {

                        if (radio.Kind == Windows.Devices.Radios.RadioKind.WiFi)

                        {

                            var on = radio.State == Windows.Devices.Radios.RadioState.On;

                            Application.Current?.Dispatcher?.InvokeAsync(() => IsWifiToggledOn = on);

                        }

                        else if (radio.Kind == Windows.Devices.Radios.RadioKind.Bluetooth)

                        {

                            var on = radio.State == Windows.Devices.Radios.RadioState.On;

                            Application.Current?.Dispatcher?.InvokeAsync(() => IsBluetoothToggledOn = on);

                        }

                    }

                }

                catch { }

            });



            _prayerService.PrayerTimeReached += (s, msg) =>

            {

                if (_settingsService.CurrentSettings.IsPrayerReminderEnabled)

                {

                    IsHomeNotificationActive = true;

                    HomeNotificationType = "prayer";

                    HomeNotificationTitle = $"Waktunya salat {msg}";

                    HomeNotificationSubtitle = $"{DateTime.Now:HH:mm} \u00b7 adzan sedang berbunyi";

                    HomeNotificationActionText = "Matikan";



                    int durationMs = _soundNotificationService.PrayerCallDurationMs + 2000;

                    TriggerTransientNotification("\U0001F54C", L10n["Notification.PrayerReminderTitle"], msg, durationMs, isPrayer: true);

                    if (_settingsService.CurrentSettings.PrayerSoundEnabled)

                    {

                        try

                        {

                            _soundNotificationService.PlayPrayerCall();

                        }

                        catch { }

                    }

                }

            };



            LocalizationService.Instance.LanguageChanged += (s, lang) =>

            {

                OnPropertyChanged(nameof(CurrentSlideTitle));

                OnPropertyChanged(nameof(PinToolTipText));

                OnPropertyChanged(nameof(HideToolTipText));

            };



            _ = _mediaService.InitializeAsync();

            _ = _volumeService.InitializeAsync();

            _ = _batteryService.InitializeAsync();



            WidgetHost.EvaluateHighestPriorityWidget();

            UpdateGeometryForState(NotchState.Collapsed);

        }

        public void UpdateTimerAlternationState()
        {
            bool hasTimer = TimerStopwatch?.IsAnyTimerRunning == true;
            bool hasDownload = Download?.HasActiveDownloads == true;

            if (CurrentState == NotchState.Collapsed && (hasTimer || hasDownload))
            {
                if (!_timerAlternationTimer.IsEnabled)
                {
                    IsCollapsedTimerAlternatePhase = false;
                    IsCollapsedDownloadPhaseActive = false;
                    _timerAlternationTimer.Start();
                }
            }
            else
            {
                _timerAlternationTimer.Stop();
                if (IsCollapsedTimerAlternatePhase)
                {
                    IsCollapsedTimerAlternatePhase = false;
                }
                if (IsCollapsedDownloadPhaseActive)
                {
                    IsCollapsedDownloadPhaseActive = false;
                }
            }
        }

        private void OnTimerAlternationTick(object? sender, EventArgs e)
        {
            bool hasTimer = TimerStopwatch?.IsAnyTimerRunning == true;
            bool hasDownload = Download?.HasActiveDownloads == true;

            if (CurrentState != NotchState.Collapsed || (!hasTimer && !hasDownload))
            {
                _timerAlternationTimer.Stop();
                IsCollapsedTimerAlternatePhase = false;
                IsCollapsedDownloadPhaseActive = false;
                UpdateGeometryForState(CurrentState);
                StateAnimationRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (hasDownload && !hasTimer)
            {
                IsCollapsedTimerAlternatePhase = false;
                IsCollapsedDownloadPhaseActive = !IsCollapsedDownloadPhaseActive;
            }
            else if (hasTimer && !hasDownload)
            {
                IsCollapsedDownloadPhaseActive = false;
                IsCollapsedTimerAlternatePhase = !IsCollapsedTimerAlternatePhase;
                if (IsCollapsedTimerAlternatePhase && TimerStopwatch.IsTimerRunning && TimerStopwatch.IsStopwatchRunning)
                {
                    _alternateBetweenTimerAndStopwatch = !_alternateBetweenTimerAndStopwatch;
                    OnPropertyChanged(nameof(IsCollapsedStopwatchDisplay));
                    OnPropertyChanged(nameof(ShowTimerIconInCollapsed));
                    OnPropertyChanged(nameof(ShowStopwatchIconInCollapsed));
                }
            }
            else
            {
                // Both Download and Timer running: Cycle Normal -> Download -> Timer -> Normal ...
                if (!IsCollapsedDownloadPhaseActive && !IsCollapsedTimerAlternatePhase)
                {
                    IsCollapsedDownloadPhaseActive = true;
                    IsCollapsedTimerAlternatePhase = false;
                }
                else if (IsCollapsedDownloadPhaseActive)
                {
                    IsCollapsedDownloadPhaseActive = false;
                    IsCollapsedTimerAlternatePhase = true;
                    if (TimerStopwatch.IsTimerRunning && TimerStopwatch.IsStopwatchRunning)
                    {
                        _alternateBetweenTimerAndStopwatch = !_alternateBetweenTimerAndStopwatch;
                        OnPropertyChanged(nameof(IsCollapsedStopwatchDisplay));
                        OnPropertyChanged(nameof(ShowTimerIconInCollapsed));
                        OnPropertyChanged(nameof(ShowStopwatchIconInCollapsed));
                    }
                }
                else
                {
                    IsCollapsedDownloadPhaseActive = false;
                    IsCollapsedTimerAlternatePhase = false;
                }
            }

            UpdateGeometryForState(CurrentState);
            StateAnimationRequested?.Invoke(this, EventArgs.Empty);
        }

        private bool IsWidgetEnabled(WidgetType type)

        {

            var s = _settingsService.CurrentSettings;

            return type switch

            {

                WidgetType.Media => s.IsMediaWidgetEnabled,

                _ => true

            };

        }



        private void ApplyCurrentSettings(AppSettings settings)

        {

            _collapseDelay = TimeSpan.FromMilliseconds(Math.Max(100, settings.HoverCollapseDelayMs));

            _expandDelay = TimeSpan.FromMilliseconds(Math.Max(100, settings.HoverExpandDelayMs));



            if (_initialStartupComplete)
            {
                if (settings.IsDownloadMonitorEnabled) _downloadService.Start();
                else _downloadService.Stop();
            }
            else if (!settings.IsDownloadMonitorEnabled)
            {
                _downloadService.Stop();
            }

            IsDoNotDisturbEnabled = settings.IsDoNotDisturbEnabled;
            if (settings.IsWindowsNotificationSyncEnabled) _windowsNotificationService.Start();
            else _windowsNotificationService.Stop();



            ThemeManager.IsAccentColorEnabled = settings.IsAccentColorEnabled;
            ThemeManager.CustomAccentColorHex = string.IsNullOrWhiteSpace(settings.CustomAccentColorHex)
                ? "#3B82F6"
                : settings.CustomAccentColorHex;
            ThemeManager.ApplyMaterial(settings.NotchMaterial ?? "OLED");

            ThemeManager.ApplyAccentColor(settings.AccentColor, force: false);

            ShowWeatherInCollapsedNotch = settings.ShowWeatherInCollapsedNotch;
            ShowBatteryInCollapsedNotch = settings.ShowBatteryInCollapsedNotch;
            ShowPetInCollapsedNotch = settings.ShowPetInCollapsedNotch;
            OnPropertyChanged(nameof(IsCollapsedWeatherVisible));
            OnPropertyChanged(nameof(IsCollapsedBatteryVisible));
            OnPropertyChanged(nameof(IsCollapsedPetVisible));

            FontScaleService.SetScale(settings.FontScale);

            OnPropertyChanged(nameof(FontScale));

            OnPropertyChanged(nameof(IsPrivacyActive));



            _activeModuleIds.Clear();
            var modules = settings.NavbarModules ?? AppSettings.GetDefaultNavbarModules();
            foreach (var mod in modules)
            {
                if (string.Equals(mod.Id, "home", StringComparison.OrdinalIgnoreCase) || mod.IsEnabled)
                {
                    _activeModuleIds.Add(mod.Id.ToLowerInvariant());
                }
            }
            foreach (var def in AppSettings.GetDefaultNavbarModules())
            {
                if (!modules.Any(m => string.Equals(m.Id, def.Id, StringComparison.OrdinalIgnoreCase)) && def.IsEnabled)
                {
                    _activeModuleIds.Add(def.Id.ToLowerInvariant());
                }
            }
            if (!_activeModuleIds.Contains("home"))
            {
                _activeModuleIds.Insert(0, "home");
            }

            if (CurrentSlideIndex >= TotalActiveSlides)
            {
                CurrentSlideIndex = 0;
            }

            OnPropertyChanged(nameof(ActiveModuleIds));
            OnPropertyChanged(nameof(TotalActiveSlides));
            OnPropertyChanged(nameof(CurrentActiveModuleId));
            OnPropertyChanged(nameof(CurrentSlideTitle));
            OnPropertyChanged(nameof(HomeSlideIndex));
            OnPropertyChanged(nameof(ControlCenterSlideIndex));
            OnPropertyChanged(nameof(MediaSlideIndex));
            OnPropertyChanged(nameof(WeatherSlideIndex));
            OnPropertyChanged(nameof(PrayerSlideIndex));
            OnPropertyChanged(nameof(WaterSlideIndex));
            OnPropertyChanged(nameof(NoteSlideIndex));
            OnPropertyChanged(nameof(TodoSlideIndex));
            OnPropertyChanged(nameof(ClipboardSlideIndex));
            OnPropertyChanged(nameof(TimerSlideIndex));
            OnPropertyChanged(nameof(ShelfSlideIndex));
            OnPropertyChanged(nameof(IsScreenTimeActive));
            OnPropertyChanged(nameof(ScreenTimeSlideIndex));
            OnPropertyChanged(nameof(IsTranslateActive));
            OnPropertyChanged(nameof(TranslateSlideIndex));
            Translate?.UpdateEngineBadge();
            OnPropertyChanged(nameof(IsHomeActive));
            OnPropertyChanged(nameof(IsControlCenterActive));
            OnPropertyChanged(nameof(IsMediaActive));
            OnPropertyChanged(nameof(IsWeatherActive));
            OnPropertyChanged(nameof(IsPrayerActive));
            OnPropertyChanged(nameof(IsWaterActive));
            OnPropertyChanged(nameof(IsNoteActive));
            OnPropertyChanged(nameof(IsTodoActive));
            OnPropertyChanged(nameof(IsClipboardActive));
            OnPropertyChanged(nameof(IsTimerActive));
            OnPropertyChanged(nameof(IsShelfActive));



            IsPhoneShareEnabled = settings.IsPhoneShareEnabled;
            if (ScreenTimeService != null)
            {
                ScreenTimeService.IsEnabled = settings.IsScreenTimeEnabled;
                ScreenTimeService.IdleThresholdSeconds = settings.ScreenTimeIdleSeconds;
            }

            if (!settings.IsPhoneShareEnabled)

            {

                PhoneShare.Stop();

            }



            if (settings.IsPrayerReminderEnabled)

            {

                _prayerService.UpdateLocation(settings.PrayerCityPreset, settings.PrayerLatitude, settings.PrayerLongitude);

                _prayerService.StartMonitoring();

            }

            else

            {

                _prayerService.StopMonitoring();

            }



            if (settings.IsWeatherEnabled)
            {
                if (_initialStartupComplete)
                {
                    _ = _weatherService.RefreshAsync(settings.WeatherCity, settings.WeatherLatitude, settings.WeatherLongitude, settings.IsFahrenheit);
                    _weatherService.StartPeriodicUpdates();
                }
            }
            else
            {
                _weatherService.StopPeriodicUpdates();
            }



            _waterService.UpdateInterval(settings.WaterReminderIntervalMinutes);

            if (settings.IsWaterReminderEnabled)

            {

                _waterService.UpdateGoal(settings.WaterDailyGoalMl);

                _waterService.StartReminder(settings.WaterReminderIntervalMinutes);

            }

            else

            {

                _waterService.StopReminder();

            }



            if (Notification.IsWaterAlarm)

            {

                if (settings.WaterSoundEnabled) StartWaterAlarmSoundLoop();

                else _waterAlarmSoundTimer?.Stop();

            }



            // If auto-hide was disabled while fullscreen was active, restore visibility

            if (settings.IsFullscreenAutoHideEnabled)

            {

                _fullscreenDetector.Start();

            }

            else

            {

                _fullscreenDetector.Stop();

                if (IsFullscreenActive)

                {

                    IsFullscreenActive = false;

                    VisibilityChanged?.Invoke(this, EventArgs.Empty);

                }

            }



            // Peek dari slim bar valid saat manual slim-hide aktif ATAU saat fullscreen + mode slim aktif.

            if (!IsManualSlimHidden && (!settings.IsFullscreenAutoHideEnabled || !settings.IsFullscreenSlimBarEnabled))

            {

                IsSlimBarPeekActive = false;

                CancelPendingSlimBarPeekClose();

            }



            // Jika mode fullscreen (slim bar / hide) diubah saat sedang fullscreen,

            // minta view melakukan transisi ulang tanpa menunggu event detektor.

            if (IsFullscreenActive)
            {
                VisibilityChanged?.Invoke(this, EventArgs.Empty);
            }

            // Sanitasi monitor tujuan jika monitor tersimpan sedang dicabut/tidak aktif
            var connectedMonitors = _displayService.GetMonitors();
            if (!string.IsNullOrEmpty(settings.TargetMonitorDeviceName) &&
                !connectedMonitors.Any(m => string.Equals(m.DeviceName, settings.TargetMonitorDeviceName, StringComparison.OrdinalIgnoreCase)))
            {
                var primaryMon = connectedMonitors.FirstOrDefault(m => m.IsPrimary) ?? connectedMonitors.FirstOrDefault();
                if (primaryMon != null)
                {
                    Log.Information("[Display] Saved monitor '{Saved}' is disconnected. Defaulting to primary '{Primary}'",
                        settings.TargetMonitorDeviceName, primaryMon.DeviceName);
                    settings.TargetMonitorDeviceName = primaryMon.DeviceName;
                    _ = _settingsService.SaveAsync(settings);
                }
            }

            PositionUpdateRequested?.Invoke(this, EventArgs.Empty);

            IsNotchTimerGlowEnabled = settings.IsNotchTimerGlowEnabled;

            IsNotchAlertGlowEnabled = settings.IsNotchAlertGlowEnabled;

            IsPetEnabled = settings.IsPetEnabled;

            PetCompanionService.Instance.IsEnabled = settings.IsPetEnabled;

            PetCompanionService.Instance.Style = settings.PetStyle;

            WidgetHost.EvaluateHighestPriorityWidget();

            double oldWidth = TargetWidth;

            double oldHeight = TargetHeight;

            UpdateGeometryForState(CurrentState);

            if (Math.Abs(oldWidth - TargetWidth) > 0.5 || Math.Abs(oldHeight - TargetHeight) > 0.5)

            {

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            }

        }



        public void ToggleManualVisibility()

        {

            if (IsManualSlimHidden && !IsManuallyHidden)

            {

                IsManualSlimHidden = false;

                IsSlimBarPeekActive = false;

                CancelPendingSlimBarPeekClose();

                Log.Information("Manual slim hide cleared via Tray toggle.");

                VisibilityChanged?.Invoke(this, EventArgs.Empty);

                return;

            }

            IsManuallyHidden = !IsManuallyHidden;

            if (IsManuallyHidden)

            {

                IsSlimBarPeekActive = false;

                CancelPendingSlimBarPeekClose();

                Collapse();

            }

            Log.Information("Manual visibility toggled: IsManuallyHidden={IsManuallyHidden}", IsManuallyHidden);

            VisibilityChanged?.Invoke(this, EventArgs.Empty);

        }



        /// <summary>

        /// Membuka notch sementara dari slim bar saat fullscreen atau manual slim-hide (dipicu hover 3 detik).

        /// Notch muncul dalam state collapsed; hover/klik berikutnya mengikuti perilaku normal.

        /// </summary>

        public void OpenSlimBarPeek()

        {

            bool hiddenAsSlim = IsManualSlimHidden || (IsFullscreenActive && _settingsService.CurrentSettings.IsFullscreenSlimBarEnabled);

            if (!hiddenAsSlim || IsManuallyHidden) return;

            if (IsSlimBarPeekActive) return;



            CancelPendingSlimBarPeekClose();

            if (CurrentState != NotchState.Collapsed)
            {
                Collapse();
            }

            IsSlimBarPeekActive = true;

            _peekOpenedTick = Environment.TickCount64;

            VisibilityChanged?.Invoke(this, EventArgs.Empty);

            Log.Debug("Slim bar hover: opening collapsed notch peek (Fullscreen={Fullscreen}).", IsFullscreenActive);

        }



        /// <summary>

        /// Menutup notch peek dan mengembalikan tampilan ke slim bar.

        /// </summary>

        public void CloseSlimBarPeek()

        {

            if (!IsSlimBarPeekActive) return;

            if (IsLockedExpanded) return;



            CancelPendingSlimBarPeekClose();



            if (CurrentState == NotchState.Expanded)

            {

                Collapse();

                return;

            }



            IsSlimBarPeekActive = false;

            VisibilityChanged?.Invoke(this, EventArgs.Empty);

            Log.Debug("Fullscreen slim bar hover: closing notch peek.");

        }



        private void ScheduleSlimBarPeekClose(int delayMs)

        {

            CancelPendingSlimBarPeekClose();



            // Cegah peek ditutup saat morph masuk masih berjalan; kalau tidak,

            // animasi balik akan memotong morph dan terlihat melompat.

            if (_peekOpenedTick != 0L)

            {

                int sinceOpenMs = (int)(Environment.TickCount64 - _peekOpenedTick);

                delayMs = Math.Max(delayMs, Math.Max(0, PeekMorphGuardMs - sinceOpenMs));

            }

            _peekCloseCts = new CancellationTokenSource();

            var token = _peekCloseCts.Token;



            Task.Delay(delayMs, token).ContinueWith(t =>

            {

                if (t.IsCanceled) return;



                Application.Current?.Dispatcher.Invoke(() =>

                {

                    if (token.IsCancellationRequested) return;

                    CancelPendingSlimBarPeekClose();

                    if (!IsSlimBarPeekActive || IsLockedExpanded) return;



                    if (CurrentState == NotchState.Expanded)

                    {

                        Collapse();

                        return;

                    }



                    IsSlimBarPeekActive = false;

                    VisibilityChanged?.Invoke(this, EventArgs.Empty);

                });

            }, TaskScheduler.Default);

        }



        private void CancelPendingSlimBarPeekClose()

        {

            if (_peekCloseCts != null)

            {

                _peekCloseCts.Cancel();

                _peekCloseCts.Dispose();

                _peekCloseCts = null;

            }

        }



        [RelayCommand]

        public void OnMouseEnter()

        {

            CancelPendingCollapse();

            CancelPendingSlimBarPeekClose();



            // Alarm minum aktif atau sedang disembunyikan ke slim bar: hover tidak boleh membuka notch.

            if (Notification.IsWaterAlarm) return;
            if (IsSlimBarVisible || IsManuallyHidden) return;



            // Khusus peek dari slim bar saat fullscreen: hover hanya mempertahankan
            // pill notch dan memberi feedback stretch; panel penuh dibuka lewat klik.
            // Saat mode Hide manual di desktop (non-fullscreen), hover langsung membuka panel.
            if (IsSlimBarPeekActive)
            {
                if (IsFullscreenActive || CurrentState != NotchState.Collapsed)
                {
                    HoverStretchChanged?.Invoke(this, true);
                    return;
                }
            }



            if (CurrentState == NotchState.Collapsed)

            {
                if (IsNotificationDropdownActive)
                {
                    Expand();
                    return;
                }

                ScheduleDelayedExpand();

            }

        }



        private bool _initialStartupComplete;

        private void InitializeBrightnessAsync()
        {
            _ = _brightnessService.InitializeAsync().ContinueWith(_ =>
            {
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    OnPropertyChanged(nameof(IsBrightnessSupported));
                    OnPropertyChanged(nameof(ScreenBrightnessPercent));
                    _isBrightnessInitialized = true;
                });
            });
        }

        [RelayCommand]
        public void OnMouseLeave()
        {
            CancelPendingExpand();

            Log.Debug("[ViewModel] OnMouseLeave: State={State}, IsLocked={Locked}, Picker={Picker}",
                CurrentState, IsLockedExpanded, (Volume != null && Volume.IsDevicePickerOpen) || (Media != null && Media.IsLyricsVersionPickerOpen));

            if (IsLockedExpanded || (Volume != null && Volume.IsDevicePickerOpen) || (Media != null && Media.IsLyricsVersionPickerOpen))
            {
                return;
            }



            if (IsSlimBarPeekActive)

            {

                int delay = CurrentState == NotchState.Expanded

                    ? (int)Math.Max(100, _collapseDelay.TotalMilliseconds) + 340

                    : (int)Math.Max(100, _collapseDelay.TotalMilliseconds);

                ScheduleSlimBarPeekClose(delay);

            }



            ScheduleDelayedCollapse();

        }



        [RelayCommand]

        public void OnPillClicked()

        {

            CancelPendingExpand();

            CancelPendingCollapse();



            if (CurrentState == NotchState.Collapsed)

            {

                // Saat peek fullscreen, klik pill cukup membuka panel tanpa mengunci;

                // agar notch tetap kembali ke slim bar saat kursor keluar.

                Expand(isLock: !IsSlimBarPeekActive);

            }

        }



        public void Expand(bool isLock = false)

        {

            if (IsSlimBarVisible || IsManuallyHidden) return;

            if (IsManualSlimHidden && !IsFullscreenActive && !IsSlimBarPeekActive && (IsNotificationDropdownActive || Notification?.IsWaterAlarm == true))
            {
                IsSlimBarPeekActive = true;
                _peekOpenedTick = 0L;
            }

            CancelPendingExpand();

            CancelPendingCollapse();

            CancelPendingSlimBarPeekClose();



            if (isLock)

            {

                IsLockedExpanded = true;

            }



            if (CurrentState != NotchState.Expanded)
            {
                if (IsCollapsedTimerPhaseActive && TimerStopwatch?.IsAnyTimerRunning == true)
                {
                    TimerStopwatch.IsTimerMode = !IsCollapsedStopwatchDisplay;
                    CurrentSlideIndex = TimerSlideIndex;
                }
                else
                {
                    CurrentSlideIndex = WidgetHost.CurrentWidgetType == WidgetType.Timer ? TimerSlideIndex : 0;
                }



                Water.IsUiActive = true;

                Water.RefreshUi();



                CurrentState = NotchState.Expanded;

                PetCompanionService.Instance.IsNotchExpanded = true;

                UpdateGeometryForState(NotchState.Expanded);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                UpdateSlideTelemetryState();

            }

        }



        private void UpdateSlideTelemetryState()

        {

            bool isControlCenterActive = CurrentState == NotchState.Expanded && CurrentSlideIndex == ControlCenterSlideIndex;

            if (isControlCenterActive)

            {

                SystemHealth.StartMonitoring();

                _batteryService.SetDetailedTelemetryActive(true);

            }

            else

            {

                SystemHealth.StopMonitoring();

                _batteryService.SetDetailedTelemetryActive(false);

            }

            bool isPrayerActive = CurrentState == NotchState.Expanded && IsPrayerActive;

            if (isPrayerActive)

            {

                Prayer.StartLiveCountdown();

            }

            else

            {

                Prayer.StopLiveCountdown();

            }

            if (ScreenTime != null)
            {
                bool isScreenTimeActive = CurrentState == NotchState.Expanded && IsScreenTimeActive;
                ScreenTime.IsUiActive = isScreenTimeActive;
                if (isScreenTimeActive)
                {
                    ScreenTime.Refresh();
                }
            }

        }



        public void Collapse()

        {

            CancelPendingExpand();

            CancelPendingCollapse();

            IsLockedExpanded = false;

            SystemHealth.StopMonitoring();

            _batteryService.SetDetailedTelemetryActive(false);

            Prayer.StopLiveCountdown();

            Water.IsUiActive = false;
            if (ScreenTime != null)
            {
                ScreenTime.IsUiActive = false;
            }
            MemoryManagementService.Instance.TrimMemory("Collapse");

            if (Volume != null)

            {

                Volume.IsDevicePickerOpen = false;

            }

            if (Media != null)

            {

                Media.IsLyricsVersionPickerOpen = false;

            }



            bool didCollapse = CurrentState != NotchState.Collapsed;

            if (didCollapse)

            {

                CurrentState = NotchState.Collapsed;

                PetCompanionService.Instance.IsNotchExpanded = false;

                UpdateGeometryForState(NotchState.Collapsed);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            }



            if (IsSlimBarPeekActive)

            {

                // Tunggu animasi collapse hanya kalau memang ada perubahan state.

                // Untuk hover-peek yang belum diklik, state sudah collapsed, jadi

                // jangan tambah 340 ms lagi: peek bisa langsung bermorph balik.

                ScheduleSlimBarPeekClose(didCollapse ? 340 : 0);

            }

        }



        public void RefreshBatteryState()

        {

            _batteryService.RefreshPowerState();

        }



        [RelayCommand]

        public void RequestClose()

        {

            RequestCloseEvent?.Invoke(this, EventArgs.Empty);

        }



        public void NavigateToTimerSlide()

        {

            CancelPendingCollapse();

            IsLockedExpanded = true;

            CurrentSlideIndex = TimerSlideIndex;



            if (CurrentState != NotchState.Expanded)

            {

                CurrentState = NotchState.Expanded;

                PetCompanionService.Instance.IsNotchExpanded = true;

                UpdateGeometryForState(NotchState.Expanded);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            }



            SlideChanged?.Invoke(this, CurrentSlideIndex);

        }



        public void NavigateToDownloadsPanel()

        {

            CancelPendingCollapse();

            CurrentSlideIndex = ControlCenterSlideIndex;



            if (CurrentState != NotchState.Expanded)

            {

                CurrentState = NotchState.Expanded;

                PetCompanionService.Instance.IsNotchExpanded = true;

                UpdateGeometryForState(NotchState.Expanded);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            }



            UpdateSlideTelemetryState();

            SlideChanged?.Invoke(this, CurrentSlideIndex);

        }



        public void Shutdown()

        {

            PhoneShare.Dispose();

            Download.Dispose();

            _downloadService.Dispose();
            _windowsNotificationService.Dispose();
            _keyboardLockService?.Dispose();
            _brightnessService?.Dispose();
            ScreenTimeService?.Dispose();
            (_waterService as IDisposable)?.Dispose();
            _updateService.UpdateAvailable -= OnUpdateServiceUpdateAvailable;
            _updateService?.Dispose();

        }



        private void ScheduleDelayedCollapse()

        {

            CancelPendingCollapse();

            _collapseCts = new CancellationTokenSource();

            var token = _collapseCts.Token;



            Task.Delay(_collapseDelay, token).ContinueWith(t =>

            {

                if (!t.IsCanceled)

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        if (token.IsCancellationRequested) return;

                        CancelPendingCollapse();

                        if (!IsLockedExpanded && !(Volume != null && Volume.IsDevicePickerOpen) && !(Media != null && Media.IsLyricsVersionPickerOpen))

                        {

                            Collapse();

                        }

                    });

                }

            }, TaskScheduler.Default);

        }



        public void CancelPendingCollapse()

        {

            if (_collapseCts != null)

            {

                _collapseCts.Cancel();

                _collapseCts.Dispose();

                _collapseCts = null;

            }

        }



        private void ScheduleDelayedExpand()

        {

            CancelPendingExpand();



            HoverStretchChanged?.Invoke(this, true);



            _expandCts = new CancellationTokenSource();

            var token = _expandCts.Token;



            Task.Delay(_expandDelay, token).ContinueWith(t =>

            {

                if (!t.IsCanceled)

                {

                    Application.Current?.Dispatcher.Invoke(() =>

                    {

                        if (CurrentState == NotchState.Collapsed)

                        {

                            Expand(isLock: false);

                        }

                    });

                }

            }, TaskScheduler.Default);

        }



        public void CancelPendingExpand()

        {

            if (_expandCts != null)

            {

                _expandCts.Cancel();

                _expandCts.Dispose();

                _expandCts = null;

            }



            if (CurrentState == NotchState.Collapsed)

            {

                HoverStretchChanged?.Invoke(this, false);

            }

        }



        /// <summary>

        /// Lebar notch collapsed hasil pengukuran view saat lirik aktif (null = kembali ke lebar default).

        /// </summary>

        public void SetCollapsedLyricsWidthOverride(double? width)

        {

            bool same = _collapsedLyricsWidthOverride.HasValue == width.HasValue &&

                        (!width.HasValue || Math.Abs(_collapsedLyricsWidthOverride!.Value - width.Value) < 0.5);

            if (same)

            {

                return;

            }



            _collapsedLyricsWidthOverride = width;

            if (CurrentState != NotchState.Collapsed || IsWelcomeGreetingActive)

            {

                return;

            }



            UpdateGeometryForState(CurrentState);

            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

        }



        private void UpdateGeometryForState(NotchState state)

        {

            if (state == NotchState.Expanded)

            {

                // Lebar notch konsisten mengikuti slide yang paling lebar (saat ini Cuaca 620px)
                TargetWidth = MaxExpandedWidth;



                if (CurrentSlideIndex == WeatherSlideIndex)

                {

                    TargetHeight = ExpandedWeatherHeight;

                }

                else if (IsNoteActive)

                {

                    TargetHeight = ExpandedNoteHeight;

                }

                else if (IsClipboardActive)

                {

                    TargetHeight = ExpandedClipboardHeight;

                }

                else if (CurrentSlideIndex == HomeSlideIndex)

                {

                    TargetHeight = IsHomeNotificationActive ? (ExpandedHomeHeight + 56.0) : ExpandedHomeHeight;

                }

                else if (IsTodoActive)

                {

                    int tasksCount = Todo?.Tasks?.Count ?? 0;

                    double todoCardHeight = tasksCount <= 2 ? 136.0 : Math.Max(136.0, 78.0 + (tasksCount * 31.0));

                    TargetHeight = Math.Min(600.0, todoCardHeight + 42.0 + 36.0) + NavDockExtraHeight;

                }

                else if (CurrentSlideIndex == MediaSlideIndex)

                {

                    TargetHeight = (Media?.IsLyricsVersionPickerOpen == true)
                        ? ExpandedMediaPickerHeight
                        : (Media?.IsLyricsExpanded == true ? ExpandedMediaLyricsHeight : ExpandedMediaHeight);

                }

                else if (CurrentSlideIndex == ControlCenterSlideIndex)

                {

                    double baseCcH = ExpandedControlCenterHeight;

                    if (Download?.HasActiveDownloads == true)

                    {

                        baseCcH += DownloadStripExtraHeight;

                    }

                    if (IsWifiExpanded || IsBluetoothExpanded)
                    {
                        baseCcH += 184.0;
                    }
                    else if (IsAudioOutputExpanded)
                    {
                        baseCcH += 122.0;
                    }

                    TargetHeight = baseCcH;

                }

                else if (IsPrayerActive)

                {

                    TargetHeight = ExpandedPrayerHeight;

                }

                else if (IsWaterActive)

                {

                    TargetHeight = ExpandedWaterHeight;

                }

                else if (IsTimerActive)

                {

                    TargetHeight = ExpandedTimerHeight;

                }

                else if (IsShelfActive)

                {

                    TargetHeight = (PhoneShare?.IsPanelOpen == true) ? 294.0 : ExpandedShelfHeight;

                }

                else if (IsScreenTimeActive || CurrentSlideIndex == ScreenTimeSlideIndex)

                {

                    TargetHeight = ExpandedScreenTimeHeight;

                }

                else if (IsTranslateActive || CurrentSlideIndex == TranslateSlideIndex)

                {

                    TargetHeight = ExpandedTranslateHeight;

                }

                else

                {

                    TargetHeight = ExpandedHeight;

                }



                TargetCornerRadius = ExpandedCornerRadius;

            }

            else

            {

                // Dynamic collapsed width based on active widget

                double collapsedWidth = CollapsedWidth;



                if (WidgetHost != null)

                {

                    switch (WidgetHost.CurrentWidgetType)

                    {

                        case WidgetType.Notification:
                            if (Notification.IsWaterAlarm)
                            {
                                collapsedWidth = 340.0;
                            }
                            else
                            {
                                int textLen = (Notification.Title?.Length ?? 0) + (Notification.Message?.Length ?? 0);
                                collapsedWidth = Math.Clamp(220.0 + (textLen * 3.8), 280.0, 360.0);
                            }
                            break;

                        case WidgetType.Hud:
                        case WidgetType.Volume:

                            collapsedWidth = 290.0;

                            break;

                        case WidgetType.Battery:

                            collapsedWidth = 230.0;

                            break;

                        case WidgetType.Media:

                            double baseMediaW = 240.0;
                            if (ShowWeatherInCollapsedNotch) baseMediaW += 68.0;
                            if (ShowBatteryInCollapsedNotch && Battery?.HasBattery == true) baseMediaW += 68.0;
                            if (ShowPetInCollapsedNotch && IsPetEnabled) baseMediaW += 34.0;

                            collapsedWidth = Media.IsCollapsedLyricsActive ? baseMediaW + 140.0 : baseMediaW;

                            break;

                        case WidgetType.Timer:

                            double baseTimerW = 210.0;
                            if (ShowWeatherInCollapsedNotch) baseTimerW += 68.0;
                            if (ShowBatteryInCollapsedNotch && Battery?.HasBattery == true) baseTimerW += 68.0;
                            if (ShowPetInCollapsedNotch && IsPetEnabled) baseTimerW += 34.0;

                            collapsedWidth = baseTimerW;

                            break;

                        case WidgetType.Clock:

                        default:

                            double baseClockW = CollapsedWidth;
                            if (ShowWeatherInCollapsedNotch) baseClockW += 68.0;
                            if (ShowBatteryInCollapsedNotch && Battery?.HasBattery == true) baseClockW += 68.0;
                            if (ShowPetInCollapsedNotch && IsPetEnabled) baseClockW += 38.0;

                            collapsedWidth = baseClockW;

                            break;

                    }

                }



                if (WidgetHost != null && WidgetHost.CurrentWidgetType == WidgetType.Media &&

                    Media.IsCollapsedLyricsActive && _collapsedLyricsWidthOverride.HasValue)

                {

                    // Lebar notch mengikuti area lirik aktif: minimal selebar widget yang sedang aktif agar tidak tumpang tindih

                    collapsedWidth = Math.Max(collapsedWidth, Math.Min(_collapsedLyricsWidthOverride.Value, MaxExpandedWidth));

                }

                if (IsCollapsedDownloadPhaseActive)
                {
                    collapsedWidth = Math.Max(265.0, collapsedWidth);
                }

                OnPropertyChanged(nameof(CollapsedWidgetRowHeight));
                if (IsNotificationDropdownActive)
                {
                    TargetWidth = Math.Max(collapsedWidth, 420.0);
                    TargetHeight = NotificationQueueCount >= 2 ? 180.0 : (NotificationQueueCount == 1 ? 170.0 : 100.0);
                    TargetCornerRadius = 22.0;
                }
                else
                {
                    TargetWidth = collapsedWidth;
                    TargetHeight = CollapsedWidgetRowHeight;
                    TargetCornerRadius = TargetHeight > CollapsedHeight ? 18.0 : CollapsedCornerRadius;
                }

            }

        }



        public void SuspendPower()

        {

            Log.Information("Entering Power Suspend: Pausing timers and trimming working set");

            Clock.Pause();

            _downloadService.Suspend();

            _privacyService.Pause();

            _fullscreenDetector.Stop();



            try

            {

                NativeMethods.EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);

            }

            catch { }

        }



        public void ResumePower()

        {

            Log.Information("Resuming from Power Suspend: Restoring timers");

            Clock.Resume();

            _privacyService.Resume();

            if (_settingsService.CurrentSettings.IsFullscreenAutoHideEnabled)

            {

                _fullscreenDetector.Start();

            }

            if (_settingsService.CurrentSettings.IsDownloadMonitorEnabled)

            {

                _downloadService.Resume();

            }

            RefreshBatteryState();



            PositionUpdateRequested?.Invoke(this, EventArgs.Empty);

        }

        public void RefreshFullscreenCheck()
        {
            _fullscreenDetector.RefreshNow();
        }

        private void OnWindowsNotificationReceived(object? sender, WindowsNotificationModel item)
        {
            if (!_settingsService.CurrentSettings.IsWindowsNotificationSyncEnabled) return;
            if (IsDoNotDisturbEnabled && !item.AppId.Contains("WindowsAlarms", StringComparison.OrdinalIgnoreCase))
            {
                Log.Debug("[NotchViewModel] DND active -> ignored Windows toast from {AppId}", item.AppId);
                return;
            }

            Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    var (appName, icon, appType, brandColor) = NotificationAppResolver.ResolveDetailed(item.AppId, item.AppName, item.Icon);

                    string title = string.IsNullOrWhiteSpace(item.Title) ? appName : item.Title;
                    string message = item.Message;
                    string timestamp = L10n["Notification.TimestampNow"] ?? "now";

                    int settingSeconds = _settingsService?.CurrentSettings?.NotificationDurationSeconds ?? 3;
                    int durationMs = Math.Max(2500, settingSeconds * 1000);

                    var bannerItem = new NotificationBannerItem
                    {
                        AppName = appName,
                        AppId = item.AppId,
                        Title = title,
                        Message = message,
                        Icon = icon,
                        ImagePath = item.ImagePath,
                        AppType = appType,
                        BrandColor = brandColor,
                        TimestampText = timestamp,
                        DurationMs = durationMs
                    };

                    Log.Information("[NotchViewModel] Triggering notification dropdown banner: [{App}] {Title} - {Message}", appName, title, message);
                    TriggerNotificationBanner(bannerItem);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "[NotchViewModel] Failed to display Windows notification");
                }
            });
        }

        public void TriggerHud(HudType type, double value = 0, bool isFlag = false)
        {
            var app = Application.Current;
            if (app == null || app.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;

            app.Dispatcher.Invoke(() =>
            {
                Hud.HudType = type;
                switch (type)
                {
                    case HudType.Volume:
                        Hud.Title = L10n["Hud.Volume"];
                        Hud.HasProgressBar = true;
                        Hud.ProgressValue = value;
                        Hud.IsMuted = isFlag;
                        Hud.ValueText = isFlag ? L10n["Hud.Muted"] : ((int)Math.Round(value)).ToString();
                        break;

                    case HudType.Brightness:
                        Hud.Title = L10n["Hud.Brightness"];
                        Hud.HasProgressBar = true;
                        Hud.ProgressValue = value;
                        Hud.IsMuted = false;
                        Hud.ValueText = ((int)Math.Round(value)).ToString();
                        break;

                    case HudType.CapsLock:
                        Hud.Title = L10n["Hud.CapsLock"];
                        Hud.HasProgressBar = false;
                        Hud.IsStatusOn = isFlag;
                        Hud.ValueText = isFlag ? L10n["Hud.On"] : L10n["Hud.Off"];
                        break;

                    case HudType.NumLock:
                        Hud.Title = L10n["Hud.NumLock"];
                        Hud.HasProgressBar = false;
                        Hud.IsStatusOn = isFlag;
                        Hud.ValueText = isFlag ? L10n["Hud.On"] : L10n["Hud.Off"];
                        break;
                }

                WidgetHost.TriggerTransient(WidgetType.Hud, TimeSpan.FromMilliseconds(1600));
                Log.Information("[NotchViewModel] TriggerHud: Type={Type}, Title='{Title}', ValueText='{ValueText}', Progress={Progress}", type, Hud.Title, Hud.ValueText, Hud.ProgressValue);

                if (CurrentState == NotchState.Collapsed)
                {
                    UpdateGeometryForState(CurrentState);
                    StateAnimationRequested?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void TriggerTransientNotification(string icon, string title, string msg, int durationMs = 0, bool isPrayer = false, bool bypassDnd = false)

        {

            var app = Application.Current;

            if (app == null || app.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;



            int effectiveDurationMs;

            if (isPrayer)

            {

                effectiveDurationMs = durationMs > 0 ? durationMs : 15000;

            }

            else

            {

                int settingSeconds = _settingsService?.CurrentSettings?.NotificationDurationSeconds ?? 3;

                effectiveDurationMs = durationMs > 0 ? durationMs : Math.Max(2500, settingSeconds * 1000);

            }

            var (appName, resolvedIcon, appType, brandColor) = NotificationAppResolver.ResolveForInternal(icon, title);

            var bannerItem = new NotificationBannerItem
            {
                AppName = appName,
                Title = title,
                Message = msg,
                Icon = string.IsNullOrEmpty(icon) ? resolvedIcon : icon,
                AppType = appType,
                BrandColor = brandColor,
                TimestampText = L10n["Notification.TimestampNow"] ?? "now",
                DurationMs = effectiveDurationMs,
                IsPrayer = isPrayer,
                BypassDnd = bypassDnd || isPrayer
            };

            TriggerNotificationBanner(bannerItem);

        }

        private void SyncSecondNotificationPreview()
        {
            if (_notificationQueue.Count > 0)
            {
                var next = _notificationQueue.Peek();
                SecondNotification.SetBanner(
                    appName: next.AppName,
                    title: next.Title,
                    message: next.Message,
                    icon: next.Icon,
                    imagePath: next.ImagePath,
                    appType: next.AppType,
                    brandColorHex: next.BrandColor,
                    timestampText: next.TimestampText,
                    isPrayer: next.IsPrayer,
                    isWaterAlarm: next.IsWaterAlarm,
                    isUpdateNotice: next.IsUpdateNotice,
                    updateData: next.UpdateData
                );
            }
        }

        private static string NormalizeSingleLineText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            return text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
        }

        private bool IsDuplicateRecentNotification(NotificationBannerItem item)
        {
            if (item.IsWaterAlarm || item.IsUpdateNotice) return false;

            string key = $"{item.AppName}|{item.Title}|{item.Message}";
            var now = DateTime.UtcNow;

            if (_recentNotificationKeys.TryGetValue(key, out DateTime lastSeen) &&
                (now - lastSeen) < NotificationDedupeWindow)
            {
                return true;
            }

            _recentNotificationKeys[key] = now;

            if (_recentNotificationKeys.Count > 32)
            {
                var expired = new System.Collections.Generic.List<string>();
                foreach (var kvp in _recentNotificationKeys)
                {
                    if ((now - kvp.Value) >= NotificationDedupeWindow)
                    {
                        expired.Add(kvp.Key);
                    }
                }
                foreach (var k in expired)
                {
                    _recentNotificationKeys.Remove(k);
                }
            }

            return false;
        }

        private void EnqueueNotificationWithCap(NotificationBannerItem item)
        {
            // Coalesce matching AppName+Title already waiting in queue, and cap queue size
            var retained = new System.Collections.Generic.List<NotificationBannerItem>(_notificationQueue.Count);
            while (_notificationQueue.Count > 0)
            {
                var existing = _notificationQueue.Dequeue();
                bool sameThread = !item.IsWaterAlarm && !item.IsUpdateNotice &&
                                  !existing.IsWaterAlarm && !existing.IsUpdateNotice &&
                                  string.Equals(existing.AppName, item.AppName, StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(existing.Title, item.Title, StringComparison.OrdinalIgnoreCase);
                if (!sameThread)
                {
                    retained.Add(existing);
                }
            }

            while (retained.Count >= MaxNotificationQueueSize)
            {
                int dropIdx = retained.FindIndex(x => !x.IsWaterAlarm && !x.IsUpdateNotice);
                if (dropIdx < 0) dropIdx = 0;
                retained.RemoveAt(dropIdx);
            }

            foreach (var existing in retained)
            {
                _notificationQueue.Enqueue(existing);
            }
            _notificationQueue.Enqueue(item);
        }

        public void TriggerNotificationBanner(NotificationBannerItem item)
        {
            bool isExemptFromDnd = item.IsPrayer || item.IsWaterAlarm || item.IsUpdateNotice || item.BypassDnd;
            if (IsDoNotDisturbEnabled && !isExemptFromDnd)
            {
                Log.Debug("[NotchViewModel] DND active -> suppressed notification: [{App}] {Title}", item.AppName, item.Title);
                return;
            }

            var app = Application.Current;
            if (app == null || app.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;

            Action action = () =>
            {
                item.AppName = NormalizeSingleLineText(item.AppName);
                item.Title = NormalizeSingleLineText(item.Title);
                item.Message = NormalizeSingleLineText(item.Message);

                if (IsDuplicateRecentNotification(item))
                {
                    Log.Debug("[NotchViewModel] Suppressed duplicate notification: [{App}] {Title}", item.AppName, item.Title);
                    return;
                }

                if (IsNotificationDropdownActive)
                {
                    EnqueueNotificationWithCap(item);
                    SyncSecondNotificationPreview();
                    NotificationQueueCount = _notificationQueue.Count;
                    NotificationStackedPulseRequested?.Invoke(this, EventArgs.Empty);
                    Log.Information("[NotchViewModel] Notification enqueued (Queue count: {Count}): [{App}] {Title}", _notificationQueue.Count, item.AppName, item.Title);
                    return;
                }

                DisplaySingleNotificationBanner(item);
            };

            if (app.Dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                app.Dispatcher.InvokeAsync(action);
            }
        }

        private void DisplaySingleNotificationBanner(NotificationBannerItem item)
        {
            Notification.SetBanner(
                appName: item.AppName,
                title: item.Title,
                message: item.Message,
                icon: item.Icon,
                imagePath: item.ImagePath,
                appType: item.AppType,
                brandColorHex: item.BrandColor,
                timestampText: item.TimestampText,
                isPrayer: item.IsPrayer,
                isWaterAlarm: item.IsWaterAlarm,
                isUpdateNotice: item.IsUpdateNotice,
                updateData: item.UpdateData
            );

            SyncSecondNotificationPreview();
            IsNotificationDropdownActive = true;
            NotificationQueueCount = _notificationQueue.Count;

            MascotState mascotAlert = item.IsPrayer ? MascotState.Adzan : item.Icon switch
            {
                "\U0001F4F8" => MascotState.Screenshot,
                "\U0001F4CB" => MascotState.Copied,
                "\U0001F3A7" => MascotState.Bluetooth,
                "\u23F1\uFE0F" => MascotState.Timer,
                "\U0001F4A7" => MascotState.Drink,
                "\U0001F54C" => MascotState.Adzan,
                "\u23F0" => MascotState.Alarm,
                _ => MascotState.Notification
            };
            PetCompanionService.Instance.TriggerAlert(mascotAlert, TimeSpan.FromMilliseconds(item.DurationMs));

            if (_notificationDropdownTimer == null)
            {
                _notificationDropdownTimer = new DispatcherTimer();
                _notificationDropdownTimer.Tick += OnNotificationDropdownTimerTick;
            }
            _notificationDropdownTimer.Stop();
            _notificationDropdownTimer.Interval = TimeSpan.FromMilliseconds(item.DurationMs);
            _notificationDropdownTimer.Start();
        }

        private void OnNotificationDropdownTimerTick(object? sender, EventArgs e)
        {
            _notificationDropdownTimer?.Stop();
            DismissOrAdvanceNotification();
        }

        public void PauseNotificationDropdownTimer()
        {
            _notificationDropdownTimer?.Stop();
        }

        public void ResumeNotificationDropdownTimer()
        {
            if (IsNotificationDropdownActive && _notificationDropdownTimer != null)
            {
                int settingSeconds = _settingsService?.CurrentSettings?.NotificationDurationSeconds ?? 3;
                int durationMs = Math.Max(2000, settingSeconds * 1000);
                _notificationDropdownTimer.Interval = TimeSpan.FromMilliseconds(durationMs);
                _notificationDropdownTimer.Start();
            }
        }

        public void DismissOrAdvanceNotification()
        {
            if (IsUpdateDownloading) return;

            _notificationDropdownTimer?.Stop();
            _queueAdvanceTimer?.Stop();

            if (_notificationQueue.Count > 0)
            {
                var next = _notificationQueue.Dequeue();
                SyncSecondNotificationPreview();
                NotificationQueueCount = _notificationQueue.Count;
                int settingSec = _settingsService?.CurrentSettings?.NotificationDurationSeconds ?? 3;
                next.DurationMs = _notificationQueue.Count > 0 ? Math.Min(2500, settingSec * 1000) : Math.Max(2500, settingSec * 1000);

                if (_queueAdvanceTimer == null)
                {
                    _queueAdvanceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
                }

                _queueAdvanceTimer.Tag = next;
                _queueAdvanceTimer.Tick -= OnQueueAdvanceTimerTick;
                _queueAdvanceTimer.Tick += OnQueueAdvanceTimerTick;
                _queueAdvanceTimer.Start();
            }
            else
            {
                NotificationQueueCount = 0;
                IsNotificationDropdownActive = false;
                PetCompanionService.Instance.ClearAlert();
            }
        }

        private void OnQueueAdvanceTimerTick(object? sender, EventArgs e)
        {
            _queueAdvanceTimer?.Stop();
            if (_queueAdvanceTimer?.Tag is NotificationBannerItem next)
            {
                _queueAdvanceTimer.Tag = null;
                DisplaySingleNotificationBanner(next);
                NotificationAdvancedRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        private void OnUpdateServiceUpdateAvailable(object? sender, Models.UpdateCheckResult result)
        {
            if (_isUpdateIgnoredForSession) return;

            var app = Application.Current;
            if (app == null || app.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;

            app.Dispatcher.InvokeAsync(() =>
            {
                var bannerItem = new NotificationBannerItem
                {
                    AppName = "Kuri System",
                    Title = "Update available",
                    Message = $"v{result.LatestVersion} • {result.Title}",
                    Icon = "🚀",
                    AppType = "system",
                    BrandColor = "#0A84FF",
                    TimestampText = "now",
                    DurationMs = 35000,
                    IsUpdateNotice = true,
                    UpdateData = result
                };
                TriggerNotificationBanner(bannerItem);
            });
        }

        [RelayCommand]
        public void SimulateUpdateNotice()
        {
            var testResult = new Models.UpdateCheckResult
            {
                IsUpdateAvailable = true,
                CurrentVersion = new Version(1, 2, 0),
                LatestVersion = new Version(1, 3, 0),
                Title = "Kuri 1.3.0 - Update Test",
                ReleaseDate = DateTime.Now.ToString("yyyy-MM-dd"),
                Changelog = "- Pengujian Fitur: Notifikasi Konfirmasi di Notch [Ignore] & [Update]\n- Pengujian Fitur: Unduhan OTA dengan progress bar real-time\n- Pengujian Fitur: Penampil Catatan Rilis di Pengaturan",
                DownloadUrl = "test://simulate"
            };

            _isUpdateIgnoredForSession = false;
            OnUpdateServiceUpdateAvailable(this, testResult);
        }

        [RelayCommand]
        public void IgnoreUpdateNotification()
        {
            _isUpdateIgnoredForSession = true;
            PauseNotificationDropdownTimer();
            DismissOrAdvanceNotification();
        }

        [RelayCommand]
        public async Task ApplyOtaUpdateAsync()
        {
            var data = Notification.UpdateData;
            if (data == null || string.IsNullOrWhiteSpace(data.DownloadUrl))
            {
                Log.Warning("[NotchViewModel] ApplyOtaUpdate called but UpdateData is empty");
                return;
            }

            PauseNotificationDropdownTimer();
            IsUpdateDownloading = true;
            UpdateDownloadProgress = 0;
            UpdateDownloadStatusText = $"{LocalizationService.Instance["Update.Downloading"]} 0%";

            var progress = new Progress<double>(percent =>
            {
                UpdateDownloadProgress = percent;
                UpdateDownloadStatusText = $"{LocalizationService.Instance["Update.Downloading"]} {percent:0}%";
            });

            try
            {
                bool ok = await _updateService.DownloadAndApplyUpdateAsync(data, progress);
                if (!ok)
                {
                    UpdateDownloadStatusText = LocalizationService.Instance["Update.CheckFailed"];
                    await Task.Delay(3000);
                    IsUpdateDownloading = false;
                    DismissOrAdvanceNotification();
                }
                else
                {
                    UpdateDownloadStatusText = LocalizationService.Instance["Update.Installing"];
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[NotchViewModel] ApplyOtaUpdate failed");
                UpdateDownloadStatusText = "Error: " + ex.Message;
                await Task.Delay(3000);
                IsUpdateDownloading = false;
                DismissOrAdvanceNotification();
            }
        }



        [RelayCommand]

        private void SnoozeWaterAlarm()

        {

            _waterService.Snooze(2);

            DismissWaterAlarmNotification();

        }



        [RelayCommand]

        private void DrinkWaterFromAlarm()

        {

            _waterService.AddWater(250);

            DismissWaterAlarmNotification();

        }



        public void PlayStartupSoundIfEnabled()

        {

            if (!_settingsService.CurrentSettings.StartupSoundEnabled) return;

            try { _soundNotificationService.PlayStartupSound(); } catch { }

        }



        private void ShowWaterAlarmNotification(string message)

        {

            var app = Application.Current;

            if (app?.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;



            void action()

            {

                CancelPendingExpand();

                Notification.SetNotification("\U0001F4A7", L10n["Notification.WaterReminderTitle"], message, isWaterAlarm: true);

                WidgetHost.TriggerPersistent(WidgetType.Notification);

                UpdateGeometryForState(CurrentState);

                StateAnimationRequested?.Invoke(this, EventArgs.Empty);

                if (IsManualSlimHidden && !IsFullscreenActive && !IsSlimBarPeekActive)
                {
                    VisibilityChanged?.Invoke(this, EventArgs.Empty);
                }



                PetCompanionService.Instance.SetPersistentAlert(MascotState.Drink);



                if (_settingsService.CurrentSettings.WaterSoundEnabled)

                {

                    try { _soundNotificationService.PlayWaterReminder(); } catch { }

                    StartWaterAlarmSoundLoop();

                }

                else

                {

                    _waterAlarmSoundTimer?.Stop();

                }

            }



            if (app.Dispatcher.CheckAccess()) action();

            else app.Dispatcher.InvokeAsync(action);

        }



        private void StartWaterAlarmSoundLoop()

        {

            _waterAlarmSoundTimer ??= new DispatcherTimer(DispatcherPriority.Background)

            {

                Interval = TimeSpan.FromSeconds(15)

            };

            _waterAlarmSoundTimer.Tick -= OnWaterAlarmSoundTick;

            _waterAlarmSoundTimer.Tick += OnWaterAlarmSoundTick;

            _waterAlarmSoundTimer.Start();

        }



        private void OnWaterAlarmSoundTick(object? sender, EventArgs e)

        {

            if (!Notification.IsWaterAlarm || !_waterService.IsAlarmActive)

            {

                _waterAlarmSoundTimer?.Stop();

                return;

            }



            try { _soundNotificationService.PlayWaterReminder(); } catch { }

        }



        private void DismissWaterAlarmNotification()

        {

            var app = Application.Current;

            if (app?.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;



            if (app.Dispatcher.CheckAccess()) DismissWaterAlarmCore();

            else app.Dispatcher.InvokeAsync(DismissWaterAlarmCore);

        }



        private void DismissWaterAlarmCore()

        {

            _waterAlarmSoundTimer?.Stop();

            if (!Notification.IsWaterAlarm) return;



            Notification.IsWaterAlarm = false;

            PetCompanionService.Instance.SetPersistentAlert(null);

            WidgetHost.DismissTransient();

            UpdateGeometryForState(CurrentState);

            StateAnimationRequested?.Invoke(this, EventArgs.Empty);

            if (IsManualSlimHidden && !IsFullscreenActive && !IsSlimBarPeekActive)
            {
                VisibilityChanged?.Invoke(this, EventArgs.Empty);
            }

        }



        public void RefreshBluetoothRadioState()

        {

            _volumeService.RefreshBluetoothRadioState();

        }



        public void TriggerUsbNotification(bool isConnected, string? driveName = null)

        {

            Application.Current?.Dispatcher.Invoke(() =>

            {

                if (Notification.IsWaterAlarm) return;



                string icon = isConnected ? "\U0001F4BE" : "\u23CF\uFE0F";

                string title = isConnected ? L10n["Notification.StorageConnected"] : L10n["Notification.StorageDisconnected"];

                string msg = !string.IsNullOrEmpty(driveName)

                    ? L10n.Get(isConnected ? "Notification.DriveReady" : "Notification.DriveRemoved", driveName)

                    : (isConnected ? L10n["Notification.UsbReady"] : L10n["Notification.UsbRemoved"]);



                int settingSeconds = _settingsService?.CurrentSettings?.NotificationDurationSeconds ?? 3;

                int durationMs = Math.Max(2000, settingSeconds * 1000);

                Notification.SetNotification(icon, title, msg);

                WidgetHost.TriggerTransient(WidgetType.Notification, TimeSpan.FromMilliseconds(durationMs));

                PetCompanionService.Instance.TriggerAlert(MascotState.Notification, TimeSpan.FromMilliseconds(durationMs));

            });

        }

    }

}

