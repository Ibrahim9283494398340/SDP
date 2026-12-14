using System.ComponentModel.DataAnnotations;

namespace OxuMen.Models;

public class StudentRequest : IValidatableObject
{
    [Required]
    [StringLength(50)]
    [Display(Name = "Ad")]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    [Display(Name = "Soyad")]
    public string LastName { get; set; } = string.Empty;

    [Range(1, 5, ErrorMessage = "Sinif səviyyəsi 1 ilə 5 arasında olmalıdır.")]
    [Display(Name = "Sinif səviyyəsi")]
    public int GradeLevel { get; set; }

    [Required]
    [RegularExpression(
        @"^[1-5][A-D]$",
        ErrorMessage = "1A–5D arasından sinif seçin.")]
    [Display(Name = "Sinif")]
    public string ClassGroup { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(ClassGroup) &&
            ClassGroup.Length == 2 &&
            ClassGroup[0] >= '1' &&
            ClassGroup[0] <= '5')
        {
            var groupGrade = ClassGroup[0] - '0';

            if (GradeLevel != groupGrade)
            {
                yield return new ValidationResult(
                    "Sinif seçilmiş səviyyəyə uyğun olmalıdır.",
                    new[] { nameof(ClassGroup) });
            }
        }
    }
}