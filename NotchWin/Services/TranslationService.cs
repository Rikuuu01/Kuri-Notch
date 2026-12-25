using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NotchWin.Models;
using Serilog;

namespace NotchWin.Services
{
    public class TranslationService : ITranslationService
    {
        private readonly HttpClient _httpClient;
        private readonly ConcurrentDictionary<string, TranslationResult> _cache = new();
        private readonly ConcurrentDictionary<string, DateTime> _endpointCooldowns = new(StringComparer.Ordinal);

        private sealed record FreeEndpointSpec(string Key, string Url, bool IsClients5);

        private static readonly FreeEndpointSpec[] _freeEndpoints =
        {
            new("google-dict-chrome-ex", "https://translate.googleapis.com/translate_a/single?client=dict-chrome-ex&dt=t&dt=rm", false),
            new("clients5-dict-chrome-ex", "https://clients5.google.com/translate_a/t?client=dict-chrome-ex", true),
            new("google-at", "https://translate.googleapis.com/translate_a/single?client=at&dt=t&dt=rm", false),
            new("googlecom-dict-chrome-ex", "https://translate.google.com/translate_a/single?client=dict-chrome-ex&dt=t&dt=rm", false),
            new("google-gtx", "https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&dt=rm", false)
        };

        private static readonly TranslateLanguageItem[] _baseLanguages =
        {
            new() { Code = "id", Name = "Indonesian", ShortCode = "ID" },
            new() { Code = "en", Name = "English", ShortCode = "EN" },
            new() { Code = "ja", Name = "Japanese", ShortCode = "JA" },
            new() { Code = "ko", Name = "Korean", ShortCode = "KO" },
            new() { Code = "zh-CN", Name = "Chinese", ShortCode = "ZH" },
            new() { Code = "ar", Name = "Arabic", ShortCode = "AR" },
            new() { Code = "ms", Name = "Malay", ShortCode = "MS" },
            new() { Code = "es", Name = "Spanish", ShortCode = "ES" },
            new() { Code = "fr", Name = "French", ShortCode = "FR" },
            new() { Code = "de", Name = "German", ShortCode = "DE" },
            new() { Code = "pt", Name = "Portuguese", ShortCode = "PT" },
            new() { Code = "ru", Name = "Russian", ShortCode = "RU" },
            new() { Code = "th", Name = "Thai", ShortCode = "TH" },
            new() { Code = "vi", Name = "Vietnamese", ShortCode = "VI" },
            new() { Code = "hi", Name = "Hindi", ShortCode = "HI" }
        };

        public IReadOnlyList<TranslateLanguageItem> SourceLanguages { get; }
        public IReadOnlyList<TranslateLanguageItem> TargetLanguages => _baseLanguages;

