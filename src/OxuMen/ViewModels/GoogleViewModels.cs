using OxuMen.Models;

namespace OxuMen.ViewModels;

public class GoogleRegisterViewModel
{
    public string? Email { get; set; }

    // "student" or "parent": which form to show open.
    public string Kind { get; set; } = "student";

    public GoogleStudentRequest Student { get; set; } = new();

    public GoogleParentRequest Parent { get; set; } = new();
}

public class GoogleManageViewModel
{
    public bool GoogleAvailable { get; set; }

    public ExternalLogin? Link { get; set; }

    public bool HasPassword { get; set; }
}
