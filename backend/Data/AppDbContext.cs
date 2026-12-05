using Microsoft.EntityFrameworkCore;
using SmartClassSubstitution.Api.Models;

namespace SmartClassSubstitution.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<ClassRoom> Classes => Set<ClassRoom>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<TeacherSubject> TeacherSubjects => Set<TeacherSubject>();
    public DbSet<Timetable> Timetables => Set<Timetable>();
    public DbSet<AbsenceRequest> AbsenceRequests => Set<AbsenceRequest>();
    public DbSet<SubstitutionRequest> SubstitutionRequests => Set<SubstitutionRequest>();
    public DbSet<SubstitutionResponse> SubstitutionResponses => Set<SubstitutionResponse>();
    public DbSet<SubstitutionAssignment> SubstitutionAssignments => Set<SubstitutionAssignment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SubstitutionHistory> SubstitutionHistory => Set<SubstitutionHistory>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Teacher>()
            .HasOne(t => t.User)
            .WithOne(u => u.TeacherProfile)
            .HasForeignKey<Teacher>(t => t.UserId);

        modelBuilder.Entity<Student>()
            .HasOne(s => s.User)
            .WithOne(u => u.StudentProfile)
            .HasForeignKey<Student>(s => s.UserId);

        modelBuilder.Entity<SubstitutionRequest>()
            .HasOne(sr => sr.OriginalTeacher)
            .WithMany()
            .HasForeignKey(sr => sr.OriginalTeacherId);

        modelBuilder.Entity<SubstitutionRequest>()
            .HasOne(sr => sr.PreviousSubstitute)
            .WithMany()
            .HasForeignKey(sr => sr.PreviousSubstituteId);

        modelBuilder.Entity<SubstitutionRequest>()
            .HasOne(sr => sr.AssignedTeacher)
            .WithMany()
            .HasForeignKey(sr => sr.AssignedTeacherId);

        modelBuilder.Entity<SubstitutionAssignment>()
            .HasOne(sa => sa.OriginalTeacher)
            .WithMany()
            .HasForeignKey(sa => sa.OriginalTeacherId);

        modelBuilder.Entity<SubstitutionAssignment>()
            .HasOne(sa => sa.SubstituteTeacher)
            .WithMany()
            .HasForeignKey(sa => sa.SubstituteTeacherId);

        modelBuilder.Entity<SubstitutionHistory>()
            .HasOne(sh => sh.OriginalTeacher)
            .WithMany()
            .HasForeignKey(sh => sh.OriginalTeacherId);

        modelBuilder.Entity<SubstitutionHistory>()
            .HasOne(sh => sh.SubstituteTeacher)
            .WithMany()
            .HasForeignKey(sh => sh.SubstituteTeacherId);

        modelBuilder.Entity<SubstitutionHistory>()
            .HasOne(sh => sh.PreviousTeacher)
            .WithMany()
            .HasForeignKey(sh => sh.PreviousTeacherId);
    }
}
