using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotchWin.Models;
using NotchWin.Services;

namespace NotchWin.Controls
{
    public partial class MochiPetControl : UserControl
    {
        private readonly PetCompanionService _pet = PetCompanionService.Instance;

        private bool _isPressed;
        private FrameworkElement? _activePetControl;
        private PetStyle? _materializedStyle;

        public MochiPetControl()
        {
            InitializeComponent();

            // Subscribe ke perubahan gaya/aktivasi maskot; instance kontrol visual hanya dibuat saat terlihat
            _pet.StyleChanged += Pet_StyleChanged;
            _pet.EnabledChanged += Pet_EnabledChanged;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnIsVisibleChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _pet.StyleChanged -= Pet_StyleChanged;
            _pet.StyleChanged += Pet_StyleChanged;
            _pet.EnabledChanged -= Pet_EnabledChanged;
            _pet.EnabledChanged += Pet_EnabledChanged;

            if (IsVisible)
            {
                UpdateStyleVisibility();
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // Jangan unsubscribe _pet.StyleChanged di sini karena control ini menetap di NotchWindow.
            // Saat ExpandedContentGrid collapse, WPF memanggil Unloaded pada child.
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                _pet.StyleChanged -= Pet_StyleChanged;
                _pet.StyleChanged += Pet_StyleChanged;
                _pet.EnabledChanged -= Pet_EnabledChanged;
                _pet.EnabledChanged += Pet_EnabledChanged;
                UpdateStyleVisibility();
            }
        }

        private void Pet_StyleChanged(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(UpdateStyleVisibility);
        }

        private void Pet_EnabledChanged(object? sender, bool isEnabled)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!isEnabled)
                {
                    ClearActivePetControl();
                }
                else if (IsVisible)
                {
                    UpdateStyleVisibility();
                }
            });
        }

        public void UpdateStyleVisibility()
        {
            if (ActivePetHost == null)
            {
                return;
            }

            if (!_pet.IsEnabled)
            {
                ClearActivePetControl();
                return;
            }

            PetStyle targetStyle = _pet.Style;
            if (!IsVisible)
            {
                // Jangan bangun control baru saat slot tersembunyi; hapus jika gaya lama sudah usang
                if (_materializedStyle.HasValue && _materializedStyle.Value != targetStyle)
                {
                    ClearActivePetControl();
                }
                return;
            }

            EnsureActivePetControl(targetStyle);
        }

        private void EnsureActivePetControl(PetStyle style)
        {
            if (ActivePetHost == null) return;
            if (_activePetControl != null && _materializedStyle == style) return;

            _activePetControl = style switch
            {
                PetStyle.AstroMascot => new AstroMascotControl
                {
                    Width = 28,
                    Height = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                PetStyle.EggMascot => new EggMascotControl
                {
                    Width = 28,
                    Height = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                PetStyle.NotchEyes => new NotchEyesControl
                {
                    IsCompact = true,
                    Width = 28,
                    Height = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                _ => new MascotControl
                {
                    Width = 28,
                    Height = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            _materializedStyle = style;
            ActivePetHost.Content = _activePetControl;
        }

        private void ClearActivePetControl()
        {
            if (ActivePetHost != null)
            {
                ActivePetHost.Content = null;
            }
            _activePetControl = null;
            _materializedStyle = null;
        }

        /// <summary>Sapaan startup untuk gaya aktif; gaya tanpa animasi khusus memakai reaksi Happy.</summary>
        public void PlayWelcome(TimeSpan? duration = null)
        {
            if (_pet.IsEnabled)
            {
                EnsureActivePetControl(_pet.Style);
            }
            var d = duration ?? TimeSpan.FromSeconds(3.4);
            _pet.TriggerAlert(MascotState.Welcome, d);
        }

        /// <summary>Hentikan sapaan startup dan bebaskan visual tree overlay sapaan.</summary>
        public void HideGreeting()
        {
            _pet.ClearAlert();
            ClearActivePetControl();
        }

        private void Control_MouseEnter(object sender, MouseEventArgs e)
        {
            _pet.TriggerHappy(true);
            if (!_isPressed)
            {
                AnimateScale(1.05, 1.05, 160);
            }
        }

        private void Control_MouseLeave(object sender, MouseEventArgs e)
        {
            _isPressed = false;
            _pet.TriggerHappy(false);
            AnimateScale(1.0, 1.0, 200);
        }

        private void Control_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isPressed = true;
            _pet.TriggerPoke();

            // Tactile Squash on press
            AnimateScale(1.10, 0.90, 80);
            e.Handled = true;
        }

        private void Control_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPressed)
            {
                _isPressed = false;
                // Elastic bounce on release
                AnimateBounce(1.0, 260);
                e.Handled = true;
            }
        }

        private void AnimateScale(double targetX, double targetY, double durationMs)
        {
            var animX = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var animY = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            SquashScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            SquashScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }

        private void AnimateBounce(double targetScale, double durationMs)
        {
            var animX = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(durationMs)
            };
            animX.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs * 0.4)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            animX.KeyFrames.Add(new EasingDoubleKeyFrame(targetScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs)), new CubicEase { EasingMode = EasingMode.EaseInOut }));

            var animY = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(durationMs)
            };
            animY.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs * 0.4)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            animY.KeyFrames.Add(new EasingDoubleKeyFrame(targetScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs)), new CubicEase { EasingMode = EasingMode.EaseInOut }));

            SquashScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            SquashScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }
    }
}
