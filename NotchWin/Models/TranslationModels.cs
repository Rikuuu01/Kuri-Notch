namespace NotchWin.Models
{
    public enum TranslationTone
    {
        Natural,
        Formal,
        Casual
    }

    public class TranslateLanguageItem
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ShortCode { get; set; } = string.Empty;

        public override string ToString() => Name;
    }

    public class TranslationResult
    {
        public bool IsSuccess { get; set; }
        public string TranslatedText { get; set; } = string.Empty;
        public string DetectedSourceCode { get; set; } = string.Empty;
        public string DetectedSourceName { get; set; } = string.Empty;
        public string Pronunciation { get; set; } = string.Empty;
        public bool UsedAiEngine { get; set; }
        public string ProviderName { get; set; } = "Instant";
        public string? ErrorMessage { get; set; }
    }
}
