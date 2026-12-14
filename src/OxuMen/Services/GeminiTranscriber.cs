using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace OxuMen.Services;

// Settings from the "Gemini" section of appsettings / user-secrets /
// environment variables (Gemini__ApiKey). Never commit the API key.
public class GeminiOptions
{
    public string ApiKey { get; set; } = string.Empty;

    // gemini-3.5-transcribe is Google's dedicated speech-to-text model.
    // A general model (e.g. gemini-3.5-flash) also works: it is then
    // asked for a verbatim transcript with a text prompt.
    public string Model { get; set; } = "gemini-3.5-transcribe";

    // BCP-47 code of the language the children read in. Empty = auto-detect.
    public string LanguageCode { get; set; } = "az-AZ";

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";
}

public class TranscriptionException : Exception
{
    public TranscriptionException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

public interface ISpeechTranscriber
{
    bool IsConfigured { get; }

    // Returns the plain transcript of the audio.
    Task<string> TranscribeAsync(
        Stream audio,
        long length,
        string mimeType,
        CancellationToken cancellationToken);
}

// Sends a recording to the Gemini API and returns what was said.
// 1. Uploads the audio with the Files API.
// 2. Asks the model for a VERBATIM transcript (mistakes, repeats and
//    false starts are kept - that is what a reading check needs).
// 3. Deletes the uploaded file, so the child's voice is not left at Google.
public class GeminiTranscriber : ISpeechTranscriber
{
    private readonly HttpClient _http;
    private readonly GeminiOptions _options;
    private readonly ILogger<GeminiTranscriber> _logger;

    public GeminiTranscriber(
        HttpClient http,
        IOptions<GeminiOptions> options,
        ILogger<GeminiTranscriber> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

    public async Task<string> TranscribeAsync(
        Stream audio,
        long length,
        string mimeType,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new TranscriptionException(
                "Nitqin mətnə çevrilməsi qurulmayıb: Gemini API açarı yoxdur.");
        }

        var file = await UploadAsync(audio, length, mimeType, cancellationToken);

        try
        {
            await WaitUntilActiveAsync(file, cancellationToken);

            return await GenerateTranscriptAsync(file, cancellationToken);
        }
        finally
        {
            await DeleteFileAsync(file.Name);
        }
    }

    private sealed record UploadedFile(string Name, string Uri, string MimeType, string State);

    private async Task<UploadedFile> UploadAsync(
        Stream audio,
        long length,
        string mimeType,
        CancellationToken cancellationToken)
    {
        // Step 1 of the resumable upload: ask for an upload URL.
        using var start = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_options.BaseUrl}/upload/v1beta/files");

        start.Headers.TryAddWithoutValidation("x-goog-api-key", _options.ApiKey);
        start.Headers.TryAddWithoutValidation("X-Goog-Upload-Protocol", "resumable");
        start.Headers.TryAddWithoutValidation("X-Goog-Upload-Command", "start");
        start.Headers.TryAddWithoutValidation("X-Goog-Upload-Header-Content-Length", length.ToString());
        start.Headers.TryAddWithoutValidation("X-Goog-Upload-Header-Content-Type", mimeType);
        start.Content = new StringContent(
            """{"file":{"display_name":"oxumen-reading"}}""",
            Encoding.UTF8,
            "application/json");

        using var startResponse = await _http.SendAsync(start, cancellationToken);
        await EnsureSuccessAsync(startResponse, "starting the upload", cancellationToken);

        var uploadUrl = startResponse.Headers.TryGetValues("x-goog-upload-url", out var values)
            ? values.FirstOrDefault()
            : null;

        if (string.IsNullOrEmpty(uploadUrl))
        {
            throw new TranscriptionException("Gemini yükləmə ünvanı qaytarmadı.");
        }

        // Step 2: send the bytes and finish the upload.
        using var upload = new HttpRequestMessage(HttpMethod.Post, uploadUrl);
        upload.Headers.TryAddWithoutValidation("X-Goog-Upload-Offset", "0");
        upload.Headers.TryAddWithoutValidation("X-Goog-Upload-Command", "upload, finalize");
        upload.Content = new StreamContent(audio);
        upload.Content.Headers.ContentLength = length;

        using var uploadResponse = await _http.SendAsync(upload, cancellationToken);
        await EnsureSuccessAsync(uploadResponse, "uploading the audio", cancellationToken);

        var json = JsonNode.Parse(
            await uploadResponse.Content.ReadAsStringAsync(cancellationToken));

        var file = json?["file"];
        var name = file?["name"]?.GetValue<string>();
        var uri = file?["uri"]?.GetValue<string>();

        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(uri))
        {
            throw new TranscriptionException("Gemini səs faylını qəbul etmədi.");
        }

