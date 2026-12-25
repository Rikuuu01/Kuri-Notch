using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NotchWin.Models;

namespace NotchWin.Services
{
    public interface ITranslationService
    {
        IReadOnlyList<TranslateLanguageItem> SourceLanguages { get; }
        IReadOnlyList<TranslateLanguageItem> TargetLanguages { get; }

        Task<TranslationResult> TranslateAsync(
            string text,
            string sourceLang,
            string targetLang,
            TranslationTone tone = TranslationTone.Natural,
            string? aiProvider = null,
            string? aiApiKey = null,
            string? aiModel = null,
            CancellationToken cancellationToken = default);
    }
}
