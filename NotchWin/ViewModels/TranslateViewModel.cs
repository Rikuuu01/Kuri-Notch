using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NotchWin.Models;
using NotchWin.Services;

namespace NotchWin.ViewModels
{
    public partial class TranslateViewModel : ObservableObject
    {
        private readonly ITranslationService _translationService;
        private readonly ISettingsService _settingsService;
        private CancellationTokenSource? _debounceCts;
        private bool _isInitializing = true;

        public IReadOnlyList<TranslateLanguageItem> SourceLanguages => _translationService.SourceLanguages;
        public IReadOnlyList<TranslateLanguageItem> TargetLanguages => _translationService.TargetLanguages;

        public IReadOnlyList<TranslationTone> ToneOptions { get; } = new[]
        {
            TranslationTone.Natural,
            TranslationTone.Formal,
            TranslationTone.Casual
        };

        [ObservableProperty]
        private string _sourceText = string.Empty;

        [ObservableProperty]
        private string _translatedText = string.Empty;

        [ObservableProperty]
        private string _detectedLanguageText = string.Empty;

        [ObservableProperty]
        private string _pronunciationText = string.Empty;

        [ObservableProperty]
        private bool _isTranslating;

        [ObservableProperty]
        private string _statusBadgeText = "Instant";

        [ObservableProperty]
        private bool _isAiActive;

        [ObservableProperty]
        private bool _hasResult;

        [ObservableProperty]
        private bool _hasError;

        [ObservableProperty]
        private string _errorText = string.Empty;

        [ObservableProperty]
        private TranslateLanguageItem? _selectedSourceLang;

        [ObservableProperty]
        private TranslateLanguageItem? _selectedTargetLang;

        [ObservableProperty]
        private TranslationTone _selectedTone = TranslationTone.Natural;

        public int CharacterCount => SourceText?.Length ?? 0;

        public TranslateViewModel(ITranslationService translationService, ISettingsService settingsService)
        {
            _translationService = translationService;
            _settingsService = settingsService;

            var s = _settingsService.CurrentSettings;
            SelectedSourceLang = SourceLanguages.FirstOrDefault(l => string.Equals(l.Code, s.TranslateSourceLang, StringComparison.OrdinalIgnoreCase))
                                 ?? SourceLanguages.FirstOrDefault();

            string defaultTarget = string.IsNullOrWhiteSpace(s.TranslateTargetLang)
                ? (string.Equals(s.Language, "id", StringComparison.OrdinalIgnoreCase) ? "en" : "id")
                : s.TranslateTargetLang;
            SelectedTargetLang = TargetLanguages.FirstOrDefault(l => string.Equals(l.Code, defaultTarget, StringComparison.OrdinalIgnoreCase))
                                 ?? TargetLanguages.FirstOrDefault();

            if (Enum.TryParse<TranslationTone>(s.TranslateTone, true, out var parsedTone))
            {
                SelectedTone = parsedTone;
            }

            UpdateEngineBadge();
            _isInitializing = false;
        }

        public void UpdateEngineBadge()
        {
            var s = _settingsService.CurrentSettings;
            bool hasKey = !string.IsNullOrWhiteSpace(s.TranslateAiApiKey);
            IsAiActive = hasKey;
            StatusBadgeText = hasKey ? "AI" : "Auto";
        }

        partial void OnSourceTextChanged(string value)
        {
            OnPropertyChanged(nameof(CharacterCount));
            if (string.IsNullOrWhiteSpace(value))
            {
                _debounceCts?.Cancel();
                TranslatedText = string.Empty;
                DetectedLanguageText = string.Empty;
                PronunciationText = string.Empty;
                HasResult = false;
                HasError = false;
                ErrorText = string.Empty;
                IsTranslating = false;
                return;
            }
            ScheduleDebouncedTranslate();
        }

        partial void OnSelectedSourceLangChanged(TranslateLanguageItem? value)
        {
            if (_isInitializing || value == null) return;
            _settingsService.CurrentSettings.TranslateSourceLang = value.Code;
            _ = _settingsService.SaveAsync(_settingsService.CurrentSettings);
            if (!string.IsNullOrWhiteSpace(SourceText))
            {
                ScheduleDebouncedTranslate(120);
            }
        }

        partial void OnSelectedTargetLangChanged(TranslateLanguageItem? value)
        {
            if (_isInitializing || value == null) return;
            _settingsService.CurrentSettings.TranslateTargetLang = value.Code;
            _ = _settingsService.SaveAsync(_settingsService.CurrentSettings);
            if (!string.IsNullOrWhiteSpace(SourceText))
            {
                ScheduleDebouncedTranslate(120);
            }
        }

        partial void OnSelectedToneChanged(TranslationTone value)
        {
            if (_isInitializing) return;
            _settingsService.CurrentSettings.TranslateTone = value.ToString();
            _ = _settingsService.SaveAsync(_settingsService.CurrentSettings);
            if (!string.IsNullOrWhiteSpace(SourceText))
            {
                ScheduleDebouncedTranslate(120);
            }
        }

