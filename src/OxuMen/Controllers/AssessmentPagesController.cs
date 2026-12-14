using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OxuMen.Models;
using OxuMen.Repositories;
using Microsoft.AspNetCore.RateLimiting;
using OxuMen.Security;
using OxuMen.Services;
using OxuMen.ViewModels;

namespace OxuMen.Controllers;

// Teachers and admins, limited to the teacher's own classes.
// Students use MyController.
[Authorize(Roles = AppRoles.TeacherOrAdmin)]
public class AssessmentPagesController : Controller
{
    private readonly IStudentRepository _students;
    private readonly IReadingAssessmentRepository _assessments;
    private readonly IGroupTaskRepository _tasks;
    private readonly IClassAccess _classAccess;
    private readonly ISpeechTranscriber _transcriber;
    private readonly AssessmentOverviewService _overview;
    private readonly ILogger<AssessmentPagesController> _logger;

    // Gemini accepts much longer audio; a few minutes of reading is
    // well under this.
    private const long MaxAudioBytes = 25 * 1024 * 1024;

    public AssessmentPagesController(
        IStudentRepository students,
        IReadingAssessmentRepository assessments,
        IGroupTaskRepository tasks,
        IClassAccess classAccess,
        ISpeechTranscriber transcriber,
        AssessmentOverviewService overview,
        ILogger<AssessmentPagesController> logger)
    {
        _students = students;
        _assessments = assessments;
        _tasks = tasks;
        _classAccess = classAccess;
        _transcriber = transcriber;
        _overview = overview;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? studentId)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest("Yanlış şagird ID-si.");
        }

        if (!studentId.HasValue)
        {
            return View("Overview", await _overview.BuildAsync());
        }

        var student = await _students.GetByIdAsync(studentId.Value);

        if (student is null || !await _classAccess.CanAccessStudentAsync(student))
        {
            return NotFound("Şagird tapılmadı.");
        }

        var model = new AssessmentPageViewModel
        {
            Student = student,
            Assessments = await _assessments.GetForStudentAsync(student.Id)
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid studentId, Guid? taskId)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest("Yanlış şagird və ya tapşırıq ID-si.");
        }

        if (!taskId.HasValue)
        {
            // "Add Assessment" on a student's page: open the task that is
            // waiting for this student's result, or the Assessments page
            // when there are several or none.
            var pupil = await _students.GetByIdAsync(studentId);

            if (pupil is null || !await _classAccess.CanAccessStudentAsync(pupil))
            {
                return NotFound("Şagird tapılmadı.");
            }

            var pending = await _overview.GetPendingTasksAsync(pupil);

            if (pending.Count == 1)
            {
                return RedirectToAction(
                    nameof(Create),
                    new { studentId, taskId = pending[0].Id });
            }

            TempData["SuccessMessage"] = pending.Count == 0
                ? $"{pupil.FirstName} {pupil.LastName} üçün nəticə gözləyən tapşırıq yoxdur. " +
                  "Əvvəlcə sinfə tapşırıq verin."
                : $"{pupil.FirstName} {pupil.LastName} üçün bir neçə tapşırıq nəticə gözləyir. " +
                  "Aşağıdan birini seçin.";

            return RedirectToAction(nameof(Index));
        }

        var task = await _tasks.GetByIdAsync(taskId.Value);

        if (task is null ||
            !task.StudentIds.Contains(studentId) ||
            !await _classAccess.CanAccessGroupAsync(task.ClassGroup))
        {
            return NotFound("Şagird bu tapşırığa təyin edilməyib.");
        }

        var student = await _students.GetByIdAsync(studentId);

        if (student is null)
        {
            return NotFound("Şagird tapılmadı.");
        }

        var assessments = await _assessments.GetForStudentAsync(studentId);

        var existing = assessments.FirstOrDefault(
            assessment => assessment.GroupTaskId == task.Id);

        if (existing is not null)
        {
            return RedirectToAction(
                nameof(Details),
                new { id = existing.Id });
        }

        var model = new AssessmentPageViewModel
        {
            Student = student,
            GroupTaskId = task.Id,
            Input = new ReadingAssessmentRequest
            {
                StudentId = studentId,
                Kind = task.Kind,
                TextReference = task.TextReference,
                TextVersion = task.TextVersion,
                AssessedAtUtc = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(4)) // Bakı vaxtı
            }
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        Guid studentId,
        Guid taskId,
        [Bind(Prefix = "Input")] ReadingAssessmentRequest request)
    {
        var task = await _tasks.GetByIdAsync(taskId);

        if (task is null ||
            !task.StudentIds.Contains(studentId) ||
            !await _classAccess.CanAccessGroupAsync(task.ClassGroup))
        {
            return NotFound("Şagird bu tapşırığa təyin edilməyib.");
        }

        var student = await _students.GetByIdAsync(studentId);

        if (student is null)
        {
            return NotFound("Şagird tapılmadı.");
        }

        if (request.StudentId != studentId)
        {
            return BadRequest("Şagird ID-ləri uyğun gəlmir.");
        }

        request.Kind = task.Kind;
        request.TextReference = task.TextReference;
        request.TextVersion = task.TextVersion;

        ModelState.Remove("Input.Kind");
        ModelState.Remove("Input.TextReference");
        ModelState.Remove("Input.TextVersion");

        if (!ModelState.IsValid)
        {
            return View(new AssessmentPageViewModel
            {
                Student = student,
                GroupTaskId = task.Id,
                Input = request
            });
        }

        var assessment = new ReadingAssessment
        {
            GroupTaskId = task.Id,
            StudentId = studentId,
            Kind = task.Kind,
            TextReference = task.TextReference,
            TextVersion = task.TextVersion,
            AssessedAtUtc = request.AssessedAtUtc!.Value.ToUniversalTime(),
            TotalWordsRead = request.TotalWordsRead,
            CorrectWordsRead = request.CorrectWordsRead,
            DurationSeconds = request.DurationSeconds,
            ComprehensionCorrectAnswers =
                request.ComprehensionCorrectAnswers,
            ComprehensionTotalQuestions =
                request.ComprehensionTotalQuestions,
            Notes = string.IsNullOrWhiteSpace(request.Notes)
                ? null
                : request.Notes.Trim()
        };

        try
        {
            await _assessments.CreateAsync(assessment);

            TempData["SuccessMessage"] =
                "Şagirdin nəticəsi uğurla yadda saxlanıldı.";
        }
        catch (InvalidOperationException)
        {
            var assessments =
                await _assessments.GetForStudentAsync(studentId);

            if (!assessments.Any(item => item.GroupTaskId == task.Id))
            {
                throw;
            }

            TempData["SuccessMessage"] =
                "Bu şagird üçün nəticə artıq qeyd edilib.";
        }

        return RedirectToAction(
            "Details",
            "GroupTasks",
            new { id = task.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest("Yanlış nəticə ID-si.");
        }

        var assessment = await _assessments.GetByIdAsync(id);

        if (assessment is null)
        {
            return NotFound("Nəticə tapılmadı.");
        }

        var student = await _students.GetByIdAsync(assessment.StudentId);

        if (student is null)
        {
            return NotFound("Şagird tapılmadı.");
        }

        // Visible if the student is in one of the teacher's classes now,
        // or the result was recorded for a task in one of them.
        var canSee = await _classAccess.CanAccessStudentAsync(student);

        if (!canSee && assessment.GroupTaskId.HasValue)
        {
            var task = await _tasks.GetByIdAsync(assessment.GroupTaskId.Value);

            canSee = task is not null &&
                     await _classAccess.CanAccessGroupAsync(task.ClassGroup);
        }

        if (!canSee)
        {
            return NotFound("Nəticə tapılmadı.");
        }

        return View(new AssessmentPageViewModel
        {
            Student = student,
            GroupTaskId = assessment.GroupTaskId,
            Assessment = assessment
        });
    }

    // The recording of a child reading, sent from the Record Results page.
    // Gemini turns it into text; if the teacher pasted the passage, the
    // words are compared to fill in Total and Correct words. Nothing is
    // saved here: the teacher checks the numbers and saves the form.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("transcribe")]
    [RequestSizeLimit(MaxAudioBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxAudioBytes + 1024 * 1024)]
    public async Task<IActionResult> Transcribe(
        Guid studentId,
        Guid taskId,
        IFormFile? audio,
        string? passage,
        CancellationToken cancellationToken)
    {
        var task = await _tasks.GetByIdAsync(taskId);

        if (task is null ||
            !task.StudentIds.Contains(studentId) ||
            !await _classAccess.CanAccessGroupAsync(task.ClassGroup))
        {
            return NotFound(new { message = "Şagird bu tapşırığa təyin edilməyib." });
        }

        if (!_transcriber.IsConfigured)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { message = "Nitqin mətnə çevrilməsi hələ qurulmayıb: administratordan " + "Gemini API açarını əlavə etməsini xahiş edin." });
        }

        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new { message = "Səs yazısı alınmadı." });
        }

        if (audio.Length > MaxAudioBytes)
        {
            return BadRequest(new { message = "Səs yazısı çox uzundur." });
        }

        var mimeType = AudioMimeType(audio.ContentType);

        if (mimeType is null)
        {
            return BadRequest(new { message = "Bu səs formatı dəstəklənmir." });
        }

        if (passage is { Length: > 20000 })
        {
            return BadRequest(new { message = "Oxu mətni çox uzundur." });
        }

        string transcript;

        try
        {
            await using var stream = audio.OpenReadStream();

            transcript = await _transcriber.TranscribeAsync(
                stream,
                audio.Length,
                mimeType,
                cancellationToken);
        }
        catch (TranscriptionException exception)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = exception.Message });
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException &&
            !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "Could not reach the Gemini API.");

            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = "Gemini ilə əlaqə qurulmadı. İnternet bağlantısını " + "yoxlayıb yenidən cəhd edin." });
        }

        var score = ReadingScorer.Score(transcript, passage);

        return Ok(new
        {
            transcript,
            spokenWordCount = score.SpokenWordCount,
            totalWordsRead = score.TotalWordsRead,
            correctWordsRead = score.CorrectWordsRead,
            words = score.Words.Select(word => new
            {
                text = word.Text,
                correct = word.Correct
            })
        });
    }

    // The browser's recording type, mapped to one Gemini accepts
    // ("audio/webm;codecs=opus" -> "audio/webm", Safari's mp4 -> m4a).
    private static string? AudioMimeType(string? contentType)
    {
        var type = (contentType ?? string.Empty)
            .Split(';')[0]
            .Trim()
            .ToLowerInvariant();

        return type switch
        {
            "audio/webm" or "video/webm" => "audio/webm",
            "audio/ogg" => "audio/ogg",
            "audio/opus" => "audio/opus",
            "audio/wav" or "audio/x-wav" or "audio/wave" => "audio/wav",
            "audio/mpeg" or "audio/mp3" => "audio/mp3",
            "audio/mp4" or "audio/m4a" or "audio/x-m4a" => "audio/m4a",
            "audio/aac" => "audio/aac",
            "audio/flac" => "audio/flac",
            _ => null
        };
    }
}