        public TranslationService()
        {
            _httpClient = new HttpClient(SharedHttpClient.Handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");

            var srcList = new List<TranslateLanguageItem>
            {
                new() { Code = "auto", Name = "Auto Detect", ShortCode = "AUTO" }
            };
            srcList.AddRange(_baseLanguages);
            SourceLanguages = srcList;
        }

        public async Task<TranslationResult> TranslateAsync(
            string text,
            string sourceLang,
            string targetLang,
            TranslationTone tone = TranslationTone.Natural,
            string? aiProvider = null,
            string? aiApiKey = null,
            string? aiModel = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new TranslationResult { IsSuccess = true, TranslatedText = string.Empty };
            }

            string trimmed = text.Trim();
            string sl = string.IsNullOrWhiteSpace(sourceLang) ? "auto" : sourceLang.Trim();
            string tl = string.IsNullOrWhiteSpace(targetLang) ? "id" : targetLang.Trim();

            bool hasAiKey = !string.IsNullOrWhiteSpace(aiApiKey);
            string cacheKey = $"{sl}|{tl}|{tone}|{(hasAiKey ? aiProvider : "free")}|{trimmed}";
            if (_cache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            if (hasAiKey)
            {
                var aiResult = await TryTranslateWithAiAsync(trimmed, sl, tl, tone, aiProvider ?? "Gemini", aiApiKey!.Trim(), aiModel, cancellationToken);
                if (aiResult != null && aiResult.IsSuccess)
                {
                    CacheResult(cacheKey, aiResult);
                    return aiResult;
                }
            }

            var freeResult = await TranslateWithFallbacksAsync(trimmed, sl, tl, cancellationToken);
            if (freeResult.IsSuccess)
            {
                CacheResult(cacheKey, freeResult);
            }
            return freeResult;
        }

        private void CacheResult(string key, TranslationResult result)
        {
            if (_cache.Count > 60)
            {
                _cache.Clear();
            }
            _cache[key] = result;
        }

        private async Task<TranslationResult> TranslateWithFallbacksAsync(string text, string sourceLang, string targetLang, CancellationToken ct)
        {
            bool sawRateLimit = false;
            bool sawNetworkOrTimeout = false;
            HttpStatusCode? lastHttpError = null;
            DateTime now = DateTime.UtcNow;

            var orderedEndpoints = _freeEndpoints
                .OrderBy(spec => _endpointCooldowns.TryGetValue(spec.Key, out var until) && until > now ? 1 : 0);

            foreach (var spec in orderedEndpoints)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    string json = await SendGoogleTranslateRequestAsync(spec, text, sourceLang, targetLang, ct);
                    var result = spec.IsClients5
                        ? ParseClients5Response(json, sourceLang)
                        : ParseGoogleSingleResponse(json);

                    if (!string.IsNullOrWhiteSpace(result.TranslatedText))
                    {
                        _endpointCooldowns.TryRemove(spec.Key, out _);
                        return result;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException ex)
                {
                    sawNetworkOrTimeout = true;
                    Log.Warning(ex, "TranslationService endpoint {Endpoint} timed out", spec.Key);
                }
                catch (HttpRequestException ex)
                {
                    lastHttpError = ex.StatusCode;
                    if (ex.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        sawRateLimit = true;
                        _endpointCooldowns[spec.Key] = DateTime.UtcNow.AddMinutes(3);
                    }
                    else if (ex.StatusCode == null)
                    {
                        sawNetworkOrTimeout = true;
                    }

                    Log.Warning(ex, "TranslationService endpoint {Endpoint} failed (HTTP {Status})", spec.Key, ex.StatusCode);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "TranslationService endpoint {Endpoint} failed", spec.Key);
                }
            }

            if (!string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(sourceLang, targetLang, StringComparison.OrdinalIgnoreCase) &&
                text.Length <= 500)
            {
                var myMemoryResult = await TryTranslateWithMyMemoryAsync(text, sourceLang, targetLang, ct);
                if (myMemoryResult != null)
                {
                    return myMemoryResult;
                }
            }

            string errorMessage = sawRateLimit && !sawNetworkOrTimeout
                ? "Translation server rate limited (429). Please try again shortly."
                : lastHttpError.HasValue && !sawNetworkOrTimeout
                    ? $"Translation service unavailable (HTTP {(int)lastHttpError.Value})."
                    : "Translation failed. Check internet connection.";

            return new TranslationResult
            {
                IsSuccess = false,
                ErrorMessage = errorMessage
            };
        }