        private void ScheduleDebouncedTranslate(int delayMs = 650)
        {
            _debounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;
            var token = cts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delayMs, token);
                    if (!token.IsCancellationRequested)
                    {
                        await ExecuteTranslateAsync(cts);
                    }
                }
                catch (OperationCanceledException) { }
            }, token);
        }

        [RelayCommand]
        public async Task TranslateNow()
        {
            _debounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;
            await ExecuteTranslateAsync(cts);
        }

        [RelayCommand]
        public void SwapLanguages()
        {
            if (SelectedTargetLang == null) return;

            string currentSourceCode = SelectedSourceLang?.Code ?? "auto";
            string currentTargetCode = SelectedTargetLang.Code;

            string nextTargetCode = currentSourceCode == "auto"
                ? (string.Equals(currentTargetCode, "id", StringComparison.OrdinalIgnoreCase) ? "en" : "id")
                : currentSourceCode;

            _isInitializing = true;
            SelectedSourceLang = SourceLanguages.FirstOrDefault(l => string.Equals(l.Code, currentTargetCode, StringComparison.OrdinalIgnoreCase))
                                 ?? SourceLanguages.FirstOrDefault();
            SelectedTargetLang = TargetLanguages.FirstOrDefault(l => string.Equals(l.Code, nextTargetCode, StringComparison.OrdinalIgnoreCase))
                                 ?? TargetLanguages.FirstOrDefault();
            _isInitializing = false;

            if (SelectedSourceLang != null) _settingsService.CurrentSettings.TranslateSourceLang = SelectedSourceLang.Code;
            if (SelectedTargetLang != null) _settingsService.CurrentSettings.TranslateTargetLang = SelectedTargetLang.Code;
            _ = _settingsService.SaveAsync(_settingsService.CurrentSettings);

            if (!string.IsNullOrWhiteSpace(TranslatedText))
            {
                SourceText = TranslatedText;
            }
            else if (!string.IsNullOrWhiteSpace(SourceText))
            {
                ScheduleDebouncedTranslate(80);
            }
        }

        [RelayCommand]
        public void PasteAndTranslate()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(clip))
                    {
                        SourceText = clip.Trim();
                        _ = TranslateNow();
                    }
                }
            }
            catch { }
        }

        [RelayCommand]
        public void CopyResult()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(TranslatedText))
                {
                    Clipboard.SetText(TranslatedText);
                }
            }
            catch { }
        }

        [RelayCommand]
        public void ClearText()
        {
            _debounceCts?.Cancel();
            SourceText = string.Empty;
            TranslatedText = string.Empty;
            DetectedLanguageText = string.Empty;
            PronunciationText = string.Empty;
            HasResult = false;
            HasError = false;
            ErrorText = string.Empty;
        }

        private async Task ExecuteTranslateAsync(CancellationTokenSource requestCts)
        {
            var token = requestCts.Token;
            string input = SourceText;
            if (string.IsNullOrWhiteSpace(input)) return;

            string src = SelectedSourceLang?.Code ?? "auto";
            string tgt = SelectedTargetLang?.Code ?? "id";
            var s = _settingsService.CurrentSettings;

            Application.Current?.Dispatcher?.Invoke(() =>
            {
                if (!ReferenceEquals(requestCts, _debounceCts)) return;
                IsTranslating = true;
                HasError = false;
                ErrorText = string.Empty;
            });

            try
            {
                var res = await _translationService.TranslateAsync(
                    input,
                    src,
                    tgt,
                    SelectedTone,
                    s.TranslateAiProvider,
                    s.TranslateAiApiKey,
                    s.TranslateAiModel,
                    token);

                if (token.IsCancellationRequested) return;

                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    if (!ReferenceEquals(requestCts, _debounceCts)) return;
                    IsTranslating = false;
                    if (res.IsSuccess)
                    {
                        TranslatedText = res.TranslatedText;
                        DetectedLanguageText = string.IsNullOrWhiteSpace(res.DetectedSourceName)
                            ? string.Empty
                            : res.DetectedSourceName;
                        PronunciationText = res.Pronunciation;
                        HasResult = !string.IsNullOrWhiteSpace(res.TranslatedText);
                        IsAiActive = res.UsedAiEngine;
                        StatusBadgeText = res.ProviderName;
                    }
                    else
                    {
                        HasResult = false;
                        TranslatedText = string.Empty;
                        DetectedLanguageText = string.Empty;
                        PronunciationText = string.Empty;
                        HasError = true;
                        ErrorText = res.ErrorMessage ?? "Translation error";
                    }
                });
            }
            catch (OperationCanceledException)
            {
                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    if (ReferenceEquals(requestCts, _debounceCts))
                    {
                        IsTranslating = false;
                    }
                });
            }
        }
    }
}
