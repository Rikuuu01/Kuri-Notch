using System;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NotchWin.ViewModels
{
    public partial class LyricsLineViewModel : ObservableObject
    {
        private static readonly Brush InactiveBrush = CreateFrozenBrush(Color.FromRgb(161, 161, 170));
        private static readonly Brush KaraokeBaseBrush = CreateFrozenBrush(Color.FromRgb(148, 148, 158));

        private double _baseFontSize = 12.0;
        private double _activeFontSize = 14.5;
        private bool _useBold = true;

        public TimeSpan Time { get; set; }
        public TimeSpan? EndTime { get; set; }
        public string Text { get; set; } = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBackgroundText))]
        private string _backgroundText = string.Empty;

        public bool HasBackgroundText => !string.IsNullOrWhiteSpace(BackgroundText);
        public bool IsInterlude { get; set; }
        public System.Collections.Generic.List<NotchWin.Models.SyllableItem> Syllables { get; set; } = new();
        public System.Collections.Generic.List<NotchWin.Models.SyllableItem> BackgroundSyllables { get; set; } = new();
        public bool HasSyllables => Syllables != null && Syllables.Count > 0;
        public bool HasBackgroundSyllables => BackgroundSyllables != null && BackgroundSyllables.Count > 0;

        [ObservableProperty]
        private double _backgroundFontSize = 10.0;

        [ObservableProperty]
        private double _backgroundOpacity = 0.35;

        [ObservableProperty]
        private bool _isActive;

        [ObservableProperty]
        private double _fontSize = 12.0;

        [ObservableProperty]
        private FontWeight _fontWeight = FontWeights.Normal;

        [ObservableProperty]
        private Brush _foregroundBrush = InactiveBrush;

        [ObservableProperty]
        private double _opacity = 0.55;

        [ObservableProperty]
        private double _dot1Opacity = 0.30;

        [ObservableProperty]
        private double _dot2Opacity = 0.30;

        [ObservableProperty]
        private double _dot3Opacity = 0.30;

        [ObservableProperty]
        private double _dot1Scale = 0.88;

        [ObservableProperty]
        private double _dot2Scale = 0.88;

        [ObservableProperty]
        private double _dot3Scale = 0.88;

        [ObservableProperty]
        private double _dot1OffsetY;

        [ObservableProperty]
        private double _dot2OffsetY;

        [ObservableProperty]
        private double _dot3OffsetY;

        public LyricsLineViewModel() { }

        public LyricsLineViewModel(TimeSpan time, string text, bool isInterlude = false)
        {
            Time = time;
            Text = text;
            IsInterlude = isInterlude;
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public void Configure(double baseFontSize, bool useBold)
        {
            _baseFontSize = Math.Clamp(baseFontSize, 10.0, 14.0);
            _activeFontSize = _baseFontSize + 2.5;
            _useBold = useBold;

            // Responsive font sizing for long lyrics to ensure full visibility without truncation
            if (!string.IsNullOrEmpty(Text))
            {
                if (Text.Length > 44)
                {
                    _activeFontSize = Math.Max(10.5, _baseFontSize - 1.0);
                    _baseFontSize = Math.Max(9.5, _baseFontSize - 2.0);
                }
                else if (Text.Length > 34)
                {
                    _activeFontSize = HasBackgroundText
                        ? Math.Max(11.0, _baseFontSize - 0.5)
                        : Math.Max(12.0, _baseFontSize + 0.5);
                    _baseFontSize = Math.Max(10.0, _baseFontSize - 1.0);
                }
            }

            FontSize = IsActive ? _activeFontSize : _baseFontSize;
            FontWeight = IsActive && _useBold ? FontWeights.Bold : FontWeights.Normal;
            BackgroundFontSize = Math.Max(8.5, FontSize - 2.5);
        }

        public void SetActive(bool active, bool karaokeFill = false)
        {
            IsActive = active;
            if (IsInterlude)
            {
                if (!active)
                {
                    Dot1Opacity = 0.28;
                    Dot2Opacity = 0.28;
                    Dot3Opacity = 0.28;
                    Dot1Scale = 0.85;
                    Dot2Scale = 0.85;
                    Dot3Scale = 0.85;
                    Dot1OffsetY = 0.0;
                    Dot2OffsetY = 0.0;
                    Dot3OffsetY = 0.0;
                }
                Opacity = active ? 1.0 : 0.45;
                return;
            }
            if (active)
            {
                FontSize = _activeFontSize;
                FontWeight = _useBold ? FontWeights.Bold : FontWeights.Normal;
                ForegroundBrush = karaokeFill ? KaraokeBaseBrush : Brushes.White;
                Opacity = 1.0;
                BackgroundFontSize = Math.Max(9.5, _activeFontSize - 2.8);
                BackgroundOpacity = 0.72;
            }
            else
            {
                FontSize = _baseFontSize;
                FontWeight = FontWeights.Normal;
                ForegroundBrush = InactiveBrush;
                Opacity = 0.50;
                BackgroundFontSize = Math.Max(8.5, _baseFontSize - 2.0);
                BackgroundOpacity = 0.32;
            }
        }

        public void UpdateCountdown(double remainingSec)
        {
            double p = Math.Clamp(1.0 - (remainingSec / 4.5), 0.0, 1.0);
            ApplyInterludeDotsState(p, Math.Max(0.0, 4.5 - remainingSec));
        }

        public bool UpdateCountdown(TimeSpan currentPos, TimeSpan interludeEnd)
        {
            double totalSec = Math.Max(1.0, (interludeEnd - Time).TotalSeconds);
            double elapsedSec = Math.Max(0.0, (currentPos - Time).TotalSeconds);
            double p = Math.Clamp(elapsedSec / totalSec, 0.0, 1.0);
            return ApplyInterludeDotsState(p, elapsedSec);
        }

        private bool ApplyInterludeDotsState(double progress, double elapsedSec)
        {
            bool changed = false;

            ComputeDotMetrics(progress, elapsedSec, 0, out double o1, out double s1, out double y1);
            ComputeDotMetrics(progress, elapsedSec, 1, out double o2, out double s2, out double y2);
            ComputeDotMetrics(progress, elapsedSec, 2, out double o3, out double s3, out double y3);

            if (Math.Abs(Dot1Opacity - o1) > 0.008) { Dot1Opacity = o1; changed = true; }
            if (Math.Abs(Dot2Opacity - o2) > 0.008) { Dot2Opacity = o2; changed = true; }
            if (Math.Abs(Dot3Opacity - o3) > 0.008) { Dot3Opacity = o3; changed = true; }

            if (Math.Abs(Dot1Scale - s1) > 0.006) { Dot1Scale = s1; changed = true; }
            if (Math.Abs(Dot2Scale - s2) > 0.006) { Dot2Scale = s2; changed = true; }
            if (Math.Abs(Dot3Scale - s3) > 0.006) { Dot3Scale = s3; changed = true; }

            if (Math.Abs(Dot1OffsetY - y1) > 0.02) { Dot1OffsetY = y1; changed = true; }
            if (Math.Abs(Dot2OffsetY - y2) > 0.02) { Dot2OffsetY = y2; changed = true; }
            if (Math.Abs(Dot3OffsetY - y3) > 0.02) { Dot3OffsetY = y3; changed = true; }

            return changed;
        }

        private static void ComputeDotMetrics(double progress, double elapsedSec, int dotIdx, out double opacity, out double scale, out double offsetY)
        {
            double segStart = dotIdx / 3.0;
            double segFill = Math.Clamp((progress - segStart) * 3.0, 0.0, 1.0);
            double wave = 0.5 + 0.5 * Math.Sin((elapsedSec * 2.4) - (dotIdx * 0.9));

            opacity = Math.Clamp(0.30 + 0.68 * Math.Max(segFill, 0.36 * wave * (1.0 - segFill)), 0.25, 1.0);
            scale = 0.86 + 0.22 * Math.Max(segFill * 0.65, wave * (1.0 - 0.35 * segFill));
            offsetY = -1.7 * wave * (1.0 - 0.35 * segFill);
        }
    }
}
