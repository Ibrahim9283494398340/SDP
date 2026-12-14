using System.ComponentModel.DataAnnotations;

namespace OxuMen.Models;

public class ReadingAssessmentRequest : IValidatableObject
{
    public Guid StudentId { get; set; }

    [EnumDataType(typeof(AssessmentKind))]
    [Display(Name = "Qiymətləndirmə növü")]
    public AssessmentKind Kind { get; set; } = AssessmentKind.Initial;

    [Required]
    [StringLength(100)]
    [Display(Name = "Mətnin adı")]
    public string TextReference { get; set; } = string.Empty;

    [Required]
    [StringLength(30)]
    [Display(Name = "Mətnin versiyası")]
    public string TextVersion { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Qiymətləndirmə vaxtı")]
    public DateTimeOffset? AssessedAtUtc { get; set; }

    [Range(0, int.MaxValue)]
    [Display(Name = "Oxunan sözlərin sayı")]
    public int TotalWordsRead { get; set; }

    [Range(0, int.MaxValue)]
    [Display(Name = "Düzgün oxunan sözlərin sayı")]
    public int CorrectWordsRead { get; set; }

    [Range(
        typeof(decimal),
        "0.01",
        "86400",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Müddət sıfırdan böyük və 24 saatdan çox olmamalıdır.")]
    [Display(Name = "Müddət (saniyə)")]
    public decimal DurationSeconds { get; set; }

    [Range(0, int.MaxValue)]
    [Display(Name = "Düzgün cavablar")]
    public int? ComprehensionCorrectAnswers { get; set; }

    [Range(1, int.MaxValue)]
    [Display(Name = "Sualların sayı")]
    public int? ComprehensionTotalQuestions { get; set; }

    [StringLength(2000)]
    [Display(Name = "Müəllimin qeydləri")]
    public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (StudentId == Guid.Empty)
        {
            yield return new ValidationResult(
                "Şagird ID-si tələb olunur.",
                new[] { nameof(StudentId) });
        }

        if (CorrectWordsRead > TotalWordsRead)
        {
            yield return new ValidationResult(
                "Düzgün sözlər oxunan sözlərin sayından çox ola bilməz.",
                new[] { nameof(CorrectWordsRead) });
        }

        if (ComprehensionCorrectAnswers.HasValue !=
            ComprehensionTotalQuestions.HasValue)
        {
            yield return new ValidationResult(
                "Anlama xanalarının hər ikisini doldurun və ya hər ikisini boş saxlayın.",
                new[]
                {
                    nameof(ComprehensionCorrectAnswers),
                    nameof(ComprehensionTotalQuestions)
                });
        }

        if (ComprehensionCorrectAnswers.HasValue &&
            ComprehensionTotalQuestions.HasValue &&
            ComprehensionCorrectAnswers.Value >
            ComprehensionTotalQuestions.Value)
        {
            yield return new ValidationResult(
                "Düzgün cavablar sualların sayından çox ola bilməz.",
                new[] { nameof(ComprehensionCorrectAnswers) });
        }
    }
}