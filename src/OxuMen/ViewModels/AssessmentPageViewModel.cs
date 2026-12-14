using OxuMen.Models;

namespace OxuMen.ViewModels;

public class AssessmentPageViewModel
{
    public Student Student { get; set; } = new();

    public ReadingAssessmentRequest Input { get; set; } = new();

    public List<ReadingAssessment> Assessments { get; set; } = new();

    public ReadingAssessment? Assessment { get; set; }

    public Guid? GroupTaskId { get; set; }
}

// The Qiymətləndirmə page: every student in the teacher's classes, their
// latest result and the tasks still waiting for results.
public class AssessmentOverviewViewModel
{
    public List<AssessmentOverviewClass> Classes { get; set; } = new();

    public int TaskCount { get; set; }

    public IEnumerable<AssessmentOverviewRow> AllStudents =>
        Classes.SelectMany(group => group.Students);
}

public class AssessmentOverviewClass
{
    public string ClassGroup { get; set; } = string.Empty;

    public List<AssessmentOverviewRow> Students { get; set; } = new();
}

public class AssessmentOverviewRow
{
    public Student Student { get; set; } = new();

    public int ResultCount { get; set; }

    public ReadingAssessment? Latest { get; set; }

    // Tasks the student is assigned to that have no result yet.
    public List<GroupTask> PendingTasks { get; set; } = new();
}
