using System.ComponentModel.DataAnnotations;

namespace OxuMen.Models;

public static class AccountRules
{
    public const string UserNamePattern = @"^[A-Za-z0-9._-]{3,50}$";

    public const string UserNameMessage =
        "3–50 simvol: latın hərfləri, rəqəmlər, nöqtə, defis və ya alt xətt.";
}

public class LoginRequest
{
    [Required]
    [Display(Name = "İstifadəçi adı")]
    [StringLength(50)]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100)]
    [Display(Name = "Şifrə")]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class ChangePasswordRequest
{
    [Required]
    [DataType(DataType.Password)]
    [Display(Name = "Hazırkı şifrə")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 6,
        ErrorMessage = "Şifrə ən azı 6 simvol olmalıdır.")]
    [Display(Name = "Yeni şifrə")]
    public string NewPassword { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Şifrələr eyni deyil.")]
    [Display(Name = "Yeni şifrəni təkrarlayın")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

// The admin creates a teacher account.
public class NewTeacherRequest
{
    [Required]
    [RegularExpression(AccountRules.UserNamePattern,
        ErrorMessage = AccountRules.UserNameMessage)]
    [Display(Name = "İstifadəçi adı")]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8,
        ErrorMessage = "Müəllim şifrəsi ən azı 8 simvol olmalıdır.")]
    [Display(Name = "Şifrə")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Şifrələr eyni deyil.")]
    [Display(Name = "Şifrəni təkrarlayın")]
    public string ConfirmPassword { get; set; } = string.Empty;

    // Classes like "2A" the teacher will see.
    public List<string> Classes { get; set; } = new();
}

// The admin changes which classes a teacher sees. Passwords are changed
// only by the teacher themselves (Change Password).
public class EditTeacherRequest
{
    public List<string> Classes { get; set; } = new();
}

// Used both to create a student's login and to reset its password.
// UserName is only needed when the login does not exist yet.
public class StudentLoginRequest
{
    [RegularExpression(AccountRules.UserNamePattern,
        ErrorMessage = AccountRules.UserNameMessage)]
    [Display(Name = "İstifadəçi adı")]
    public string? UserName { get; set; }

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 6,
        ErrorMessage = "Şifrə ən azı 6 simvol olmalıdır.")]
    [Display(Name = "Şifrə")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Şifrələr eyni deyil.")]
    [Display(Name = "Şifrəni təkrarlayın")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

// A student signs up on their own. This creates their Student profile
// and their login together.
public class StudentRegisterRequest
{
    [Required]
    [StringLength(50)]
    [Display(Name = "Ad")]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    [Display(Name = "Soyad")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Sinfinizi seçin.")]
    [RegularExpression(@"^[1-5][A-D]$", ErrorMessage = "Sinfinizi seçin.")]
    [Display(Name = "Sinif")]
    public string ClassGroup { get; set; } = string.Empty;

    [Required]
    [RegularExpression(AccountRules.UserNamePattern,
        ErrorMessage = AccountRules.UserNameMessage)]
    [Display(Name = "İstifadəçi adı")]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 6,
        ErrorMessage = "Şifrə ən azı 6 simvol olmalıdır.")]
    [Display(Name = "Şifrə")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Şifrələr eyni deyil.")]
    [Display(Name = "Şifrəni təkrarlayın")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

// A parent signs up with the code from their child's page.
public class ParentRegisterRequest
{
    [Required(ErrorMessage = "Övladınızın valideyn kodunu daxil edin.")]
    [StringLength(20)]
    [Display(Name = "Övladın valideyn kodu")]
    public string ChildCode { get; set; } = string.Empty;

    [Required]
    [RegularExpression(AccountRules.UserNamePattern,
        ErrorMessage = AccountRules.UserNameMessage)]
    [Display(Name = "İstifadəçi adı")]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8,
        ErrorMessage = "Valideyn şifrəsi ən azı 8 simvol olmalıdır.")]
    [Display(Name = "Şifrə")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Şifrələr eyni deyil.")]
    [Display(Name = "Şifrəni təkrarlayın")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

// A signed-in parent links another child.
public class AddChildRequest
{
    [Required(ErrorMessage = "Övladınızın valideyn kodunu daxil edin.")]
    [StringLength(20)]
    [Display(Name = "Övladın valideyn kodu")]
    public string ChildCode { get; set; } = string.Empty;
}

public class SendMessageRequest
{
    [Required(ErrorMessage = "Mesaj yazın.")]
    [StringLength(2000, ErrorMessage = "Mesaj ən çoxu 2000 simvol ola bilər.")]
    [Display(Name = "Mesaj")]
    public string Body { get; set; } = string.Empty;
}
