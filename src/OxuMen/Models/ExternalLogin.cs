using System.ComponentModel.DataAnnotations;

namespace OxuMen.Models;

// Links an outside sign-in (for now only Google) to an OxuMen account.
// ProviderKey is the provider's permanent ID for the person (Google's
// "sub"), never the e-mail address, which can change or be reused.
public class ExternalLogin
{
    public string Provider { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    // Only to show the user which Google account is linked.
    public string? Email { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}

public static class ExternalProviders
{
    public const string Google = "Google";
}

// First sign-in with a Google account that is not linked yet: a new
// student makes their profile here (no password needed).
public class GoogleStudentRequest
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
}

// The same for a parent, who still needs their child's parent code.
public class GoogleParentRequest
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
}