        return new UploadedFile(
            name,
            uri,
            file?["mimeType"]?.GetValue<string>() ?? mimeType,
            file?["state"]?.GetValue<string>() ?? "ACTIVE");
    }

    // Audio is usually ready at once; wait a little if it is still processing.
    private async Task WaitUntilActiveAsync(
        UploadedFile file,
        CancellationToken cancellationToken)
    {
        var state = file.State;

        for (var attempt = 0; state == "PROCESSING" && attempt < 20; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{_options.BaseUrl}/v1beta/{file.Name}");

            request.Headers.TryAddWithoutValidation("x-goog-api-key", _options.ApiKey);

            using var response = await _http.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, "checking the upload", cancellationToken);

            var json = JsonNode.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken));

            state = json?["state"]?.GetValue<string>() ?? "ACTIVE";
        }

        if (state != "ACTIVE")
        {
            throw new TranscriptionException(
                $"Gemini səs faylını emal edə bilmədi (vəziyyət: {state}).");
        }
    }

    private async Task<string> GenerateTranscriptAsync(
        UploadedFile file,
        CancellationToken cancellationToken)
    {
        var isTranscribeModel = _options.Model.Contains(
            "transcribe",
            StringComparison.OrdinalIgnoreCase);

        var parts = new JsonArray();

        if (!isTranscribeModel)
        {
            parts.Add(new JsonObject
            {
                ["text"] =
                    "This is a recording of a child reading a text aloud" +
                    (string.IsNullOrWhiteSpace(_options.LanguageCode)
                        ? ""
                        : $" in language {_options.LanguageCode}") +
                    ". Write down exactly the words the child says, " +
                    "verbatim. Keep mispronounced, wrong, repeated and " +
                    "skipped-over words exactly as spoken; do not correct " +
                    "anything and do not add words that were not said. " +
                    "Output only the transcript text."
            });
        }

        parts.Add(new JsonObject
        {
            ["fileData"] = new JsonObject
            {
                ["fileUri"] = file.Uri,
                ["mimeType"] = file.MimeType
            }
        });

        var body = new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject { ["parts"] = parts }
            }
        };

        if (isTranscribeModel)
        {
            // VERBATIM keeps the child's mistakes. No customVocabulary on
            // purpose: hinting the passage's words would make the model
            // "hear" the right word even when the child read it wrong.
            var config = new JsonObject { ["mode"] = "VERBATIM" };

            if (!string.IsNullOrWhiteSpace(_options.LanguageCode))
            {
                config["languageCodes"] = new JsonArray(_options.LanguageCode);
            }

            body["generationConfig"] = new JsonObject
            {
                ["audioTranscriptionConfig"] = config
            };
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_options.BaseUrl}/v1beta/models/{_options.Model}:generateContent");

        request.Headers.TryAddWithoutValidation("x-goog-api-key", _options.ApiKey);
        request.Content = new StringContent(
            body.ToJsonString(),
            Encoding.UTF8,
            "application/json");

        using var response = await _http.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, "transcribing", cancellationToken);

        var json = JsonNode.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken));

        return ReadTranscript(json);
    }

    // The transcript can come back as plain "text" parts, or as
    // "audioTranscription" parts with a text and/or a list of words.
    internal static string ReadTranscript(JsonNode? response)
    {
        var parts = response?["candidates"]?[0]?["content"]?["parts"]?.AsArray();

        if (parts is null)
        {
            var reason = response?["promptFeedback"]?["blockReason"]?.GetValue<string>()
                ?? response?["candidates"]?[0]?["finishReason"]?.GetValue<string>();

            throw new TranscriptionException(
                "Gemini mətn qaytarmadı" + (reason is null ? "." : $" ({reason})."));
        }

        var transcript = new StringBuilder();

        foreach (var part in parts)
        {
            var text = part?["text"]?.GetValue<string>();
            var segment = part?["audioTranscription"];

            if (string.IsNullOrWhiteSpace(text) && segment is not null)
            {
                text = segment["text"]?.GetValue<string>()
                    ?? segment["transcript"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(text) &&
                    segment["words"] is JsonArray words)
                {
                    text = string.Join(' ', words
                        .Select(word => word?["word"]?.GetValue<string>())
                        .Where(word => !string.IsNullOrWhiteSpace(word)));
                }
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                if (transcript.Length > 0)
                {
                    transcript.Append(' ');
                }

                transcript.Append(text.Trim());
            }
        }

        return transcript.ToString();
    }

    private async Task DeleteFileAsync(string name)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Delete,
                $"{_options.BaseUrl}/v1beta/{name}");

            request.Headers.TryAddWithoutValidation("x-goog-api-key", _options.ApiKey);

            using var response = await _http.SendAsync(request);

            if (!response.IsSuccessStatusCode &&
                response.StatusCode != HttpStatusCode.NotFound)
            {
                _logger.LogWarning(
                    "Could not delete Gemini file {File}: {Status}",
                    name,
                    response.StatusCode);
            }
        }
        catch (Exception exception)
        {
            // Not fatal: Gemini removes uploaded files by itself after a while.
            _logger.LogWarning(exception, "Could not delete Gemini file {File}", name);
        }
    }

    // The step names above, for messages shown to the teacher.
    private static string StepName(string step) => step switch
    {
        "starting the upload" => "yükləmə başlayarkən",
        "uploading the audio" => "səs yüklənərkən",
        "checking the upload" => "yükləmə yoxlanarkən",
        "transcribing" => "mətnə çevrilərkən",
        _ => step
    };

    private async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        string step,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var details = await response.Content.ReadAsStringAsync(cancellationToken);

        // The full error goes to the log only; it never contains the key.
        _logger.LogError(
            "Gemini API error while {Step}: {Status} {Details}",
            step,
            (int)response.StatusCode,
            details);

        var message = response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests =>
                "Gemini istifadə limiti dolub. Bir dəqiqə gözləyib yenidən cəhd edin.",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                "Gemini API açarını qəbul etmədi. Gemini:ApiKey ayarını yoxlayın.",
            HttpStatusCode.NotFound when step == "transcribing" =>
                $"Gemini \"{_options.Model}\" modelini tanımır. " +
                "Gemini:Model ayarını yoxlayın.",
            _ => $"Gemini xəta qaytardı: {StepName(step)} ({(int)response.StatusCode})."
        };

        throw new TranscriptionException(message);
    }
}
