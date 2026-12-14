using OxuMen.Models;
using OxuMen.Repositories;
using OxuMen.Security;
using OxuMen.ViewModels;

namespace OxuMen.Services;

// Students in the signed-in teacher's classes with their latest result and
// the tasks still waiting for results. Used by the Qiymətləndirmə page and
// the teacher's home page.
public class AssessmentOverviewService
{
    private readonly IStudentRepository _students;
    private readonly IReadingAssessmentRepository _assessments;
    private readonly IGroupTaskRepository _tasks;
    private readonly IClassAccess _classAccess;

    public AssessmentOverviewService(
        IStudentRepository students,
        IReadingAssessmentRepository assessments,
        IGroupTaskRepository tasks,
        IClassAccess classAccess)
    {
        _students = students;
        _assessments = assessments;
        _tasks = tasks;
        _classAccess = classAccess;
    }

    public async Task<AssessmentOverviewViewModel> BuildAsync()
    {
        var allowed = await _classAccess.GetAllowedGroupsAsync();

        var students = (await _students.GetAllAsync())
            .Where(student => allowed.Contains(SchoolGroups.GetName(student)))
            .ToList();

        var tasks = (await _tasks.GetAllAsync())
            .Where(task => allowed.Contains(task.ClassGroup))
            .ToList();

        var model = new AssessmentOverviewViewModel
        {
            TaskCount = tasks.Count
        };

        foreach (var group in SchoolGroups.All.Where(name => allowed.Contains(name)))
        {
            var rows = new List<AssessmentOverviewRow>();

            foreach (var student in students
                         .Where(student => SchoolGroups.GetName(student) == group)
                         .OrderBy(student => student.LastName)
                         .ThenBy(student => student.FirstName))
            {
                var results = await _assessments.GetForStudentAsync(student.Id);

                rows.Add(new AssessmentOverviewRow
                {
                    Student = student,
                    ResultCount = results.Count,
                    Latest = results.FirstOrDefault(),
                    PendingTasks = Pending(student.Id, tasks, results)
                });
            }

            if (rows.Count > 0)
            {
                model.Classes.Add(new AssessmentOverviewClass
                {
                    ClassGroup = group,
                    Students = rows
                });
            }
        }

        return model;
    }

    // Tasks the student is assigned to that have no result yet.
    public async Task<List<GroupTask>> GetPendingTasksAsync(Student student)
    {
        if (!await _classAccess.CanAccessStudentAsync(student))
        {
            return new List<GroupTask>();
        }

        var tasks = await _tasks.GetAllAsync();
        var results = await _assessments.GetForStudentAsync(student.Id);

        return Pending(student.Id, tasks, results);
    }

    private static List<GroupTask> Pending(
        Guid studentId,
        IEnumerable<GroupTask> tasks,
        IEnumerable<ReadingAssessment> results)
    {
        var done = results
            .Where(result => result.GroupTaskId.HasValue)
            .Select(result => result.GroupTaskId!.Value)
            .ToHashSet();

        return tasks
            .Where(task => task.StudentIds.Contains(studentId) && !done.Contains(task.Id))
            .OrderBy(task => task.CreatedAtUtc)
            .ToList();
    }
}
