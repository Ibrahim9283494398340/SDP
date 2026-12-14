namespace OxuMen.Models;

// Azerbaijani wording used in several pages.
public static class AzText
{
    // 1-ci, 2-ci, 3-cü, 4-cü, 5-ci, 6-cı, 9-cu, 10-cu ...
    public static string Ordinal(int number)
    {
        var suffix = (number % 10) switch
        {
            3 or 4 => "cü",
            6 => "cı",
            9 or 0 => "cu",
            _ => "ci"
        };

        return $"{number}-{suffix}";
    }

    // "3-cü sinif"
    public static string Grade(int grade) => $"{Ordinal(grade)} sinif";

    public static string Grade(char grade) => Grade(grade - '0');

    public static string ToAz(this AssessmentKind kind) => kind switch
    {
        AssessmentKind.Initial => "İlkin qiymətləndirmə",
        AssessmentKind.Reassessment => "Təkrar qiymətləndirmə",
        _ => kind.ToString()
    };
}