        private async Task<string> SendGoogleTranslateRequestAsync(
            FreeEndpointSpec spec,
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken ct)
        {
            if (text.Length > 1200)
            {
                using var form = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("sl", sourceLang),
                    new KeyValuePair<string, string>("tl", targetLang),
                    new KeyValuePair<string, string>("q", text)
                });
                using var response = await _httpClient.PostAsync(spec.Url, form, ct);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(ct);
            }

            string url = $"{spec.Url}&sl={Uri.EscapeDataString(sourceLang)}&tl={Uri.EscapeDataString(targetLang)}&q={Uri.EscapeDataString(text)}";
            using var getResponse = await _httpClient.GetAsync(url, ct);
            getResponse.EnsureSuccessStatusCode();
            return await getResponse.Content.ReadAsStringAsync(ct);
        }

        private TranslationResult ParseGoogleSingleResponse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var translatedBuilder = new StringBuilder();
            var pronBuilder = new StringBuilder();

            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array)
            {
                foreach (var segment in root[0].EnumerateArray())
                {
                    if (segment.ValueKind != JsonValueKind.Array) continue;
                    if (segment.GetArrayLength() > 0 && segment[0].ValueKind == JsonValueKind.String)
                    {
                        translatedBuilder.Append(segment[0].GetString());
                    }

                    string? p = null;
                    if (segment.GetArrayLength() > 2 && segment[2].ValueKind == JsonValueKind.String)
                    {
                        p = segment[2].GetString();
                    }
                    else if (segment.GetArrayLength() > 3 && segment[3].ValueKind == JsonValueKind.String)
                    {
                        p = segment[3].GetString();
                    }

                    if (!string.IsNullOrWhiteSpace(p))
                    {
                        if (pronBuilder.Length > 0) pronBuilder.Append(' ');
                        pronBuilder.Append(p);
                    }
                }
            }

            string detectedCode = string.Empty;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
            {
                detectedCode = root[2].GetString() ?? string.Empty;
            }

            return new TranslationResult
            {
                IsSuccess = true,
                TranslatedText = translatedBuilder.ToString().Trim(),
                DetectedSourceCode = detectedCode,
                DetectedSourceName = ResolveLanguageName(detectedCode),
                Pronunciation = pronBuilder.ToString().Trim(),
                UsedAiEngine = false,
                ProviderName = "Instant"
            };
        }

        private TranslationResult ParseClients5Response(string json, string sourceLang)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var translatedBuilder = new StringBuilder();
            string detectedCode = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : sourceLang;

            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        translatedBuilder.Append(item.GetString());
                    }
                    else if (item.ValueKind == JsonValueKind.Array)
                    {
                        if (item.GetArrayLength() > 0 && item[0].ValueKind == JsonValueKind.String)
                        {
                            translatedBuilder.Append(item[0].GetString());
                        }
                        if (string.IsNullOrEmpty(detectedCode) && item.GetArrayLength() > 1 && item[1].ValueKind == JsonValueKind.String)
                        {
                            detectedCode = item[1].GetString() ?? string.Empty;
                        }
                    }
                }
            }

            return new TranslationResult
            {
                IsSuccess = true,
                TranslatedText = translatedBuilder.ToString().Trim(),
                DetectedSourceCode = detectedCode,
                DetectedSourceName = ResolveLanguageName(detectedCode),
                UsedAiEngine = false,
                ProviderName = "Instant"
            };
        }

        private async Task<TranslationResult?> TryTranslateWithMyMemoryAsync(string text, string sourceLang, string targetLang, CancellationToken ct)
        {
            try
            {
                string pair = $"{sourceLang}|{targetLang}";
                string url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={Uri.EscapeDataString(pair)}";
                using var response = await _httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode) return null;

                string json = await response.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("responseStatus", out var statusProp))
                {
                    int status = statusProp.ValueKind == JsonValueKind.Number
                        ? statusProp.GetInt32()
                        : int.TryParse(statusProp.GetString(), out var parsedStatus) ? parsedStatus : 0;
                    if (status != 200) return null;
                }

                if (root.TryGetProperty("responseData", out var dataProp) &&
                    dataProp.TryGetProperty("translatedText", out var textProp))
                {
                    string translated = textProp.GetString()?.Trim() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(translated))
                    {
                        return new TranslationResult
                        {
                            IsSuccess = true,
                            TranslatedText = translated,
                            DetectedSourceCode = sourceLang,
                            DetectedSourceName = ResolveLanguageName(sourceLang),
                            UsedAiEngine = false,
                            ProviderName = "MyMemory"
                        };
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "TranslationService MyMemory fallback failed");
            }

            return null;
        }

        private async Task<TranslationResult?> TryTranslateWithAiAsync(
            string text,
            string sourceLang,
            string targetLang,
            TranslationTone tone,
            string provider,
            string apiKey,
            string? model,
            CancellationToken ct)
        {
            try
            {
                string targetName = ResolveLanguageName(targetLang);
                string sourceHint = sourceLang == "auto" ? "auto-detected source language" : ResolveLanguageName(sourceLang);
                string toneInstruction = tone switch
                {
                    TranslationTone.Formal => "formal, polite, and professional",
                    TranslationTone.Casual => "casual, friendly, and conversational",
                    _ => "natural, accurate, and fluent"
                };

                string prompt = $"Translate the following text from {sourceHint} to {targetName} using a {toneInstruction} tone. " +
                                $"Return ONLY valid JSON with keys \"translated_text\" (string) and \"detected_language\" (string, e.g. \"English\").\n\nText:\n{text}";

                string rawText;
                if (string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
                {
                    string useModel = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model;
                    var payload = new
                    {
                        model = useModel,
                        temperature = 0.2,
                        messages = new[]
                        {
                            new { role = "system", content = "You are a precise translator. Output strictly JSON." },
                            new { role = "user", content = prompt }
                        }
                    };
                    using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                    using var resp = await _httpClient.SendAsync(req, ct);
                    if (!resp.IsSuccessStatusCode) return null;
                    string body = await resp.Content.ReadAsStringAsync(ct);
                    using var doc = JsonDocument.Parse(body);
                    rawText = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
                }
                else
                {
                    string useModel = string.IsNullOrWhiteSpace(model) ? "gemini-2.5-flash" : model;
                    string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(useModel)}:generateContent?key={Uri.EscapeDataString(apiKey)}";
                    var payload = new
                    {
                        contents = new[]
                        {
                            new { parts = new[] { new { text = prompt } } }
                        },
                        generationConfig = new { temperature = 0.2 }
                    };
                    using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                    using var resp = await _httpClient.PostAsync(url, content, ct);
                    if (!resp.IsSuccessStatusCode) return null;
                    string body = await resp.Content.ReadAsStringAsync(ct);
                    using var doc = JsonDocument.Parse(body);
                    rawText = doc.RootElement
                        .GetProperty("candidates")[0]
                        .GetProperty("content")
                        .GetProperty("parts")[0]
                        .GetProperty("text")
                        .GetString() ?? string.Empty;
                }

                string cleaned = rawText.Trim();
                if (cleaned.StartsWith("```"))
                {
                    int firstNl = cleaned.IndexOf('\n');
                    int lastFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
                    if (firstNl >= 0 && lastFence > firstNl)
                    {
                        cleaned = cleaned.Substring(firstNl + 1, lastFence - firstNl - 1).Trim();
                    }
                }

                using var parsed = JsonDocument.Parse(cleaned);
                string translated = parsed.RootElement.TryGetProperty("translated_text", out var tProp)
                    ? (tProp.GetString() ?? string.Empty)
                    : cleaned;
                string detected = parsed.RootElement.TryGetProperty("detected_language", out var dProp)
                    ? (dProp.GetString() ?? string.Empty)
                    : string.Empty;

                return new TranslationResult
                {
                    IsSuccess = !string.IsNullOrWhiteSpace(translated),
                    TranslatedText = translated.Trim(),
                    DetectedSourceName = detected,
                    UsedAiEngine = true,
                    ProviderName = "AI"
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "AI Translate fallback to GTX");
                return null;
            }
        }

        private string ResolveLanguageName(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return string.Empty;
            var match = _baseLanguages.FirstOrDefault(l =>
                string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase) ||
                code.StartsWith(l.Code + "-", StringComparison.OrdinalIgnoreCase));
            return match?.Name ?? code.ToUpperInvariant();
        }
    }
}
